using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Api.Contracts;
using ServiceDesk.Api.Data;
using ServiceDesk.Api.Infrastructure;
using ServiceDesk.Api.Models;
using ServiceDesk.Api.Payments;

namespace ServiceDesk.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class BookingsController(AppDbContext db, RazorpayClient razorpay, ILogger<BookingsController> logger) : ControllerBase
{
    // GET /api/bookings?customerId=2
    [HttpGet]
    public async Task<ActionResult<PagedResult<Booking>>> GetAll(
        [FromQuery] int? customerId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var query = db.Bookings.AsNoTracking();
        if (customerId is not null) query = query.Where(b => b.CustomerId == customerId);
        return Ok(await query.OrderBy(b => b.StartsAt).ToPagedResultAsync(page, pageSize));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<Booking>> GetById(int id)
    {
        var booking = await db.Bookings.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id);
        return booking is null ? NotFound() : Ok(booking);
    }

    [HttpPost]
    public async Task<ActionResult<Booking>> Create(CreateBookingRequest request)
    {
        if (!await db.Customers.AnyAsync(c => c.Id == request.CustomerId))
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Customer not found", detail: $"Customer {request.CustomerId} does not exist.");

        var booking = new Booking
        {
            CustomerId = request.CustomerId,
            StartsAt = request.StartsAt.ToUniversalTime(),
            Amount = request.Amount
        };
        db.Bookings.Add(booking);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(GetById), new { id = booking.Id }, booking);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, UpdateBookingRequest request)
    {
        var booking = await db.Bookings.FindAsync(id);
        if (booking is null) return NotFound();

        var refusal = BookingRules.CheckManualUpdate(booking, request.Amount, request.PaymentStatus);
        if (refusal is not null)
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "Payment status can't be changed this way", detail: refusal);

        booking.StartsAt = request.StartsAt.ToUniversalTime();
        booking.Amount = request.Amount;
        booking.PaymentStatus = request.PaymentStatus;
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var booking = await db.Bookings.FindAsync(id);
        if (booking is null) return NotFound();

        db.Bookings.Remove(booking);
        await db.SaveChangesAsync();
        return NoContent();
    }

    // POST /api/bookings/5/cash-payment — money received outside Razorpay (cash, bank transfer at the desk).
    // The only manual way to make a booking Paid: the amount must match, and who recorded it and why are stored.
    [HttpPost("{id:int}/cash-payment")]
    public async Task<ActionResult<Booking>> RecordCashPayment(int id, RecordCashPaymentRequest request, CancellationToken ct)
    {
        var booking = await db.Bookings.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (booking is null) return NotFound();

        if (booking.PaymentStatus == PaymentStatus.Paid)
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "Already paid",
                detail: $"Booking {id} is already paid ({booking.PaymentMethod}).");
        if (booking.PaymentStatus == PaymentStatus.Refunded)
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "Booking was refunded",
                detail: "A refunded booking can't be paid again. Create a new booking.");
        if (request.Amount != booking.Amount)
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "Amount mismatch",
                detail: $"Booking {id} is for {booking.Amount:0.00}; the cash payment must be the same amount.");

        booking.PaymentStatus = PaymentStatus.Paid;
        booking.PaymentMethod = PaymentMethod.Cash;
        booking.PaymentId = null;
        booking.PaidAt = request.ReceivedAt?.ToUniversalTime() ?? DateTime.UtcNow;
        booking.PaymentRecordedBy = request.RecordedBy.Trim();
        booking.PaymentNote = request.Note.Trim();
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Cash payment recorded for booking {BookingId}; open payment link: {HasLink}",
            booking.Id, booking.PaymentLinkId is not null);
        return Ok(booking);
    }

    // POST /api/bookings/5/payment-link — creates the Razorpay Payment Link (or returns the existing one)
    [HttpPost("{id:int}/payment-link")]
    public async Task<ActionResult<PaymentLinkResponse>> CreatePaymentLink(int id, CancellationToken ct)
    {
        var booking = await db.Bookings.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (booking is null) return NotFound();
        if (booking.PaymentStatus == PaymentStatus.Paid)
            return Problem(statusCode: StatusCodes.Status409Conflict,
                title: "Already paid", detail: $"Booking {id} is already paid.");

        if (booking.PaymentLinkId is not null)          // one link per booking: calling twice is safe
            return Ok(new PaymentLinkResponse(booking.Id, booking.PaymentLinkId, booking.PaymentLinkUrl!));

        if (!razorpay.IsConfigured)
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Payments not configured",
                detail: "Razorpay API keys are not set on the server.");

        var customer = await db.Customers.AsNoTracking().FirstAsync(c => c.Id == booking.CustomerId, ct);

        RazorpayPaymentLink link;
        try
        {
            link = await razorpay.CreatePaymentLinkAsync(
                booking.Id, booking.Amount, customer.Name, customer.Email, customer.Phone, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return Problem(statusCode: StatusCodes.Status502BadGateway, title: "Payment provider error",
                detail: "Razorpay could not create the payment link. Try again shortly.");
        }

        booking.PaymentLinkId = link.Id;
        booking.PaymentLinkUrl = link.ShortUrl;
        await db.SaveChangesAsync(ct);
        return Ok(new PaymentLinkResponse(booking.Id, link.Id, link.ShortUrl));
    }
}