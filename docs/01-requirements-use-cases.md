# ServiceDesk — Requirements Specification (Use Case Format)

| Item | Value |
|---|---|
| Product | ServiceDesk — Lead-to-Payment Automation (demo client: *Bright Path Coaching*) |
| Document | Software Requirements Specification, use case format |
| Version | 1.1 (review findings fixed) |
| Date | 15 December 2026 |
| Author | Narasimha Murthy SN |
| Source of truth | Code in this repository (`api/`, `automations/`, `ai/`, `sql/`, `tools/`) as of commit `7fd450d` |

Related documents: [HLD](02-high-level-design.md) · [LLD](03-low-level-design.md) · [Unit tests](04-unit-test-cases.md) ·
[System tests](05-system-test-cases.md) · [User manual](06-user-manual.md) · [Flows & architecture](07-system-flows-and-architecture.md)

---

## 1. Introduction

### 1.1 Purpose
This document states **what** ServiceDesk must do, written as use cases. Every use case is traced to the code
that implements it and to the test cases that verify it.

### 1.2 Business problem
A small coaching business receives enquiries from a website form. Today they are copied into a spreadsheet by
hand, replies take hours, payments are matched to bookings manually, and the owner has no daily overview of
leads, bookings or revenue.

### 1.3 Scope
In scope:

- A secured REST API (ASP.NET Core, .NET 10) for customers, leads, bookings, reports, AI triage and payments.
- Four n8n workflows: Lead Intake, CRM Sync (Google Sheets), Daily Report, Error Handler.
- AI lead triage (Google Gemini via Microsoft.Extensions.AI) with masking, retries and human-review fallback.
- Razorpay Payment Links and a signed, idempotent payment webhook.
- Tuned SQL for the revenue dashboard query.

Out of scope (not built): staff user logins/roles, a custom web front end, sending the payment link to the customer
automatically, refunds, calendar scheduling, multi-tenant use.

### 1.4 Definitions

| Term | Meaning |
|---|---|
| Lead | One enquiry from a person; belongs to exactly one customer |
| Customer | A person identified by a unique email address |
| Booking | A paid coaching session for a customer, with an amount in INR |
| Triage | The AI's suggestion for a lead: priority, service, summary, draft reply |
| Hot / warm / cold | AI priority. Hot = asks to book, pay or start, or names a time; warm = interested, asking questions; cold = vague, off-topic or spam |
| IST | India Standard Time, UTC+05:30 — every "day" in reports is an Indian calendar day |
| ProblemDetails | The standard JSON error format (RFC 9457) the API returns for every error |
| Paise | 1/100 of a rupee; Razorpay amounts are in paise |

---

## 2. Actors

| Actor | Type | Description |
|---|---|---|
| **Prospect** | Primary, human | A website visitor who submits the "Book a free discovery call" form |
| **Owner / Staff** | Primary, human | Runs the business. Works from Telegram, the Google Sheet CRM, the daily email and the API docs page (Scalar) |
| **Paying Customer** | Primary, human | Opens a Razorpay payment link and pays for a booking |
| **API Client** | Primary, system | Any caller holding the API key: n8n, Postman, Scalar, scripts in `tools/` |
| **n8n Automation Engine** | Secondary, system | Runs the four workflows on form submission, on schedule or on failure |
| **Scheduler** | Secondary, time | n8n schedule triggers: every 15 minutes and every day 08:00 IST |
| **Razorpay** | External system | Hosts the payment page and sends signed webhooks |
| **AI Provider (Gemini)** | External system | Returns a JSON triage answer for a masked enquiry |
| **Google Sheets / SMTP / Telegram** | External systems | CRM sheet, email delivery, chat alerts |
| **Developer / Operator** | Supporting, human | Configures secrets, deploys, migrates the database, seeds or resets demo data, runs evaluations |

---

## 3. Use case overview

