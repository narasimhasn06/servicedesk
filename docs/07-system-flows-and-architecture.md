# ServiceDesk — System Flows and Architecture Diagrams

| Item | Value |
|---|---|
| Version | 1.1 — 15 December 2026 |
| Author | Narasimha Murthy SN |
| Contents | Overall architecture, deployment, the end-to-end journey, **page-by-page flows from start to end**, request pipeline, state machines, scheduled flows and data flow |

ServiceDesk has no custom web front end of its own. Its "pages" are the screens people actually touch:
the n8n enquiry form, the emails, the Telegram alerts, the Google Sheet tabs, the Scalar API page and the Razorpay
payment page. Each one is described below in the order a lead travels through the system.

---

## 1. Overall system architecture

```mermaid
flowchart LR
  subgraph People
    V([Prospect])
    O([Owner])
    C([Paying customer])
  end

  subgraph Channels[Pages and channels]
    P1[P1 Enquiry form]
    P3[P3 Welcome email]
    P4[P4 Telegram alerts]
    P5[P5 Sheet: Leads]
    P9[P9 Report email + P10 Sheet: Reports]
    P6[P6 Scalar API page]
    P7[P7 Razorpay payment page]
  end

  subgraph N8N[n8n workflows]
    WI[Lead Intake]
    WC[CRM Sync<br/>every 15 min]
    WD[Daily Report<br/>08:00 IST]
    WE[Error Handler]
  end

  subgraph API[ServiceDesk API on Render]
    PIPE[Pipeline<br/>errors, logging,<br/>API key, validation]
    CTRL[Controllers<br/>Customers, Leads, Bookings,<br/>Reports, Ai, Webhooks]
    SVC[Services<br/>Triage, PII masking,<br/>Razorpay, IndiaTime]
    PIPE --> CTRL --> SVC
  end

  DB[(PostgreSQL - Neon)]
  GEM[Google Gemini]
  RZP[Razorpay API]

  V --> P1 --> WI
  WI --> P3 --> V
  WI --> P4 --> O
  O <--> P5 <--> WC
  WD --> P9 --> O
  O --> P6 --> PIPE
  C --> P7 --> RZP
  WI --> PIPE
  WC --> PIPE
  WD --> PIPE
  WI & WC & WD -. failure .-> WE --> P4
  CTRL --> DB
  SVC --> GEM
  SVC --> RZP
  RZP -->|signed webhook| PIPE
```

## 2. Deployment view

```mermaid
flowchart LR
  subgraph GitHub
    Repo[servicedesk repo] --> Actions[Actions: restore, build, test]
  end
  Repo -->|auto deploy| Render
  subgraph Render[Render - free web service]
    Container[Docker: aspnet 10.0<br/>non-root, port 8080]
  end
  DNS[Cloudflare DNS<br/>servicedesk.narasimhasn.com] --> Container
  Container --> Neon[(Neon PostgreSQL<br/>Singapore)]
  Container --> Gemini[Gemini API]
  Container --> RazorpayAPI[Razorpay API]
  RazorpayAPI -->|webhook| DNS
  subgraph Machine[Owner or developer machine - Docker Compose]
    N8N[n8n 127.0.0.1:5678]
    LocalPG[(Postgres 17 127.0.0.1:5432<br/>local development)]
  end
  N8N -->|HTTPS| DNS
  N8N --> Google[Google Sheets]
  N8N --> SMTP[SMTP]
  N8N --> TG[Telegram Bot API]
```

## 3. End-to-end journey (start to end)

