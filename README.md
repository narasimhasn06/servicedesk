# ServiceDesk — Lead-to-Payment Automation Demo

[![CI](https://github.com/narasimhasn06/servicedesk/actions/workflows/ci.yml/badge.svg)](https://github.com/narasimhasn06/servicedesk/actions/workflows/ci.yml)

A portfolio system for a fictional coaching business, **"Bright Path Coaching"**, built in public by
[Narasimha Murthy SN](https://github.com/narasimhasn06) to show four freelance services working together.

## Live demo

- 👤 Portfolio and case studies: https://narasimha-automation.vercel.app
- 🌐 API docs: https://servicedesk-api-tpzr.onrender.com/scalar
- 📮 Postman / Insomnia: import `https://servicedesk-api-tpzr.onrender.com/openapi/v1.json`, then add an `X-Api-Key` header.
- ❤️ Health: https://servicedesk-api-tpzr.onrender.com/health
- 🔑 Endpoints require an `X-Api-Key` header — contact me for a demo key.
- ⏳ Hosted on a free plan: the first request after 15 idle minutes can take up to a minute while the service wakes up.

## Videos

[![ServiceDesk full walkthrough (6 min)](docs/videos/walkthrough-thumbnail.jpg)](https://youtu.be/DUWLKxACOVs)

| Video | Length |
|---|---|
| [ServiceDesk full walkthrough: structure, endpoints, AI triage, SQL tuning](https://youtu.be/DUWLKxACOVs) | 6 min |
| [n8n lead automation: form to CRM, alerts and daily report](https://youtu.be/XG9QPA3W_bQ) | 3 min |
| [Razorpay payments that can't be faked or counted twice](https://youtu.be/qS0GRJHTNQM) | 3 min |
| [AI lead triage with guardrails and a 20/20 evaluation](https://youtu.be/97fQ33Jr8lo) | 3 min |
| [SQL performance tuning: 70 ms to 14 ms](https://youtu.be/GZ09noZFDWU) | 3 min |

All videos have English captions. Channel: [@narasimha-automation](https://www.youtube.com/@narasimha-automation)

## The problem

Leads arrive from a website form and get copied into a spreadsheet by hand. Replies take hours,
payments are checked manually, and the owner has no daily overview of leads, bookings or revenue.

## The solution, layer by layer

| Layer | Folder | Service it demonstrates | Status |
|---|---|---|---|
| ASP.NET Core Web API + PostgreSQL | [`/api`](api) | .NET development | ✅ Live |
| n8n workflows: intake, CRM sync, alerts, daily report | [`/automations`](automations) | Workflow automation | ✅ Intake, CRM sync, alerts, daily report |
| SQL tuning + Razorpay webhook integration | [`/sql`](sql) | Database & API work | ✅ SQL tuning, Razorpay webhook |
| AI lead triage with guardrails | [`/ai`](ai) | AI integration | ✅ Triage, guardrails, evaluation |

## Architecture

```mermaid
flowchart LR
  Form[Website form] --> N8N[n8n workflows]
  N8N --> API[ServiceDesk API<br/>ASP.NET Core]
  API --> DB[(PostgreSQL)]
  API --> AI[AI lead triage]
  Razorpay[Razorpay webhook] --> API
  N8N --> Sheets[Google Sheets / CRM]
  N8N --> Alert[Telegram alert]
  N8N --> Email[Email to lead & owner]
```

## Tech stack

C# · ASP.NET Core (.NET 10 LTS) · Entity Framework Core · PostgreSQL (Neon) · n8n · Docker (Render) · GitHub Actions ·
Razorpay (test mode) · OpenAI / Gemini via Microsoft.Extensions.AI

## Run locally

Requirements: .NET 10 SDK, Docker Desktop.

1. Copy `.env.example` to `.env` and set a password.
2. Start PostgreSQL: `docker compose up -d`
3. Restore tools: `dotnet tool restore`
4. Set the connection string (same password):
   `dotnet user-secrets set "ConnectionStrings:ServiceDesk" "Host=localhost;Port=5432;Database=servicedesk;Username=servicedesk;Password=<your-password>" --project api/src/ServiceDesk.Api`
5. Run: `dotnet run --project api/src/ServiceDesk.Api --launch-profile https`
6. Open `https://localhost:7086/scalar` — migrations and sample data are applied automatically in Development.
7. Optional, for payments: set Razorpay **test** keys and your webhook secret as user-secrets
   (`Razorpay:KeyId`, `Razorpay:KeySecret`, `Razorpay:WebhookSecret`), for example:

   ```powershell
   dotnet user-secrets set "Razorpay:KeyId" "rzp_test_xxxxxxxx" --project api/src/ServiceDesk.Api
   dotnet user-secrets set "Razorpay:KeySecret" "<test-key-secret>" --project api/src/ServiceDesk.Api
   dotnet user-secrets set "Razorpay:WebhookSecret" "<webhook-secret>" --project api/src/ServiceDesk.Api
   ```

   Then test webhooks locally without a real payment. With the API running, create a payment link
   (`POST /api/bookings/{id}/payment-link`), copy its `plink_...` id, and from the repo root run:

   ```powershell
   # Valid, signed webhook -> 200, booking marked Paid (AmountPaise = amount x 100, e.g. 150000 = Rs 1,500)
   powershell -ExecutionPolicy Bypass -File tools/send-razorpay-test-webhook.ps1 -PaymentLinkId plink_XXXXXXXX -AmountPaise 150000 -Secret "<webhook-secret>" -EventId evt_test_1

   # Same EventId again (a Razorpay retry) -> 200, processed only once
   powershell -ExecutionPolicy Bypass -File tools/send-razorpay-test-webhook.ps1 -PaymentLinkId plink_XXXXXXXX -AmountPaise 150000 -Secret "<webhook-secret>" -EventId evt_test_1

   # Body changed after signing (forged) -> 400, rejected
   powershell -ExecutionPolicy Bypass -File tools/send-razorpay-test-webhook.ps1 -PaymentLinkId plink_XXXXXXXX -AmountPaise 150000 -Secret "<webhook-secret>" -Tamper
   ```

   Add `-Url https://servicedesk-api-tpzr.onrender.com/webhooks/razorpay` to target the live API instead.
8. Optional, for AI triage: set a Gemini API key with `dotnet user-secrets set "Ai:ApiKey" "<key>"`
   (endpoint, model and services are in `appsettings.json`).

## Case studies

- [ServiceDesk API — a documented, tested backend, live with Docker](docs/case-studies/01-servicedesk-api.md)
- [Automated lead handling — from form to CRM, owner alerts and a daily report, with no copy-paste](docs/case-studies/02-lead-automation.md)
- [SQL performance — a dashboard query on 1M bookings: 5× faster, 44× less data read](sql/README.md)
- [Razorpay payments that can't be faked or counted twice](docs/case-studies/03-payment-webhook.md)
- [AI lead triage a small business can trust](docs/case-studies/04-ai-lead-triage.md)

## Status

🚧 Being built in public over 15 days (started November 2026). The API layer is live; n8n lead intake, Google Sheets CRM sync, Telegram alerts, error handling and the 8 AM daily report are done; SQL tuning (covering index, Dapper report, N+1 fix) and Razorpay payments (signed, idempotent webhook) are done; AI lead triage with masking, human-review fallback and a measured evaluation is live ([details](ai/README.md)). Next: the portfolio page and launch.

---

**Narasimha Murthy SN** — AI Generalist & Automation Developer.
I connect your forms, CRM, database and AI so work happens without copy-paste.
