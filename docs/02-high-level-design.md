# ServiceDesk — High-Level Design (HLD)

| Item | Value |
|---|---|
| Version | 1.1 — 15 December 2026 (review findings fixed) |
| Author | Narasimha Murthy SN |
| Scope | Whole system: API, database, n8n automations, AI triage, payments, hosting |
| Detail level | Components, interfaces, deployment, cross-cutting concerns. Class/method detail is in the [LLD](03-low-level-design.md) |

---

## 1. System context

ServiceDesk turns a coaching business's enquiries into tracked leads, triaged and alerted within seconds, and
turns bookings into paid bookings without manual matching. The **ServiceDesk API** is the single source of
truth; everything else plugs into it.

```mermaid
flowchart TB
  Prospect([Prospect]) -->|fills form| Form[n8n Form<br/>Book a free discovery call]
  Owner([Owner]) -->|reads alerts| TG[Telegram]
  Owner -->|works leads, sets Status| Sheet[Google Sheet CRM]
  Owner -->|reads 8 AM report| Mail[Owner mailbox]
  Owner -->|creates bookings and payment links| Scalar[Scalar API docs / Postman]
  Payer([Paying customer]) -->|pays| RZPPage[Razorpay hosted payment page]

  subgraph ServiceDesk
    N8N[n8n workflows]
    API[ServiceDesk API<br/>ASP.NET Core .NET 10]
    DB[(PostgreSQL)]
  end

  Form --> N8N
  N8N <-->|HTTPS + X-Api-Key| API
  Scalar -->|HTTPS + X-Api-Key| API
  API --> DB
  API -->|masked enquiry| Gemini[Google Gemini<br/>OpenAI-compatible API]
  API -->|create payment link| RZP[Razorpay API]
  RZPPage --> RZP
  RZP -->|signed webhook| API
  N8N --> TG
  N8N <--> Sheet
  N8N -->|SMTP| Mail
  N8N -->|SMTP welcome email| Prospect
```

## 2. Architecture overview

The system is a **layered monolithic API** with **workflow-based integration** around it:

| Layer | Responsibility | Technology |
|---|---|---|
| Presentation / channels | Form, emails, Telegram, Google Sheet, API docs, Razorpay page | n8n Form Trigger, SMTP, Telegram Bot API, Google Sheets, Scalar, Razorpay |
| Orchestration | Event- and time-driven glue: intake, CRM sync, reporting, failure alerts | n8n (Docker) |
| API | Business rules, validation, security, persistence, AI and payment integration | ASP.NET Core 10 controllers |
| Domain services | AI triage, PII masking, Razorpay client and signature, India time | C# services/static helpers |
| Data access | ORM for CRUD, hand-tuned SQL for reporting | EF Core 10 (Npgsql), Dapper |
| Storage | Relational data | PostgreSQL 17 (local Docker) / Neon (cloud) |

Key design principle: **the API counts and decides, n8n delivers.** Totals, validation and state changes all live
in one tested place, so the sheet, the email and any future dashboard always agree.

## 3. Component design

```mermaid
flowchart LR
  subgraph API[ServiceDesk.Api]
    direction TB
    subgraph Pipeline[HTTP pipeline]
      EH[Exception handler<br/>ProblemDetails]
      SL[Serilog request logging]
      AK[ApiKeyFilter]
      FV[FluentValidationFilter]
    end
    subgraph Controllers
      CC[CustomersController]
      LC[LeadsController]
      BC[BookingsController]
      RC[ReportsController]
      AC[AiController]
      WC[WebhooksController]
    end
    subgraph Services
      LTS[LeadTriageService]
      PM[PiiMasker]
      AUR[EfAiUsageRecorder]
      RPC[RazorpayClient]
      RPS[RazorpaySignature]
      IT[IndiaTime]
      QE[Paging extension]
    end
    CTX[AppDbContext<br/>EF Core]
    DAP[Dapper query]
  end
  Pipeline --> Controllers
  LC --> LTS
  AC --> LTS
  LTS --> PM
  LTS --> AUR
  LTS --> CHAT[IChatClient]
  BC --> RPC
  WC --> RPS
  RC --> IT
  RC --> DAP
  Controllers --> CTX
  AUR --> CTX
  CTX --> PG[(PostgreSQL)]
  DAP --> PG
  CHAT --> GEM[Gemini]
  RPC --> RZ[Razorpay]
```