```mermaid
flowchart LR
  Prospect([Prospect])
  Owner([Owner / Staff])
  Payer([Paying Customer])
  Client([API Client])
  Sched([Scheduler])
  RZP([Razorpay])
  Op([Developer / Operator])

  subgraph SD[ServiceDesk system]
    UC01[UC-01 Submit enquiry form]
    UC02[UC-02 Lead intake via API]
    UC03[UC-03..08 Manage leads]
    UC09[UC-09 AI triage of a lead]
    UC10[UC-10 Preview AI triage]
    UC11[UC-11 AI usage report]
    UC12[UC-12..15 Manage customers]
    UC16[UC-16..19 Manage bookings]
    UC20[UC-20 Create payment link]
    UC21[UC-21 Pay for a booking]
    UC22[UC-22 Process payment webhook]
    UC23[UC-23 Daily report]
    UC24[UC-24 Top customers report]
    UC25[UC-25 Sync new leads to CRM sheet]
    UC26[UC-26 Sync status from sheet]
    UC27[UC-27 Deliver daily report]
    UC28[UC-28 Alert on workflow failure]
    UC29[UC-29 Authenticate API caller]
    UC30[UC-30 Health check]
    UC31[UC-31 Browse API docs]
    UC32[UC-32 Seed or reset demo data]
  end

  Prospect --> UC01
  Owner --> UC03
  Owner --> UC12
  Owner --> UC16
  Owner --> UC20
  Owner --> UC26
  Owner --> UC31
  Payer --> UC21
  Client --> UC02
  Client --> UC09
  Client --> UC10
  Client --> UC11
  Client --> UC23
  Client --> UC24
  Sched --> UC25
  Sched --> UC27
  RZP --> UC22
  Op --> UC32
  Op --> UC30
  UC01 -. includes .-> UC02
  UC01 -. includes .-> UC09
  UC21 -. triggers .-> UC22
```

| ID | Use case | Primary actor | Implemented in |
|---|---|---|---|
| UC-01 | Submit discovery-call enquiry | Prospect | n8n `lead-intake.json` |
| UC-02 | Record lead via intake API (find-or-create customer) | API Client / n8n | `POST /api/leads/intake` |
| UC-03 | Create a lead for an existing customer | API Client | `POST /api/leads` |
| UC-04 | List and filter leads | API Client | `GET /api/leads` |
| UC-05 | List leads with customer details | API Client / n8n | `GET /api/leads/with-customer` |
| UC-06 | View one lead | API Client | `GET /api/leads/{id}` |
| UC-07 | Update lead status | Owner / n8n | `PATCH /api/leads/{id}/status` |
| UC-08 | Delete a lead | API Client | `DELETE /api/leads/{id}` |
| UC-09 | AI triage of a lead | API Client / n8n | `POST /api/leads/{id}/triage` |
| UC-10 | Preview AI triage without saving | API Client / Operator | `POST /api/ai/triage-preview` |
| UC-11 | View AI usage report | API Client | `GET /api/ai/usage` |
| UC-12 | Create a customer | API Client | `POST /api/customers` |
| UC-13 | List and view customers | API Client | `GET /api/customers`, `GET /api/customers/{id}` |
| UC-14 | Update a customer | API Client | `PUT /api/customers/{id}` |
| UC-15 | Delete a customer | API Client | `DELETE /api/customers/{id}` |
| UC-16 | Create a booking | API Client | `POST /api/bookings` |
| UC-17 | List and view bookings | API Client | `GET /api/bookings`, `GET /api/bookings/{id}` |
| UC-18 | Update a booking | API Client | `PUT /api/bookings/{id}` |
| UC-19 | Delete a booking | API Client | `DELETE /api/bookings/{id}` |
| UC-20 | Create a payment link for a booking | Owner / API Client | `POST /api/bookings/{id}/payment-link` |
| UC-21 | Pay for a booking | Paying Customer | Razorpay hosted page |
| UC-22 | Process Razorpay payment webhook | Razorpay | `POST /webhooks/razorpay` |
| UC-23 | Get the daily business report | API Client / n8n | `GET /api/reports/daily` |
| UC-24 | Get top customers by revenue | API Client | `GET /api/reports/top-customers` |
| UC-25 | Sync new leads to the CRM sheet | Scheduler | n8n `crm-sync.json`, branch A |
| UC-26 | Sync owner's status changes to the API | Scheduler / Owner | n8n `crm-sync.json`, branch B |
| UC-27 | Deliver the daily report | Scheduler | n8n `daily-report.json` |
| UC-28 | Alert the owner when a workflow fails | n8n | n8n `error-handler.json` |
| UC-29 | Authenticate an API caller | API Client | `ApiKeyFilter` |
| UC-30 | Check service health | Operator / n8n | `GET /health` |
| UC-31 | Browse interactive API documentation | Owner / Developer | `/scalar`, `/openapi/v1.json` |
| UC-32 | Seed or reset demo data | Operator | `DbSeeder`, `sql/demo/reset-demo-data.sql` |
| UC-33 | Record a cash payment | Owner / Staff | `POST /api/bookings/{id}/cash-payment` |

---

## 4. Detailed use cases

Conventions: **MF** = main flow, **AF** = alternate flow, **EF** = exception flow. Every API use case assumes
UC-29 (a valid `X-Api-Key` header) unless stated otherwise; failing it always gives `401`.

### UC-01 Submit discovery-call enquiry