```mermaid
flowchart LR
  S([Visitor]) --> P1[P1 Enquiry form] --> P2[P2 Thank-you page]
  P1 -->|valid| API1[[API: intake]]
  P1 -->|invalid| P4R[P4 Rejected alert]
  API1 --> P3[P3 Welcome email]
  API1 --> AI[[API: AI triage]] --> P4[P4 Lead alert]
  API1 -->|within 15 min| P5[P5 Sheet: Leads row]
  P5 -->|owner sets Status| API2[[API: PATCH status]]
  P4 --> O([Owner replies])
  O --> P6[P6 Scalar: create booking + payment link]
  P6 --> SH([Owner shares link])
  SH --> P7[P7 Razorpay payment page]
  P7 --> WH[[API: webhook - booking Paid]]
  WH -->|next morning 08:00| P9[P9 Daily report email]
  P9 --- P10[P10 Sheet: Reports row]
  P9 --- P11[P11 Telegram summary]
  WH --> E([End: paid booking counted in revenue])
```

| Step | Page / touchpoint | Actor | Duration |
|---|---|---|---|
| 1 | P1 Enquiry form → P2 Thank-you | Visitor | ~1 min |
| 2 | P3 Welcome email | System → visitor | seconds |
| 3 | P4 Telegram lead alert (with AI suggestion) | System → owner | seconds (≤ ~1 min on cold start) |
| 4 | P5 Sheet `Leads` | System ↔ owner | ≤ 15 min |
| 5 | P6 Scalar: booking + payment link | Owner | ~2 min |
| 6 | P7 Razorpay payment page | Customer | ~1 min |
| 7 | Booking Paid via webhook | Razorpay → system | seconds |
| 8 | P9/P10/P11 Daily report | System → owner | next day 08:00 IST |

---

## 4. Page-by-page flows

### P1 — Enquiry form ("Book a free discovery call")

| Item | Detail |
|---|---|
| Who | Prospect |
| Hosted by | n8n Form Trigger (production URL) |
| Fields | Name*, Email* (email), Phone (placeholder `+91 98765 43210`), Service (Career coaching / Relationship coaching / Work-life balance / Group workshop), Message (textarea) |
| Exits | P2 thank-you page; then P3 + P4 (valid) or P4 rejected alert (invalid) |

```mermaid
flowchart TD
  A([Open form URL]) --> B[Fill in fields]
  B --> C{Name and Email filled,<br/>email format OK?}
  C -- no --> B
  C -- yes --> D[Submit]
  D --> P2[P2 Thank-you page]
  D --> E[Prepare lead:<br/>trim, lower-case email,<br/>message prefixed with the service, source = website-form]
  E --> F{Message ≥ 10 chars<br/>and name ≥ 2?}
  F -- no --> R[Telegram: Rejected form submission - not saved]
  F -- yes --> G[GET /health - wake API, 60 s, 5 retries]
  G --> H[POST /api/leads/intake - 5 retries]
  H -- 201 --> I{{Fan out}}
  H -- fails --> X[Error Handler alert]
  I --> P3[P3 Welcome email]
  I --> T[POST /api/leads/id/triage]
  T --> P4[P4 Lead alert]
```

### P2 — Thank-you page

Shown by n8n immediately after submit: *"Thanks! Check your inbox — we've sent you a confirmation"*. No further
actions; the visitor's journey continues in their mailbox (P3).

### P3 — Welcome email (to the prospect)

| Item | Detail |
|---|---|
| Sent by | n8n *Welcome email* (SMTP), right after the lead is saved |
| Subject | "Thanks for reaching out, {first name}!" |
| Body | Thanks for the interest in the chosen service; reply within one business day to book the free discovery call; reference **#leadId**; signed Bright Path Coaching |

### P4 — Telegram alerts (to the owner)

```mermaid
flowchart TD
  A[Triage response] --> B{priority = hot?}
  B -- yes --> H[Title: 🔥 HOT lead #id]
  B -- no --> N[Title: New lead #id]
  H --> C
  N --> C{new customer?}
  C -- yes --> C1[- new customer]
  C -- no --> C2[- returning customer]
  C1 --> D
  C2 --> D{AI status}
  D -- Done --> D1[AI: priority · service]
  D -- NeedsHumanReview --> D2[AI: needs your review]
  D -- call failed --> D3[AI: not available]
  D1 --> E[Summary, Name, Email, Service,<br/>first 200 chars of message]
  D2 --> E
  D3 --> E
```

