using System;
using ServiceDesk.Api.Models;

namespace ServiceDesk.Api.Contracts;

public record CreateCustomerRequest(string Name, string Email, string? Phone);
public record UpdateCustomerRequest(string Name, string Email, string? Phone);

public record CreateLeadRequest(int CustomerId, string Message, string? Source);
public record UpdateLeadStatusRequest(LeadStatus Status);

public record CreateBookingRequest(int CustomerId, DateTime StartsAt, decimal Amount);
public record UpdateBookingRequest(DateTime StartsAt, decimal Amount, PaymentStatus PaymentStatus);

// Staff record money received outside Razorpay. Amount must equal the booking amount.
public record RecordCashPaymentRequest(decimal Amount, string RecordedBy, string Note, DateTime? ReceivedAt);

public record LeadIntakeRequest(string Name, string Email, string? Phone, string Message, string? Source);
public record LeadIntakeResponse(int LeadId, int CustomerId, bool IsNewCustomer);