| Field | Description |
|---|---|
| Primary actor | Prospect |
| Supporting actors | n8n, ServiceDesk API, AI provider, SMTP, Telegram |
| Goal | The enquiry is saved, the prospect is acknowledged and the owner is alerted within seconds |
| Trigger | Prospect opens the form's production URL and presses **Submit** |
| Preconditions | Lead Intake workflow is published; API, SMTP and Telegram credentials are configured |
| Postconditions (success) | Customer exists (found or created), lead saved with `source = website-form`, welcome email sent, AI triage attempted, owner alerted |

**MF**
1. Prospect fills in *Name* (required), *Email* (required, email type), *Phone* (optional), *Service* (dropdown: Career coaching, Relationship coaching, Work-life balance, Group workshop) and *Message*.
2. Form shows "Thanks! Check your inbox — we've sent you a confirmation".
3. n8n *Prepare lead* trims values, lower-cases the email, prefixes the message with the chosen service as `[Service] message` and sets `source = website-form`.
4. n8n *Looks valid?* checks message ≥ 10 characters and name ≥ 2 characters.
5. n8n *Wake up API* calls `GET /health` (60 s timeout, 5 retries, continues on error).
6. n8n calls UC-02 (`POST /api/leads/intake`) and receives `leadId`, `customerId`, `isNewCustomer`.
7. In parallel: *Welcome email* is sent to the prospect, and *AI triage* calls UC-09 for the new lead.
8. *Alert owner* sends a Telegram message: "🔥 HOT lead #id" for hot leads, otherwise "New lead #id", with AI priority, service and summary, and whether the customer is new or returning.

**AF-1 Invalid submission (step 4 false):** *Alert rejected* sends "Rejected form submission (not saved)" to Telegram. Nothing is sent to the API, no email is sent.
**AF-2 Returning prospect:** the same email is used again → same `customerId`, new `leadId`, alert says "returning customer".
**AF-3 AI needs review / unavailable:** alert says "AI: needs your review", or "AI: not available" if the triage call failed. The lead is still saved and the owner still alerted.
**EF-1 API unreachable after retries:** the workflow fails and UC-28 sends a failure alert.
**EF-2 Telegram or email failure:** those nodes continue on error; the saved lead is not affected.

Business rules: BR-01, BR-02, BR-03, BR-13. Tests: ST-01…ST-06.

### UC-02 Record lead via intake API

| Field | Description |
|---|---|
| Primary actor | API Client (normally n8n) |
| Goal | One call that finds the customer by email (or creates them) and records the lead, atomically |
| Endpoint | `POST /api/leads/intake` |
| Input | `name`, `email`, `phone?`, `message`, `source?` |
| Postconditions | Customer row (new or existing) and lead row are saved in **one transaction** — both or neither |

**MF**
1. Client sends the request.
2. System validates: name required ≤ 200; email required, valid, ≤ 300; phone optional, matches `^\+?[0-9 \-]{7,30}$`; message required, 10–2000 characters; source ≤ 50.
3. System normalises the email (trim, lower case) and starts a transaction.
4. System looks up a customer by `lower(Email)` (case-insensitive; served by the `IX_Customers_Email_Lower` index, and also finds rows saved before emails were normalised).
5. If none exists, system creates one (name and phone trimmed; blank phone → null).
6. System creates the lead (message trimmed, source defaults to `website-form`, status `New`).
7. System commits and returns **201 Created** with `{ leadId, customerId, isNewCustomer }` and a `Location` header to the lead.

**AF-1 Existing customer:** step 5 is skipped; `isNewCustomer = false`. The existing customer's name/phone are **not** changed.
**EF-1 Validation fails:** 400 ValidationProblemDetails with field-by-field errors; nothing saved.
**EF-2 Database failure mid-way:** transaction rolls back; 500 ProblemDetails with a traceId.

Business rules: BR-01, BR-02, BR-04. Tests: UT-VAL-06, UT-VAL-07, ST-07, ST-08.

### UC-03 Create a lead for an existing customer

| Field | Description |
|---|---|
| Endpoint | `POST /api/leads` — body `customerId`, `message`, `source?` |
| Validation | customerId > 0; message required ≤ 2000; source ≤ 50 |
| Success | 201 Created with the lead; source defaults to `website`; status `New` |
| EF | Customer does not exist → **404** "Customer not found"; invalid body → 400 |

### UC-04 List and filter leads

| Field | Description |
|---|---|
| Endpoint | `GET /api/leads?status=&page=&pageSize=` |
| Success | 200 with a paged result `{ items, page, pageSize, totalCount, totalPages }`, newest first |
| Rules | BR-05 paging: page < 1 is treated as 1; pageSize is clamped to 1–100; default 20. Optional `status` = New, Contacted, Qualified, Lost |

### UC-05 List leads with customer details