Other alerts on the same chat: **Rejected form submission (not saved)** (P1), **Daily report** summary (P11) and
**Workflow failed** (P12).

### P5 — Google Sheet, `Leads` tab (CRM)

```mermaid
sequenceDiagram
  autonumber
  participant S as Schedule (15 min)
  participant N as n8n CRM Sync
  participant A as ServiceDesk API
  participant G as Sheet: Leads
  actor O as Owner
  S->>N: trigger
  N->>A: GET /health
  par Branch A - new leads to sheet
    N->>A: GET /api/leads/with-customer?status=New&pageSize=100
    A-->>N: leads + customer name, email, phone (1 query)
    N->>N: Split, build row (Created in IST, Synced At)
    N->>G: Append or update, matched on Lead ID (Status untouched)
  and Branch B - owner status to API
    N->>G: Read all rows
    G-->>N: rows
    N->>N: Keep rows with Status
    N->>A: PATCH /api/leads/{Lead ID}/status
  end
  O->>G: Picks Contacted / Qualified / Lost
  Note over O,G: Picked up on the next run
```

### P6 — Scalar API page (owner and developer workspace)

Entry: `https://servicedesk.narasimhasn.com/scalar` → choose endpoint → add `X-Api-Key` → Send.

```mermaid
flowchart LR
  A([Open /scalar]) --> K[Add X-Api-Key header]
  K --> M{What do you need?}
  M --> CU[Customers]
  M --> LE[Leads]
  M --> BO[Bookings]
  M --> RE[Reports]
  M --> AI[AI]
  CU --> CU1[GET list A-Z, paged] & CU2[GET by id] & CU3[POST create - 409 if email exists, any case] & CU4[PUT update] & CU5[DELETE - 409 if it has leads/bookings]
  LE --> LE1[GET list, filter by status] & LE2[GET with-customer] & LE3[GET by id - AI fields] & LE4[POST create / intake] & LE5[PATCH status] & LE6[POST triage] & LE7[DELETE]
  BO --> BO1[GET list, filter by customer] & BO2[POST create - future start, amount 1..10,00,000] & BO3[PUT update - never to Paid] & BO4[DELETE] & BO5[POST payment-link]
  RE --> RE1[GET daily - default yesterday IST] & RE2[GET top-customers]
  AI --> AI1[POST triage-preview - saves nothing] & AI2[GET usage]
  BO5 --> P7[P7 share link with customer]
```

**Booking and payment-link sub-flow**

```mermaid
flowchart TD
  A[POST /api/bookings] --> V{Valid? future start,<br/>amount > 0}
  V -- no --> E400[400 field errors]
  V -- yes --> C{Customer exists?}
  C -- no --> E404[404 Customer not found]
  C -- yes --> B[201 booking - Pending]
  B --> L[POST /api/bookings/id/payment-link]
  L --> P{Already Paid?}
  P -- yes --> E409b[409 Already paid]
  P -- no --> X{Link already exists?}
  X -- yes --> R1[200 same link]
  X -- no --> K{Razorpay keys set?}
  K -- no --> E503[503 Payments not configured]
  K -- yes --> RZ[Razorpay: create link, amount in paise,<br/>notifications off]
  RZ -- error/timeout --> E502[502 Payment provider error]
  RZ -- ok --> R2[200 plink id + rzp.io URL, saved on booking]
```

### P7 — Razorpay payment page

```mermaid
sequenceDiagram
  autonumber
  actor C as Customer
  participant R as Razorpay page
  participant W as API /webhooks/razorpay
  participant D as Database
  C->>R: Open rzp.io link
  R-->>C: Amount, "Bright Path Coaching - booking #id"
  C->>R: Pay (UPI / card - test mode in demo)
  R-->>C: Payment successful
  R->>W: payment_link.paid + X-Razorpay-Signature + X-Razorpay-Event-Id
  W->>W: HMAC check on raw body (400 if forged)
  W->>D: Event id seen? (200 if repeat)
  W->>D: Booking by link id, not Paid, amount matches
  W->>D: Booking Paid + event row (one transaction)
  W-->>R: 200
```

