using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Api.Models;

namespace ServiceDesk.Api.Tests.Integration;

[Collection(DatabaseCollection.Name)]
public class BookingTests(PostgresApiFactory factory) : DatabaseTest(factory)
{
    [Fact]
    public async Task Booking_for_an_unknown_customer_is_404()
    {
        var response = await Client().PostAsJsonAsync("/api/bookings",
            new { customerId = 999_999, startsAt = DateTime.UtcNow.AddDays(3), amount = 2500 });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task A_booking_cannot_be_marked_Paid_by_hand()
    {
        var customer = await AddCustomerAsync();
        var booking = await AddBookingAsync(customer.Id, 2500m);

        var response = await Client().PutAsJsonAsync($"/api/bookings/{booking.Id}",
            new { startsAt = booking.StartsAt, amount = 2500, paymentStatus = "Paid" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(PaymentStatus.Pending, (await Db(db => db.Bookings.SingleAsync(b => b.Id == booking.Id))).PaymentStatus);
    }

    [Fact]
    public async Task A_paid_booking_keeps_its_amount_but_can_be_refunded()
    {
        var customer = await AddCustomerAsync();
        var booking = await AddBookingAsync(customer.Id, 2500m, PaymentStatus.Paid);
        var client = Client();

        var changeAmount = await client.PutAsJsonAsync($"/api/bookings/{booking.Id}",
            new { startsAt = booking.StartsAt, amount = 100, paymentStatus = "Paid" });
        var refund = await client.PutAsJsonAsync($"/api/bookings/{booking.Id}",
            new { startsAt = booking.StartsAt, amount = 2500, paymentStatus = "Refunded" });

        Assert.Equal(HttpStatusCode.Conflict, changeAmount.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, refund.StatusCode);
        var saved = await Db(db => db.Bookings.SingleAsync(b => b.Id == booking.Id));
        Assert.Equal((2500m, PaymentStatus.Refunded), (saved.Amount, saved.PaymentStatus));
    }

    [Fact]
    public async Task Payment_link_without_Razorpay_keys_is_503()
    {
        var customer = await AddCustomerAsync();
        var booking = await AddBookingAsync(customer.Id, 2500m);

        var response = await Client().PostAsync($"/api/bookings/{booking.Id}/payment-link", null);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Existing_payment_link_is_returned_without_calling_Razorpay()
    {
        var customer = await AddCustomerAsync();
        var booking = await AddBookingAsync(customer.Id, 2500m, paymentLinkId: $"plink_{Guid.NewGuid():N}"[..20]);

        var response = await Client().PostAsync($"/api/bookings/{booking.Id}/payment-link", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);   // even with no Razorpay keys configured
        Assert.Contains(booking.PaymentLinkId!, await response.Content.ReadAsStringAsync());
    }
}
