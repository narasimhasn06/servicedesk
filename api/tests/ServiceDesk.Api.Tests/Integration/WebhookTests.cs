using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Api.Models;

namespace ServiceDesk.Api.Tests.Integration;

[Collection(DatabaseCollection.Name)]
public class WebhookTests(PostgresApiFactory factory) : DatabaseTest(factory)
{
    private static string NewLinkId() => $"plink_it_{Guid.NewGuid():N}";
    private static string NewEventId() => $"evt_it_{Guid.NewGuid():N}";

    private static string PaidEvent(string linkId, long amountPaise) => JsonSerializer.Serialize(new
    {
        entity = "event",
        @event = "payment_link.paid",
        payload = new
        {
            payment_link = new { entity = new { id = linkId, amount = amountPaise, amount_paid = amountPaise, status = "paid" } },
            payment = new { entity = new { id = "pay_it_1", amount = amountPaise, status = "captured" } }
        }
    });

    // Signs like Razorpay: HMAC-SHA256 of the exact body, lower-case hex. No X-Api-Key, as with the real webhook.
    private async Task<HttpResponseMessage> SendAsync(string body, string eventId, string secret = PostgresApiFactory.WebhookSecret,
        bool tamper = false)
    {
        var signature = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body)));
        var sent = tamper ? body.Replace("\"amount_paid\":", "\"amount_paid\":1") : body;
        var request = new HttpRequestMessage(HttpMethod.Post, "/webhooks/razorpay")
        {
            Content = new StringContent(sent, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Razorpay-Signature", signature);
        request.Headers.Add("X-Razorpay-Event-Id", eventId);
        return await Client(withKey: false).SendAsync(request);
    }

    private Task<Booking> Booking(int id) => Db(db => db.Bookings.SingleAsync(b => b.Id == id));
    private Task<int> EventRows(string eventId) => Db(db => db.WebhookEvents.CountAsync(e => e.EventId == eventId));

    [Fact]
    public async Task Signed_payment_marks_the_booking_Paid_and_records_the_event()
    {
        var customer = await AddCustomerAsync();
        var linkId = NewLinkId();
        var booking = await AddBookingAsync(customer.Id, 1500m, paymentLinkId: linkId);
        var eventId = NewEventId();

        var response = await SendAsync(PaidEvent(linkId, 150000), eventId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var saved = await Booking(booking.Id);
        Assert.Equal(PaymentStatus.Paid, saved.PaymentStatus);
        Assert.Equal("pay_it_1", saved.PaymentId);
        Assert.Equal(PaymentMethod.Razorpay, saved.PaymentMethod);
        Assert.NotNull(saved.PaidAt);
        Assert.Equal(1, await EventRows(eventId));
    }

    [Fact]
    public async Task The_same_event_is_processed_once_even_when_delivered_twice_at_the_same_moment()
    {
        var customer = await AddCustomerAsync();
        var linkId = NewLinkId();
        var booking = await AddBookingAsync(customer.Id, 2500m, paymentLinkId: linkId);
        var eventId = NewEventId();
        var body = PaidEvent(linkId, 250000);

        var parallel = await Task.WhenAll(SendAsync(body, eventId), SendAsync(body, eventId));
        var retry = await SendAsync(body, eventId);

        Assert.All(parallel.Append(retry), r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(1, await EventRows(eventId));
        Assert.Equal(PaymentStatus.Paid, (await Booking(booking.Id)).PaymentStatus);
    }

    [Fact]
    public async Task A_link_paid_after_a_cash_payment_changes_nothing()
    {
        var customer = await AddCustomerAsync();
        var linkId = NewLinkId();
        var booking = await AddBookingAsync(customer.Id, 1500m, paymentLinkId: linkId);
        var cash = await Client().PostAsJsonAsync($"/api/bookings/{booking.Id}/cash-payment",
            new { amount = 1500, recordedBy = "Owner", note = "Paid cash before using the link" });
        var eventId = NewEventId();

        var response = await SendAsync(PaidEvent(linkId, 150000), eventId);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (cash.StatusCode, response.StatusCode));
        var saved = await Booking(booking.Id);
        Assert.Equal((PaymentMethod.Cash, (string?)null), (saved.PaymentMethod!.Value, saved.PaymentId));
        Assert.Equal(1, await EventRows(eventId));   // recorded, so a retry is ignored too
    }

    [Fact]
    public async Task Wrong_amount_is_recorded_but_not_applied()
    {
        var customer = await AddCustomerAsync();
        var linkId = NewLinkId();
        var booking = await AddBookingAsync(customer.Id, 1500m, paymentLinkId: linkId);
        var eventId = NewEventId();

        var response = await SendAsync(PaidEvent(linkId, 100), eventId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(PaymentStatus.Pending, (await Booking(booking.Id)).PaymentStatus);
        Assert.Equal(1, await EventRows(eventId));
    }

    [Fact]
    public async Task Unknown_payment_link_is_recorded_and_ignored()
    {
        var eventId = NewEventId();

        var response = await SendAsync(PaidEvent(NewLinkId(), 150000), eventId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, await EventRows(eventId));
    }

    [Fact]
    public async Task Forged_or_wrongly_signed_events_change_nothing()
    {
        var customer = await AddCustomerAsync();
        var linkId = NewLinkId();
        var booking = await AddBookingAsync(customer.Id, 1500m, paymentLinkId: linkId);
        var tampered = NewEventId();
        var wrongSecret = NewEventId();

        var r1 = await SendAsync(PaidEvent(linkId, 150000), tampered, tamper: true);
        var r2 = await SendAsync(PaidEvent(linkId, 150000), wrongSecret, secret: "not-the-secret");

        Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.BadRequest), (r1.StatusCode, r2.StatusCode));
        Assert.Equal(PaymentStatus.Pending, (await Booking(booking.Id)).PaymentStatus);
        Assert.Equal(0, await EventRows(tampered) + await EventRows(wrongSecret));
    }
}