| Field | Description |
|---|---|
| Endpoint | `GET /api/leads/with-customer?status=&page=&pageSize=` |
| Goal | Return each lead with the customer's name, email and phone in **one** database query (no N+1). Used by CRM Sync |
| Success | 200, paged, newest first; each item: lead id, createdAt, message, source, status, customerId, customerName, customerEmail, customerPhone |

### UC-06 View one lead
`GET /api/leads/{id}` → 200 with the lead (including its AI fields), or **404** if it does not exist.

### UC-07 Update lead status

| Field | Description |
|---|---|
| Primary actor | Owner (via the CRM sheet and UC-26) or any API Client |
| Endpoint | `PATCH /api/leads/{id}/status` — body `{ "status": "Contacted" }` |
| Validation | status must be a defined value: New, Contacted, Qualified, Lost |
| Success | 204 No Content |
| EF | Lead not found → 404; invalid status → 400 |

### UC-08 Delete a lead
`DELETE /api/leads/{id}` → 204, or 404 if not found.

### UC-09 AI triage of a lead

| Field | Description |
|---|---|
| Primary actor | n8n Lead Intake (automatically) or any API Client |
| Supporting actor | AI provider (Gemini) |
| Goal | Give the owner a suggested priority, service, one-line summary and draft reply, without exposing contact details and without ever blocking the business |
| Endpoint | `POST /api/leads/{id}/triage` |
| Preconditions | Lead exists. `Ai:ApiKey` configured (otherwise the result is NeedsHumanReview) |
| Postconditions | Lead has `aiStatus`, `aiTriagedAt` and (when Done) `aiPriority`, `aiService`, `aiSummary`, `aiDraftReply`. One `AiCalls` row per attempt |

**MF**
1. System loads the lead (404 if missing).
2. System masks the message: emails → `[email]`, any run of 10+ digits → `[phone]` (BR-09).
3. System builds the prompt (version `v2`): rules for priority, the four services, summary and reply limits, and the enquiry fenced between `<<<` and `>>>` as data (BR-10).
4. System calls the model with temperature 0.2 and a 15-second timeout, asking for the `TriageResult` JSON schema.
5. System normalises the answer: priority must be hot/warm/cold (case and spaces ignored); service must match one of the configured services (case-insensitive), otherwise `Other`; summary and reply trimmed.
6. System records the attempt in `AiCalls` (model, prompt version, attempt, outcome `ok`, tokens, duration — never the text).
7. System saves the suggestion on the lead with status **Done** and returns **200** `{ leadId, status, priority, service, summary, draftReply, error: null }`.

**AF-1 First answer invalid / timeout / provider error:** the attempt is recorded (`invalid`, `timeout` or `provider-error`) and the call is retried once.
**AF-2 Second attempt also fails:** status **NeedsHumanReview**, AI fields cleared to null, `error` explains why; still **200** so automations never break (BR-11).
**AF-3 Re-triage:** calling again overwrites the previous suggestion.

Business rules: BR-09…BR-12. Tests: UT-AI-01…UT-AI-07, UT-PII-01…07, ST-20…ST-24.

### UC-10 Preview AI triage without saving

| Field | Description |
|---|---|
| Primary actor | Operator (evaluation script `tools/run-ai-eval.ps1`) or any API Client |
| Endpoint | `POST /api/ai/triage-preview` — body `{ "message": "..." }` (required, ≤ 2000) |
| Success | 200 `{ status, priority, service, summary, draftReply, error, attempts, promptVersion, emailsMasked, phonesMasked, durationMs }` |
| Rules | Same pipeline as UC-09 but **no lead is read or written**; AiCalls rows have `leadId = null` |

### UC-11 View AI usage report

| Field | Description |
|---|---|
| Endpoint | `GET /api/ai/usage?days=7` |
| Validation | days 1–90, otherwise 400 "Invalid parameters" |
| Success | 200 `{ days, calls, byOutcome, inputTokens, outputTokens, avgDurationMs, p95DurationMs, models, promptVersions }` over AI attempts created in the last *days* × 24 h |

### UC-12 Create a customer

| Field | Description |
|---|---|
| Endpoint | `POST /api/customers` — body `name`, `email`, `phone?` |
| Validation | name required ≤ 200; email required, valid, ≤ 300; phone optional pattern (BR-06) |
| Success | 201 Created with the customer and `Location` header; name and phone trimmed, email stored trimmed and lower-case (BR-01) |
| EF | Email already used by another customer, in any letter case → **409** "Duplicate email" (BR-02); invalid body → 400 |

### UC-13 List and view customers
`GET /api/customers?page=&pageSize=` → 200 paged list ordered by name (BR-05).
`GET /api/customers/{id}` → 200 or 404.

### UC-14 Update a customer

| Field | Description |
|---|---|
| Endpoint | `PUT /api/customers/{id}` — body `name`, `email`, `phone?` (same validation as UC-12) |
| Success | 204 No Content; email stored trimmed and lower-case |
| EF | Not found → 404; email used by a different customer, in any letter case → 409; invalid body → 400 |