### P8 — Booking status after payment (API view)

`GET /api/bookings/{id}` → `paymentStatus: "Paid"`, `paymentId: "pay_…"`, `paidAt`. No page of its own; visible in
Scalar and counted in the next daily report and in top customers.

### P9 — Daily report email, P10 — `Reports` tab, P11 — Telegram summary

```mermaid
sequenceDiagram
  autonumber
  participant S as Schedule 08:00 IST
  participant N as n8n Daily Report
  participant A as ServiceDesk API
  participant G as Sheet: Reports
  participant M as Owner mailbox
  participant T as Telegram
  S->>N: trigger
  N->>A: GET /health
  N->>A: GET /api/reports/daily (yesterday IST)
  A-->>N: leads by source, customers, bookings, revenue, pending, open leads
  N->>N: Build report (Indian number format, Sent At)
  par
    N->>G: Append or update row matched on Date
  and
    N->>M: "Bright Path daily report – date" HTML table
  and
    N->>T: Daily report summary
  end
```

### P12 — Failure alert and health page

```mermaid
flowchart LR
  F[Any production run of Lead Intake,<br/>CRM Sync or Daily Report fails] --> ET[Error Trigger]
  ET --> TG[Telegram: Workflow failed: name<br/>Node, Error, Mode, Open link]
  H([Anyone]) --> HC[GET /health] --> DB{Database answers?}
  DB -- yes --> OK[Healthy 200]
  DB -- no --> BAD[Unhealthy 503]
```

---

## 5. API request processing flow (every call)

```mermaid
flowchart TD
  R([HTTPS request]) --> LOG[Serilog request logging]
  LOG --> RT{Route}
  RT -- /health --> HC[Health check]
  RT -- /scalar, /openapi --> DOC[Docs - open]
  RT -- unknown --> NF[404 ProblemDetails]
  RT -- controller --> SK{SkipApiKey? - webhook}
  SK -- yes --> BIND
  SK -- no --> CFG{ApiKey configured?}
  CFG -- no --> E500[500 not configured]
  CFG -- yes --> KEY{X-Api-Key matches<br/>constant time?}
  KEY -- no --> E401[401]
  KEY -- yes --> BIND[Model binding<br/>enums as strings]
  BIND -- bad JSON/enum --> E400a[400]
  BIND --> VAL{FluentValidation}
  VAL -- fails --> E400[400 field errors]
  VAL -- ok --> ACT[Controller action]
  ACT -- business rule --> E4xx[404 / 409 / 502 ProblemDetails]
  ACT -- exception --> GEH[GlobalExceptionHandler: log + 500 with traceId]
  ACT -- ok --> OK[200 / 201 / 204]
```

## 6. Lead intake and AI triage — detailed sequence

```mermaid
sequenceDiagram
  autonumber
  participant N as n8n
  participant L as LeadsController
  participant DB as PostgreSQL
  participant T as LeadTriageService
  participant M as PiiMasker
  participant G as Gemini
  participant U as AiCalls
  N->>L: POST /api/leads/intake
  L->>DB: BEGIN
  L->>DB: SELECT customer by lower(email)
  alt not found
    L->>DB: INSERT customer
  end
  L->>DB: INSERT lead (New)
  L->>DB: COMMIT
  L-->>N: 201 leadId, customerId, isNewCustomer
  N->>L: POST /api/leads/{id}/triage
  L->>T: TriageAsync(message, id)
  T->>M: Mask(message)
  M-->>T: masked text, counts
  loop attempt 1..2
    T->>G: prompt v2 + fenced enquiry (timeout 15 s)
    alt valid JSON and rules pass
      G-->>T: TriageResult
      T->>U: ok
    else invalid / timeout / provider error
      T->>U: invalid / timeout / provider-error
    end
  end
  T-->>L: Done or NeedsHumanReview
  L->>DB: UPDATE lead AI fields, AiTriagedAt
  L-->>N: 200 LeadTriageResponse
```