| Component | Responsibility | Depends on |
|---|---|---|
| `CustomersController` | Customer CRUD, unique email, delete protection | AppDbContext |
| `LeadsController` | Lead CRUD, status changes, intake (find-or-create customer), lead+customer listing, AI triage | AppDbContext, LeadTriageService |
| `BookingsController` | Booking CRUD, payment link creation | AppDbContext, RazorpayClient |
| `ReportsController` | Daily report (EF Core), top customers (Dapper, tuned SQL) | AppDbContext, IndiaTime |
| `AiController` | Triage preview without saving, AI usage report | LeadTriageService, AppDbContext |
| `WebhooksController` | Razorpay webhook: signature, idempotency, payment application | AppDbContext, RazorpaySignature |
| `LeadTriageService` | Mask → prompt → call model → validate → retry → fallback; records every attempt | IChatClient, IAiUsageRecorder, AiOptions |
| `PiiMasker` | Replace emails and 10+ digit runs before AI | — |
| `RazorpayClient` | Create Payment Links via Razorpay REST API | HttpClient, RazorpayOptions |
| `RazorpaySignature` | HMAC-SHA256 verification, constant time | — |
| `ApiKeyFilter` | Authorisation filter on every controller | Configuration `ApiKey` |
| `FluentValidationFilter` | Runs the matching validator for each action argument | FluentValidation validators |
| `GlobalExceptionHandler` | Logs and converts unhandled exceptions to safe 500 ProblemDetails | IProblemDetailsService |
| n8n *Lead Intake* | Form → validate → API intake → email + triage → Telegram | API, SMTP, Telegram |
| n8n *CRM Sync* | Every 15 min: new leads → sheet; sheet status → API | API, Google Sheets |
| n8n *Daily Report* | Every day 08:00 IST: report → sheet + email + Telegram | API, Google Sheets, SMTP, Telegram |
| n8n *Error Handler* | Telegram alert for any failed production run | Telegram |

## 4. Interfaces

### 4.1 REST API (inbound)

Base URL (live): `https://servicedesk.narasimhasn.com`. JSON, enums as strings, errors as ProblemDetails.

| Group | Endpoints | Auth |
|---|---|---|
| Customers | `GET/POST /api/customers`, `GET/PUT/DELETE /api/customers/{id}` | API key |
| Leads | `GET/POST /api/leads`, `GET /api/leads/with-customer`, `GET/DELETE /api/leads/{id}`, `PATCH /api/leads/{id}/status`, `POST /api/leads/intake`, `POST /api/leads/{id}/triage` | API key |
| Bookings | `GET/POST /api/bookings`, `GET/PUT/DELETE /api/bookings/{id}`, `POST /api/bookings/{id}/payment-link` | API key |
| Reports | `GET /api/reports/daily`, `GET /api/reports/top-customers` | API key |
| AI | `POST /api/ai/triage-preview`, `GET /api/ai/usage` | API key |
| Webhooks | `POST /webhooks/razorpay` | Razorpay signature |
| Platform | `GET /health`, `GET /openapi/v1.json`, `GET /scalar` | Open |