### UC-15 Delete a customer

| Field | Description |
|---|---|
| Endpoint | `DELETE /api/customers/{id}` |
| Success | 204 No Content |
| EF | Not found → 404; the customer has leads or bookings → **409** "Customer has associated records" (BR-07) |

### UC-16 Create a booking

| Field | Description |
|---|---|
| Endpoint | `POST /api/bookings` — body `customerId`, `startsAt`, `amount` |
| Validation | customerId > 0; amount > 0 and ≤ 1,000,000; startsAt in the future (BR-08) |
| Success | 201 Created; startsAt stored in UTC; paymentStatus `Pending` |
| EF | Customer does not exist → **404** "Customer not found" (same as UC-03); invalid body → 400 |

### UC-17 List and view bookings
`GET /api/bookings?customerId=&page=&pageSize=` → 200 paged, ordered by start time, optional customer filter.
`GET /api/bookings/{id}` → 200 or 404.

### UC-18 Update a booking

| Field | Description |
|---|---|
| Endpoint | `PUT /api/bookings/{id}` — body `startsAt`, `amount`, `paymentStatus` |
| Validation | amount > 0 and ≤ 1,000,000; paymentStatus one of Pending, Paid, Refunded, Failed. (Past start times are allowed on update) |
| Success | 204; startsAt converted to UTC |
| Rules | BR-22: a booking cannot be set to **Paid** through this update (use UC-33 for cash); a Paid booking can only stay Paid (e.g. to reschedule) or become Refunded, and its amount cannot change. Otherwise **409** "Payment status can't be changed this way" with the reason |
| EF | Not found → 404; invalid body → 400 |

### UC-19 Delete a booking
`DELETE /api/bookings/{id}` → 204 or 404.

### UC-20 Create a payment link for a booking

| Field | Description |
|---|---|
| Primary actor | Owner (through Scalar/Postman) or an automation |
| Supporting actor | Razorpay Payment Links API |
| Endpoint | `POST /api/bookings/{id}/payment-link` |
| Preconditions | Razorpay `KeyId` and `KeySecret` configured (test mode in the demo) |
| Postconditions | Booking has `paymentLinkId` (`plink_…`) and `paymentLinkUrl` (`https://rzp.io/…`) |

**MF**
1. System loads the booking (404 if missing).
2. System checks it is not already Paid.
3. System loads the customer and calls Razorpay with: amount in paise, INR, no partial payment, `reference_id = bk-{id}-{unix time}`, description "Bright Path Coaching - booking #{id}", customer name/email/phone (phone reduced to digits and `+`), Razorpay SMS/email notifications **off**, reminders off, `notes.booking_id`.
4. System saves the link id and URL on the booking and returns **200** `{ bookingId, paymentLinkId, paymentLinkUrl }`.

**AF-1 Link already exists:** the existing link is returned; Razorpay is not called again (BR-14).
**EF-1 Booking already Paid:** **409** "Already paid".
**EF-2 Razorpay error or 15 s timeout:** **502** "Payment provider error"; booking unchanged.
**EF-3 Keys not configured:** **503** "Payments not configured"; Razorpay is not called. (An existing link is still returned, since that needs no keys.)

### UC-21 Pay for a booking

| Field | Description |
|---|---|
| Primary actor | Paying Customer |
| Trigger | The owner shares the payment link (WhatsApp, email — outside the system) |
| MF | Customer opens the link → Razorpay page shows amount and description → customer pays (UPI, card, etc.) → Razorpay confirms and sends the `payment_link.paid` webhook (UC-22) |
| Postcondition | Booking becomes Paid within seconds |

### UC-22 Process Razorpay payment webhook

| Field | Description |
|---|---|
| Primary actor | Razorpay |
| Endpoint | `POST /webhooks/razorpay` — **no API key** (BR-15); authenticated by `X-Razorpay-Signature` |
| Goal | Mark the booking Paid exactly once, and only for genuine, matching payments |

**MF**
1. System reads the raw body bytes.
2. System checks the webhook secret is configured (otherwise 500 "Webhook not configured").
3. System verifies HMAC-SHA256(secret, raw body) against the hex signature, in constant time. Invalid/missing → **400** "Invalid signature", nothing stored.
4. System reads `X-Razorpay-Event-Id` (missing → 400). If that event id was already processed → **200**, nothing changes (BR-16).
5. System parses the event type and adds a `WebhookEvents` row.
6. For `payment_link.paid`: finds the booking by payment link id; if found, not already Paid and `amount_paid` (paise) equals booking amount × 100, sets `paymentStatus = Paid`, `paymentId`, `paidAt`.
7. System saves the event row and the booking change in **one transaction** and returns **200**.