## 7. State machines

### 7.1 Lead status

```mermaid
stateDiagram-v2
  [*] --> New: intake / create
  New --> Contacted: owner sets in sheet or PATCH
  New --> Qualified
  New --> Lost
  Contacted --> Qualified
  Contacted --> Lost
  Qualified --> Lost
  Contacted --> New: PATCH (allowed)
  Qualified --> Contacted: PATCH (allowed)
  New --> [*]: DELETE
  Lost --> [*]: DELETE
```
Any status can be set to any other through `PATCH /api/leads/{id}/status`; the arrows show the normal path.
Only `New` leads are pushed to the sheet and counted as *open*.

### 7.2 Booking payment status

```mermaid
stateDiagram-v2
  [*] --> Pending: POST /api/bookings
  Pending --> Pending: payment link created (link id stored)
  Pending --> Paid: webhook payment_link.paid, amount matches
  Pending --> Paid: cash-payment (amount matches, who and why)
  Failed --> Paid: cash-payment
  Pending --> Failed: PUT (manual)
  Failed --> Pending: PUT (manual)
  Paid --> Paid: PUT reschedule (amount locked)
  Paid --> Refunded: PUT (manual)
  Pending --> [*]: DELETE
```
Paid can only be reached through a verified Razorpay webhook or a recorded cash payment (exact amount, who and why); `PUT` to Paid, a Paid booking back to Pending/Failed, or a
changed amount on a Paid booking is refused with 409 (`BookingRules`).

### 7.3 AI triage status on a lead

```mermaid
stateDiagram-v2
  [*] --> NotTriaged: lead created (AiStatus null)
  NotTriaged --> Done: valid answer (attempt 1 or 2)
  NotTriaged --> NeedsHumanReview: two failed attempts
  Done --> Done: re-triage
  Done --> NeedsHumanReview: re-triage fails
  NeedsHumanReview --> Done: re-triage succeeds
```

## 8. Data flow diagram (level 1)

```mermaid
flowchart LR
  Prospect([Prospect]) -->|name, email, phone, service, message| D1((1 Capture enquiry))
  D1 -->|clean lead| D2((2 Store customer and lead))
  D2 <--> S1[(Customers / Leads)]
  D2 -->|message only| D3((3 Mask and triage))
  D3 -->|masked text| Gemini([Gemini])
  Gemini -->|JSON suggestion| D3
  D3 -->|suggestion| S1
  D3 -->|attempt metrics only| S2[(AiCalls)]
  S1 -->|open leads + contact| D4((4 Sync CRM))
  D4 <--> Sheet([Google Sheet])
  Owner([Owner]) -->|booking| D5((5 Bookings and payments))
  D5 <--> S3[(Bookings)]
  D5 -->|amount, customer| Razorpay([Razorpay])
  Razorpay -->|signed event| D5
  D5 --> S4[(WebhookEvents)]
  S1 --> D6((6 Report))
  S3 --> D6
  D6 -->|daily numbers| Owner
```

## 9. Diagram index

| # | Diagram | Section |
|---|---|---|
| 1 | Overall system architecture | §1 |
| 2 | Deployment view | §2 |
| 3 | End-to-end journey | §3 |
| 4 | P1 form flow | §4 |
| 5 | P4 alert composition | §4 |
| 6 | P5 CRM sync sequence | §4 |
| 7 | P6 Scalar navigation | §4 |
| 8 | P6 booking and payment-link flow | §4 |
| 9 | P7 payment and webhook sequence | §4 |
| 10 | P9–P11 daily report sequence | §4 |
| 11 | P12 failure alert and health | §4 |
| 12 | API request pipeline | §5 |
| 13 | Intake + triage sequence | §6 |
| 14–16 | State machines (lead, booking, AI) | §7 |
| 17 | Data flow diagram | §8 |

More diagrams: component, class and ER diagrams in the [HLD](02-high-level-design.md) and [LLD](03-low-level-design.md).
