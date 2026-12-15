using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ServiceDesk.Api.Payments;

namespace ServiceDesk.Api.Tests;

// Records the request and answers with a fixed response, so no real Razorpay call is made.
internal sealed class CaptureHandler(HttpStatusCode status, string responseBody) : HttpMessageHandler
{
    public HttpRequestMessage? Request { get; private set; }
    public string? RequestBody { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Request = request;
        RequestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
        return new HttpResponseMessage(status) { Content = new StringContent(responseBody, Encoding.UTF8, "application/json") };
    }
}

public class RazorpayClientTests
{
    private const string Created = """{"id":"plink_123","short_url":"https://rzp.io/i/abc"}""";

    private static RazorpayClient Create(CaptureHandler handler, string keyId = "rzp_test_key", string keySecret = "secret") =>
        new(new HttpClient(handler) { BaseAddress = new Uri("https://razorpay.test/v1/") },
            Options.Create(new RazorpayOptions { KeyId = keyId, KeySecret = keySecret }),
            NullLogger<RazorpayClient>.Instance);

    [Fact]
    public async Task Sends_amount_in_paise_with_basic_auth_and_no_razorpay_notifications()
    {
        var handler = new CaptureHandler(HttpStatusCode.OK, Created);
        var link = await Create(handler).CreatePaymentLinkAsync(7, 2500m, "Priya Sharma", "priya@example.com", "+91 90000 00001");

        Assert.Equal(("plink_123", "https://rzp.io/i/abc"), (link.Id, link.ShortUrl));
        Assert.Equal(HttpMethod.Post, handler.Request!.Method);
        Assert.Equal("https://razorpay.test/v1/payment_links", handler.Request.RequestUri!.ToString());
        Assert.Equal("Basic", handler.Request.Headers.Authorization!.Scheme);
        Assert.Equal(Convert.ToBase64String(Encoding.UTF8.GetBytes("rzp_test_key:secret")), handler.Request.Headers.Authorization.Parameter);

        var body = JsonDocument.Parse(handler.RequestBody!).RootElement;
        Assert.Equal(250000, body.GetProperty("amount").GetInt64());
        Assert.Equal("INR", body.GetProperty("currency").GetString());
        Assert.False(body.GetProperty("accept_partial").GetBoolean());
        Assert.StartsWith("bk-7-", body.GetProperty("reference_id").GetString());
        Assert.Equal("+919000000001", body.GetProperty("customer").GetProperty("contact").GetString());
        Assert.False(body.GetProperty("notify").GetProperty("sms").GetBoolean());
        Assert.False(body.GetProperty("notify").GetProperty("email").GetBoolean());
        Assert.Equal("7", body.GetProperty("notes").GetProperty("booking_id").GetString());
    }

    [Fact]
    public async Task Contact_is_left_out_when_there_is_no_phone()
    {
        var handler = new CaptureHandler(HttpStatusCode.OK, Created);
        await Create(handler).CreatePaymentLinkAsync(8, 1500m, "Arjun", "arjun@example.com", null);

        var customer = JsonDocument.Parse(handler.RequestBody!).RootElement.GetProperty("customer");
        Assert.False(customer.TryGetProperty("contact", out _));
    }

    [Fact]
    public async Task Razorpay_error_becomes_HttpRequestException()
    {
        var handler = new CaptureHandler(HttpStatusCode.BadRequest, """{"error":{"description":"bad"}}""");
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            Create(handler).CreatePaymentLinkAsync(9, 1500m, "Arjun", "arjun@example.com", null));
    }

    [Fact]
    public async Task Missing_keys_are_reported_and_nothing_is_sent()
    {
        var handler = new CaptureHandler(HttpStatusCode.OK, Created);
        var client = Create(handler, keyId: "", keySecret: "");

        Assert.False(client.IsConfigured);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.CreatePaymentLinkAsync(9, 1500m, "Arjun", "arjun@example.com", null));
        Assert.Null(handler.Request);
    }
}