**AF-1 Other event types:** event is recorded and ignored; 200.
**AF-2 No booking for the link / already Paid / amount mismatch:** event recorded, booking unchanged, reason logged; 200 (BR-17).
**AF-3 Two deliveries of the same event at the same moment:** the database primary key rejects the second insert; system returns 200.

### UC-23 Get the daily business report

| Field | Description |
|---|---|
| Endpoint | `GET /api/reports/daily?date=YYYY-MM-DD` (no date = yesterday in IST) |
| Validation | date in the future → 400 "Invalid date" |
| Success | 200 with: date, timeZone `Asia/Kolkata`, newLeads, leadsBySource, newCustomers, newBookings, paidBookings, revenue (paid bookings created that day), pendingAmount (pending bookings created that day), openLeads (all leads with status New, any date) |
| Rule | BR-18: an Indian calendar day is the UTC range [day − 5:30, day + 1 − 5:30) |

### UC-24 Get top customers by revenue

| Field | Description |
|---|---|
| Endpoint | `GET /api/reports/top-customers?days=30&limit=10` |
| Validation | days 1–365, limit 1–50, otherwise 400 |
| Success | 200 list of `{ customerId, name, email, revenue, paidBookings }` sorted by revenue desc, then customer id; Paid bookings whose `startsAt` falls in the last *days* full Indian days (today excluded) |
| NFR | Served by the covering index; measured 70 ms → 14 ms on 1M bookings |

### UC-25 Sync new leads to the CRM sheet

| Field | Description |
|---|---|
| Primary actor | Scheduler (every 15 minutes) |
| MF | Wake up API → `GET /api/leads/with-customer?status=New&pageSize=100` → one row per lead (Lead ID, Created in IST, Name, Email, Phone, Service, Message, Source, Synced At) → **append or update** in the `Leads` tab matched on Lead ID |
| Rules | BR-19: re-runs never duplicate rows. BR-20: this branch never writes the Status column |
| Limit | At most 100 new leads per run |

### UC-26 Sync owner's status changes to the API

| Field | Description |
|---|---|
| Primary actor | Owner (chooses Contacted / Qualified / Lost in the sheet), Scheduler |
| MF | Read the `Leads` tab → keep rows whose Status is not empty → `PATCH /api/leads/{Lead ID}/status` for each |
| Postcondition | The API holds the owner's status; the lead stops appearing in UC-25 once it is no longer New |

### UC-27 Deliver the daily report

| Field | Description |
|---|---|
| Primary actor | Scheduler (every day 08:00 IST) |
| MF | Wake up API → `GET /api/reports/daily` → build the report → in parallel: append-or-update one row per date in the `Reports` tab, email an HTML table to the owner, send a Telegram summary |
| Rules | BR-21: a quiet day still sends a report. Amounts use Indian grouping (₹1,25,000). Re-runs update the same date row |

### UC-28 Alert the owner when a workflow fails

| Field | Description |
|---|---|
| Trigger | Any production run of Lead Intake, CRM Sync or Daily Report fails |
| MF | Error Trigger → Telegram "Alert me": workflow name, failing node, error message, mode, execution link |
| Precondition | Error Handler is published and set as the *Error workflow* of the other three |

### UC-29 Authenticate an API caller

| Field | Description |
|---|---|
| Applies to | Every controller endpoint except `/webhooks/razorpay` |
| MF | Request carries `X-Api-Key`; system compares it to the configured `ApiKey` in constant time; match → continue |
| EF | Missing/wrong key → **401** "Missing or invalid API key."; server has no key configured → **500** "API key is not configured on the server." |
| Open | `/health`, `/openapi/v1.json` and `/scalar` are not controllers and need no key |

### UC-30 Check service health
`GET /health` → `Healthy` (200) when the database answers, `Unhealthy` (503) otherwise. Used by n8n to wake the free-plan host.

### UC-31 Browse interactive API documentation
Open `/scalar` to read every endpoint, its schema and examples, and to send requests after entering the API key.
`/openapi/v1.json` can be imported into Postman or Insomnia.

### UC-33 Record a cash payment

| Field | Description |
|---|---|
| Primary actor | Owner / Staff |
| Goal | Record money received outside Razorpay (cash, a transfer at the desk) so the booking counts as paid |
| Endpoint | `POST /api/bookings/{id}/cash-payment` — body `amount`, `recordedBy`, `note`, `receivedAt?` |
| Validation | amount > 0 and ≤ 10,00,000; recordedBy required ≤ 100; note required, 3–500 characters (how and where it was received); receivedAt not in the future |
| Success | 200 with the booking: `paymentStatus Paid`, `paymentMethod Cash`, `paymentRecordedBy`, `paymentNote`, `paidAt` = receivedAt or now |
| EF | Not found → 404; already Paid → 409; Refunded → 409 (create a new booking); amount ≠ booking amount → 409 "Amount mismatch"; invalid body → 400 |
| Notes | A Razorpay link paid later for the same booking changes nothing (the webhook sees it is already Paid); cancel the open link in Razorpay |

