namespace ServiceDesk.Api.Models;

// What a manual update (PUT /api/bookings/{id}) may change about payment.
// "Paid" is only ever set by a verified Razorpay webhook, which also records the payment id.
public static class BookingRules
{
    // Returns null when the change is allowed, otherwise the reason it is refused.
    public static string? CheckManualUpdate(Booking current, decimal newAmount, PaymentStatus newStatus)
    {
        if (current.PaymentStatus != PaymentStatus.Paid && newStatus == PaymentStatus.Paid)
            return "A booking becomes Paid only when Razorpay confirms the payment. Create a payment link instead.";

        if (current.PaymentStatus == PaymentStatus.Paid && newStatus is not (PaymentStatus.Paid or PaymentStatus.Refunded))
            return "A paid booking can only stay Paid or be marked Refunded.";

        if (current.PaymentStatus == PaymentStatus.Paid && newAmount != current.Amount)
            return "The amount of a paid booking cannot change.";

        return null;
    }
}
