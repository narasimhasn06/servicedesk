using ServiceDesk.Api.Models;

namespace ServiceDesk.Api.Tests;

public class BookingRulesTests
{
    private static Booking With(PaymentStatus status, decimal amount = 2500m) => new() { PaymentStatus = status, Amount = amount };

    [Theory]
    [InlineData(PaymentStatus.Pending, PaymentStatus.Pending)]
    [InlineData(PaymentStatus.Pending, PaymentStatus.Failed)]
    [InlineData(PaymentStatus.Failed, PaymentStatus.Pending)]
    [InlineData(PaymentStatus.Paid, PaymentStatus.Paid)]        // e.g. reschedule a paid session
    [InlineData(PaymentStatus.Paid, PaymentStatus.Refunded)]
    public void Allowed_changes(PaymentStatus from, PaymentStatus to) =>
        Assert.Null(BookingRules.CheckManualUpdate(With(from), 2500m, to));

    [Theory]
    [InlineData(PaymentStatus.Pending)]
    [InlineData(PaymentStatus.Failed)]
    [InlineData(PaymentStatus.Refunded)]
    public void Only_a_confirmed_payment_can_make_a_booking_Paid(PaymentStatus from) =>
        Assert.NotNull(BookingRules.CheckManualUpdate(With(from), 2500m, PaymentStatus.Paid));

    [Theory]
    [InlineData(PaymentStatus.Pending)]
    [InlineData(PaymentStatus.Failed)]
    public void A_paid_booking_can_only_stay_Paid_or_be_Refunded(PaymentStatus to) =>
        Assert.NotNull(BookingRules.CheckManualUpdate(With(PaymentStatus.Paid), 2500m, to));

    [Fact]
    public void The_amount_of_a_paid_booking_cannot_change() =>
        Assert.NotNull(BookingRules.CheckManualUpdate(With(PaymentStatus.Paid), 3000m, PaymentStatus.Paid));

    [Fact]
    public void The_amount_of_an_unpaid_booking_can_change() =>
        Assert.Null(BookingRules.CheckManualUpdate(With(PaymentStatus.Pending), 3000m, PaymentStatus.Pending));
}