### UC-32 Seed or reset demo data

| Field | Description |
|---|---|
| AF-1 Automatic seed | In Development (or when `SeedDemoData = true`) at start-up: Development also applies migrations; if no customers exist, inserts 20 customers, 20 leads and 10 bookings |
| AF-2 Reset | Operator runs `sql/demo/reset-demo-data.sql` (after taking a Neon backup branch): truncates customers, leads and bookings, restarts ids and inserts a small dataset whose "yesterday" always has data |
| AF-3 Performance data | `sql/performance/01…05` add and remove 10,000 customers and 1,000,000 bookings on a **local** database only |

---

## 5. Business rules

| ID | Rule | Enforced by |
|---|---|---|
| BR-01 | A customer is identified by email; every write stores it trimmed and lower-case, and every lookup compares `lower(Email)` | `EmailAddresses.Normalize`, Customers and Leads controllers |
| BR-02 | Customer emails are unique, ignoring letter case | Unique indexes `IX_Customers_Email` and `IX_Customers_Email_Lower` (on `lower("Email")`) + 409 checks |
| BR-03 | Form submissions with a message under 10 characters or a name under 2 characters are not saved | n8n *Looks valid?*, `LeadIntakeRequestValidator` |
| BR-04 | Customer and lead from intake are saved together or not at all | DB transaction |
| BR-05 | Lists are paged; page size 1–100, default 20 | `QueryableExtensions` |
| BR-06 | Phone numbers contain only digits, spaces, `-` and a leading `+`, 7–30 characters | Validators |
| BR-07 | A customer with leads or bookings cannot be deleted; leads/bookings cannot be orphaned | 409 check + FK `Restrict` |
| BR-08 | A new booking must start in the future; amounts are > 0 and ≤ ₹10,00,000, stored with 2 decimals | Validators, `decimal(10,2)` |
| BR-09 | Contact details never reach the AI model: emails and 10+ digit runs are masked; name/email/phone fields are never sent | `PiiMasker`, `LeadTriagePrompt` |
| BR-10 | The enquiry is data, not instructions (prompt-injection defence) | Prompt fencing `<<< >>>` |
| BR-11 | The AI never guesses: invalid output is retried once, then NeedsHumanReview; triage always answers 200 | `LeadTriageService` |
| BR-12 | AI usage logs never store the enquiry or the answer | `AiCall` model |
| BR-13 | The AI only suggests; nothing is sent to the customer automatically from the draft reply | Process rule |
| BR-14 | One payment link per booking; a Paid booking cannot get a new link | `CreatePaymentLink` |
| BR-15 | The webhook is authenticated by signature, not API key | `[SkipApiKey]` + `RazorpaySignature` |
| BR-16 | Each Razorpay event is processed at most once | `WebhookEvents` primary key |
| BR-17 | A payment is applied only if the paid amount equals the booking amount and the booking is not already Paid | `ApplyPaymentLinkPaidAsync` |
| BR-18 | Report days are Indian calendar days | `IndiaTime` |
| BR-19 | CRM rows are matched on Lead ID (no duplicates) | n8n append-or-update |
| BR-20 | The owner owns the sheet's Status column; automation never overwrites it | CRM Sync design |
| BR-21 | The daily report is sent even when all numbers are zero | Daily Report workflow |
| BR-22 | A booking becomes Paid only through a verified Razorpay payment or a recorded cash payment (exact amount, who and why); a Paid booking keeps its amount and can only stay Paid or be Refunded | `BookingRules.CheckManualUpdate`, webhook, `RecordCashPayment` |

---

## 6. Non-functional requirements