23 key-protected endpoints, plus the webhook and the health check (25 in total). Full contracts: [LLD §4](03-low-level-design.md#4-api-design).

### 4.2 Outbound integrations

| System | Direction | Protocol / auth | Purpose | Failure handling |
|---|---|---|---|---|
| Google Gemini | API → | HTTPS, OpenAI-compatible, API key | Lead triage | 15 s timeout, 1 retry, NeedsHumanReview |
| Razorpay | API → | HTTPS REST, Basic auth (key id/secret) | Create Payment Link | 15 s timeout, 502 to caller |
| Razorpay | → API | HTTPS webhook, HMAC-SHA256 signature | Payment confirmation | Retries by Razorpay; idempotent receiver |
| Google Sheets | n8n ↔ | Service account | CRM and Reports tabs | n8n Error Handler |
| SMTP | n8n → | SMTP credentials | Welcome email, daily report | Continue on error (welcome) |
| Telegram | n8n → | Bot token | Owner alerts | Continue on error |

## 5. Data design (overview)

```mermaid
erDiagram
  Customers ||--o{ Leads : "has"
  Customers ||--o{ Bookings : "has"
  Leads ||--o{ AiCalls : "triage attempts (optional link)"
  Bookings ||..o{ WebhookEvents : "paid by (logical)"
  Customers {
    int Id PK
    string Email UK
  }
  Leads {
    int Id PK
    int CustomerId FK
    string Status
  }
  Bookings {
    int Id PK
    int CustomerId FK
    string PaymentStatus
    string PaymentLinkId UK
  }
  WebhookEvents {
    string EventId PK
  }
  AiCalls {
    int Id PK
    int LeadId "nullable, no FK"
  }
```

Five tables, six EF Core migrations (the sixth lower-cases stored emails and adds a case-insensitive unique index). All timestamps are stored in UTC; reports convert to IST.
Detail: [LLD §5](03-low-level-design.md#5-database-design).

## 6. Deployment architecture

```mermaid
flowchart LR
  Dev[Developer laptop] -->|git push| GH[GitHub repo<br/>narasimhasn06/servicedesk]
  GH -->|Actions: restore, build, test| CI[GitHub Actions]
  GH -->|auto deploy| Render[Render Web Service<br/>Docker, aspnet:10.0, port 8080, non-root]
  CF[Cloudflare DNS<br/>servicedesk.narasimhasn.com] --> Render
  Render --> Neon[(Neon PostgreSQL<br/>Singapore)]
  subgraph Local[Owner / developer machine]
    N8N[n8n container<br/>127.0.0.1:5678, TZ Asia/Kolkata]
    PG[(postgres:17-alpine<br/>127.0.0.1:5432)]
  end
  N8N -->|HTTPS| CF
```

| Environment | API | Database | Migrations | Seeding |
|---|---|---|---|---|
| Development | `dotnet run` (https://localhost:7086) | Docker Postgres via `compose.yaml` | Automatic at start-up | Automatic (`DbSeeder`) |
| Testing (xUnit) | `WebApplicationFactory`, environment `Testing` | Unit tests: none. Integration tests: throwaway PostgreSQL 17 container (Testcontainers) | All, applied by the test fixture | None (the seeder is tested on its own database) |
| Production (Render) | Docker image from `api/Dockerfile` | Neon (cloud) | Manual, deliberate step | Only if `SeedDemoData=true`; reset via SQL script |

Configuration is layered: `appsettings.json` (non-secret) → user-secrets (local) → environment variables on Render
(`ApiKey`, `ConnectionStrings__ServiceDesk`, `Razorpay__*`, `Ai__ApiKey`).

The free Render plan sleeps after 15 idle minutes; every n8n workflow first calls `/health` with a long timeout and
retries so a cold start (up to ~1 minute) never loses a lead.

## 7. Key end-to-end flows

### 7.1 Lead to alert

```mermaid
sequenceDiagram
  autonumber
  actor P as Prospect
  participant F as n8n Lead Intake
  participant A as ServiceDesk API
  participant D as PostgreSQL
  participant G as Gemini
  participant T as Telegram
  P->>F: Submit form
  F->>F: Clean + validate (msg ≥ 10, name ≥ 2)
  F->>A: GET /health (wake up)
  F->>A: POST /api/leads/intake
  A->>D: find-or-create customer + insert lead (1 transaction)
  A-->>F: 201 leadId, customerId, isNewCustomer
  par welcome email
    F->>P: Welcome email (SMTP)
  and triage
    F->>A: POST /api/leads/{id}/triage
    A->>G: masked enquiry (≤ 2 attempts, 15 s each)
    G-->>A: JSON triage
    A->>D: save suggestion + AiCalls rows
    A-->>F: 200 Done / NeedsHumanReview
  end
  F->>T: 🔥 HOT lead / New lead + AI summary
```

### 7.2 Booking to paid

```mermaid
sequenceDiagram
  autonumber
  actor O as Owner
  participant A as ServiceDesk API
  participant R as Razorpay
  actor C as Customer
  O->>A: POST /api/bookings
  O->>A: POST /api/bookings/{id}/payment-link
  A->>R: Create Payment Link (amount in paise)
  R-->>A: plink id + short URL
  A-->>O: paymentLinkUrl
  O->>C: Share link (outside system)
  C->>R: Pay
  R->>A: POST /webhooks/razorpay (signed)
  A->>A: verify signature, check event id, check amount
  A-->>R: 200
  Note over A: Booking = Paid, event recorded, one transaction
```

### 7.3 Scheduled flows
- **CRM Sync** every 15 minutes: new leads → sheet (upsert on Lead ID); owner's statuses → `PATCH` status.
- **Daily Report** at 08:00 IST: `GET /api/reports/daily` → Reports row + email + Telegram.
- **Error Handler**: any failed production run → Telegram.

All page-by-page flows: [Flows & architecture](07-system-flows-and-architecture.md).

## 8. Cross-cutting concerns

| Concern | Design |
|---|---|
| Authentication | Shared API key in `X-Api-Key`, compared with `CryptographicOperations.FixedTimeEquals`; webhook uses HMAC signature instead (`[SkipApiKey]`) |
| Authorisation | Single role (key holder). Staff logins/roles are a documented next step |
| Validation | FluentValidation per request type via a global action filter → 400 ValidationProblemDetails |
| Error handling | `AddProblemDetails` + `GlobalExceptionHandler` (500) + `UseStatusCodePages` (empty 404/405) — no stack traces |
| Logging | Serilog: console everywhere, daily rolling file (7 days) in Development only; one line per request; structured properties, no PII |
| Privacy | PII masking before AI; AI content never logged; demo uses fictional data only on the free AI tier |
| Idempotency | Payment link: one per booking. Webhook: event id is a primary key. CRM: upsert on Lead ID. Reports: upsert on Date |
| Transactions | Intake (customer + lead) and webhook (event + booking) are atomic |
| Time | UTC in storage; IST (fixed +05:30, no DST) for report days |
| Performance | Indexes on lead status/createdAt, booking startsAt, covering index for revenue; paging cap 100; N+1 removed |
| Resilience | AI: timeout + retry + fallback. Razorpay: 15 s timeout → 502. n8n: wake-up, retries, continue-on-error, error workflow |
| Observability | Health check, request logs, AI usage endpoint, n8n executions list, Telegram failure alerts |
| CI/CD | GitHub Actions on every push and PR: build, 79 unit tests and 25 PostgreSQL integration tests; Render auto-deploys `main` |

## 9. Technology stack

C# · ASP.NET Core (.NET 10 LTS, SDK 10.0.400) · Entity Framework Core 10 + Npgsql · Dapper · FluentValidation 12 ·
Serilog · Microsoft.Extensions.AI 11 (OpenAI client → Gemini `gemini-3.1-flash-lite`) · Scalar + OpenAPI ·
PostgreSQL 17 / Neon · n8n · Docker · Render · Cloudflare DNS · GitHub Actions · xUnit · Testcontainers · Razorpay (test mode) ·
Google Sheets · Telegram Bot API · SMTP · PowerShell tools.

## 10. Design decisions

| Decision | Reason | Trade-off |
|---|---|---|
| One API as the source of truth; n8n only orchestrates | Rules and numbers tested in one place | n8n depends on API availability |
| API key instead of user logins | Enough for a single-owner demo and machine callers | No per-user audit; JWT/roles are the next step |
| `IChatClient` abstraction | Switch AI provider by configuration | Lowest-common-denominator features |
| AI never guesses; NeedsHumanReview fallback | Trust: wrong automation is worse than none | Some leads need a manual read |
| Webhook signature over raw bytes before parsing | Any re-serialisation would break or weaken the check | Body is buffered in memory |
| Event id as primary key | Database guarantees exactly-once even under parallel retries | One extra table |
| Dapper for the dashboard query | Full control of SQL shape for an index-only scan | Raw SQL to maintain |
| Emails stored lower-case and matched on `lower(Email)` with its own unique index | Same customer whatever the letter case; works for rows saved before the rule | One extra index |
| Paid only through the verified webhook or a recorded cash payment | Revenue can't be edited by hand; every Paid booking has a payment id or a named person and reason | Cash records rely on staff honesty (who and why are stored) |
| Fixed IST offset instead of a TZ database | India has no DST; identical behaviour on Windows/Linux/Docker | India-only |
| Migrations manual in production | No surprise schema changes on a live database | One more deploy step |

## 11. Constraints, assumptions and known limitations

- Free hosting: cold starts up to ~1 minute; n8n runs locally, so schedules run only while that machine is on.
- The payment link is returned to the owner; sending it to the customer is manual.
- CRM Sync handles at most 100 new leads per run.
- The AI free tier may use requests to improve the provider's products; only fictional data is sent.
- Single tenant, single currency (INR), single time zone (IST).
