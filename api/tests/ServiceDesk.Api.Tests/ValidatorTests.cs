using ServiceDesk.Api.Contracts;
using ServiceDesk.Api.Validation;

namespace ServiceDesk.Api.Tests;

public class ValidatorTests
{
    private readonly CreateCustomerRequestValidator _customer = new();
    private readonly CreateBookingRequestValidator _booking = new();
    private readonly LeadIntakeRequestValidator _intake = new();
    private readonly UpdateBookingRequestValidator _updateBooking = new();
    private readonly UpdateCustomerRequestValidator _updateCustomer = new();
    private readonly RecordCashPaymentRequestValidator _cash = new();

    [Fact]
    public void Valid_customer_passes()
    {
        var result = _customer.Validate(new CreateCustomerRequest("Priya Sharma", "priya@example.com", "+91 90000 00001"));
        Assert.True(result.IsValid);
    }

    [Fact]
    public void Invalid_email_fails()
    {
        var result = _customer.Validate(new CreateCustomerRequest("Priya", "not-an-email", null));
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == "Email");
    }

    [Fact]
    public void Empty_name_fails()
    {
        var result = _customer.Validate(new CreateCustomerRequest("", "priya@example.com", null));
        Assert.Contains(result.Errors, e => e.PropertyName == "Name");
    }

    [Fact]
    public void Zero_amount_fails()
    {
        var result = _booking.Validate(new CreateBookingRequest(1, DateTime.UtcNow.AddDays(1), 0));
        Assert.Contains(result.Errors, e => e.PropertyName == "Amount");
    }

    [Fact]
    public void Booking_in_the_past_fails()
    {
        var result = _booking.Validate(new CreateBookingRequest(1, DateTime.UtcNow.AddHours(-1), 2500));
        Assert.Contains(result.Errors, e => e.PropertyName == "StartsAt");
    }


    [Fact]
    public void Valid_intake_passes()
    {
        var result = _intake.Validate(new LeadIntakeRequest("Meera Iyer", "meera@example.com", null,
            "I'd like help with a career change.", "website-form"));
        Assert.True(result.IsValid);
    }

    [Fact]
    public void Email_longer_than_the_database_column_fails()
    {
        var email = new string('a', 296) + "@x.io";                 // 301 characters; the column holds 300
        Assert.Contains(_customer.Validate(new CreateCustomerRequest("Priya", email, null)).Errors, e => e.PropertyName == "Email");
        Assert.Contains(_intake.Validate(new LeadIntakeRequest("Priya", email, null, "I'd like help with a career change.", null)).Errors,
            e => e.PropertyName == "Email");
        Assert.True(_customer.Validate(new CreateCustomerRequest("Priya", new string('a', 295) + "@x.io", null)).IsValid);   // exactly 300
    }

    [Fact]
    public void Invalid_phone_fails()
    {
        var result = _updateCustomer.Validate(new UpdateCustomerRequest("Priya", "priya@example.com", "call me maybe"));
        Assert.Contains(result.Errors, e => e.PropertyName == "Phone");
    }

    [Fact]
    public void Update_booking_rejects_out_of_range_amount_and_unknown_status()
    {
        var result = _updateBooking.Validate(new UpdateBookingRequest(DateTime.UtcNow, 1_000_001m, (Models.PaymentStatus)99));
        Assert.Contains(result.Errors, e => e.PropertyName == "Amount");
        Assert.Contains(result.Errors, e => e.PropertyName == "PaymentStatus");
    }

    [Fact]
    public void Valid_cash_payment_passes() =>
        Assert.True(_cash.Validate(new RecordCashPaymentRequest(2500m, "Owner", "Paid in cash at the session", DateTime.UtcNow.AddHours(-2))).IsValid);

    [Fact]
    public void Cash_payment_needs_who_and_why()
    {
        var result = _cash.Validate(new RecordCashPaymentRequest(2500m, "", "", null));
        Assert.Contains(result.Errors, e => e.PropertyName == "RecordedBy");
        Assert.Contains(result.Errors, e => e.PropertyName == "Note");
    }

    [Fact]
    public void Cash_payment_rejects_zero_amount_and_a_future_date()
    {
        var result = _cash.Validate(new RecordCashPaymentRequest(0m, "Owner", "Cash at the desk", DateTime.UtcNow.AddDays(1)));
        Assert.Contains(result.Errors, e => e.PropertyName == "Amount");
        Assert.Contains(result.Errors, e => e.PropertyName == "ReceivedAt");
    }

    [Fact]
    public void Too_short_intake_message_fails()
    {
        var result = _intake.Validate(new LeadIntakeRequest("Meera", "meera@example.com", null, "hi", null));
        Assert.Contains(result.Errors, e => e.PropertyName == "Message");
    }
}