| ID | Category | Requirement | How it is met |
|---|---|---|---|
| NFR-01 | Security | All business endpoints require an API key compared in constant time | `ApiKeyFilter` |
| NFR-02 | Security | Errors never leak stack traces; every error is ProblemDetails with a traceId | `GlobalExceptionHandler`, `UseStatusCodePages` |
| NFR-03 | Security | Secrets live in user-secrets (local) or environment variables (Render), never in Git | `appsettings.json` has no secrets |
| NFR-04 | Security | Payment webhooks reject forged or altered bodies | HMAC-SHA256 over raw bytes |
| NFR-05 | Privacy | Logs contain ids, outcomes and counts — never contact details or AI text | Serilog templates, `AiCall` |
| NFR-06 | Performance | Dashboard query on 1M bookings under ~15 ms on a laptop | Covering index + rewrite |
| NFR-07 | Performance | No N+1 calls for CRM sync | `GET /api/leads/with-customer` |
| NFR-08 | Reliability | AI failures never block lead handling | Retry + NeedsHumanReview + n8n continue-on-error |
| NFR-09 | Reliability | Automations survive the free host's cold start (up to ~1 min) | *Wake up API* with 60 s timeout and retries |
| NFR-10 | Reliability | Failures are visible within seconds | Error Handler Telegram alert |
| NFR-11 | Availability | `/health` reports database reachability | EF Core health check |
| NFR-12 | Maintainability | AI provider can be switched by configuration | `IChatClient` abstraction |
| NFR-13 | Quality | Automated tests run on every push and pull request | GitHub Actions `ci.yml` |
| NFR-14 | Portability | Runs as a non-root Docker container on port 8080 | `api/Dockerfile` |
| NFR-15 | Usability | Interactive, always-current API documentation | OpenAPI + Scalar |
| NFR-16 | Observability | One log line per request; AI cost and latency reportable | Serilog request logging, `GET /api/ai/usage` |

---

## 7. Data requirements (summary)

| Entity | Key data | Notes |
|---|---|---|
| Customer | Name (≤200), Email (≤300, unique), Phone (≤30), CreatedAt | |
| Lead | CustomerId, Message (≤2000), Source (≤50), Status, CreatedAt, AI fields | Status stored as text |
| Booking | CustomerId, StartsAt, Amount (10,2), PaymentStatus, CreatedAt, PaymentLinkId (unique), PaymentLinkUrl, PaymentId, PaidAt | |
| WebhookEvent | EventId (PK), EventType, ReceivedAt | Idempotency |
| AiCall | LeadId?, Model, PromptVersion, Attempt, Outcome, InputTokens, OutputTokens, DurationMs, CreatedAt | No content stored |

Full schema: [LLD §5](03-low-level-design.md#5-database-design).

---

## 8. Traceability matrix

| Use case | Code | Unit tests | System tests |
|---|---|---|---|
| UC-01 | `automations/lead-intake.json` | — | ST-01…ST-06 |
| UC-02 | `LeadsController.Intake` | UT-VAL-06, 07, 08, IT-CU-01, 02 | ST-07, ST-08 |
| UC-03…UC-08 | `LeadsController` | UT-SEC-08, UT-PAGE-01…03, IT-CU-08 | ST-09…ST-13 |
| UC-09 | `LeadsController.Triage`, `LeadTriageService`, `PiiMasker` | UT-AI-01…10, UT-PII-01…09, UT-SEC-12, IT-RT-03 | ST-20…ST-24 |
| UC-10, UC-11 | `AiController` | UT-SEC-13, UT-SEC-14 | ST-25, ST-26 |
| UC-12…UC-15 | `CustomersController`, `EmailAddresses` | UT-VAL-01…03, 08, 09, UT-EM-01…03, IT-CU-03…08 | ST-14…ST-17 |
| UC-16…UC-19 | `BookingsController`, `BookingRules` | UT-VAL-04, 05, 10, UT-BR-01…12, IT-BK-01…03 | ST-18, ST-19 |
| UC-20…UC-22 | `BookingsController.CreatePaymentLink`, `WebhooksController`, `RazorpaySignature` | UT-SIG-01…08, UT-RZ-01…04, UT-SEC-09…11, IT-BK-04, 05, IT-WH-01…05 | ST-27…ST-33 |
| UC-23 | `ReportsController.Daily`, `IndiaTime` | UT-TIME-01, 02, UT-SEC-04, 05, IT-RT-01 | ST-34…ST-37 |
| UC-24 | `ReportsController.TopCustomers` | UT-SEC-06, 07, IT-RT-02 | ST-38 |
| UC-25, UC-26 | `automations/crm-sync.json` | — | ST-39…ST-41 |
| UC-27 | `automations/daily-report.json` | — | ST-42…ST-44 |
| UC-28 | `automations/error-handler.json` | — | ST-45 |
| UC-29 | `ApiKeyFilter` | UT-SEC-01…15 | ST-46…ST-48 |
| UC-30, UC-31 | `Program.cs` | — | ST-49, ST-50 |
| UC-32 | `DbSeeder`, `sql/demo` | IT-RT-04 | ST-37, ST-51 |
| UC-33 | `BookingsController.RecordCashPayment` | UT-VAL-11…13, IT-BK-06, 07, IT-WH-06 | ST-55 |
| NFR-06 | `sql/performance`, index migration | — | ST-52 |
| NFR-05 | Logging, `AiCall` | UT-AI-06 | ST-53 |
| NFR-13, NFR-14 | `ci.yml`, `Dockerfile` | — | ST-54 |
