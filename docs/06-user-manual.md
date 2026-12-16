# ServiceDesk — User Manual

| Item | Value |
|---|---|
| Version | 1.1 — 15 December 2026 |
| For | **Part A** — the business owner and staff (daily use). **Part B** — the administrator / developer (set-up and operations) |
| System | ServiceDesk for Bright Path Coaching (demo) |

ServiceDesk has no separate app to log into. You use it through tools you already have: a **web form** your
visitors fill in, **Telegram** alerts, a **Google Sheet**, a **daily email**, and an **API documentation page**
(Scalar) for the few things you do yourself, such as creating a booking and its payment link.

---

# Part A — Owner and staff guide

## A1. Your day at a glance

| When | What happens | Where you see it |
|---|---|---|
| Any time a visitor submits the form | Lead saved, visitor gets a welcome email, AI reads the enquiry | Telegram alert within seconds |
| Every 15 minutes | New leads appear in your sheet; statuses you set go back to the system | Google Sheet, `Leads` tab |
| Every day 08:00 (India time) | Yesterday's numbers | Email + `Reports` tab + Telegram |
| When a customer pays | Booking marked Paid automatically | API (`GET /api/bookings/{id}`), next daily report |
| If something breaks | Failure alert with a link | Telegram |

## A2. What your visitors see — the enquiry form

1. The visitor opens **"Book a free discovery call"**.
2. They enter **Name** and **Email** (required), **Phone** (optional), choose a **Service** (Career coaching,
   Relationship coaching, Work-life balance, Group workshop) and write a **Message**.
3. After **Submit** they see: *"Thanks! Check your inbox — we've sent you a confirmation"*, and they receive a
   welcome email.

Submissions with a message shorter than 10 characters or a name shorter than 2 characters are **not saved**; you
get a "Rejected form submission (not saved)" alert instead, so you know someone tried.

## A3. Reading lead alerts in Telegram

![Hot-lead alert](case-studies/04-hot-lead-alert.png)

| Alert | Meaning | What to do |
|---|---|---|
| **🔥 HOT lead #12** | The enquiry asks to book, pay or start, or names a time | Reply first — today |
| **New lead #13** | Interested (warm) or vague (cold) | Reply in normal order |
| `AI: hot · Career coaching` + one line | The AI's suggested priority, service and summary | Use as a hint; you decide |
| "new customer" / "returning customer" | First enquiry from this email, or a repeat | Check their history for returning customers |
| "AI: needs your review" | The AI could not give a trustworthy answer | Read the message yourself; nothing is lost |
| "AI: not available" | The AI step could not be reached | Same as above |
| "Rejected form submission (not saved)" | Message or name too short | Nothing to do |
| "Workflow failed: …" | An automation failed | Tell your administrator (see A9) |

> The AI only **suggests**. It never sends anything to a customer. Its draft reply is stored with the lead for you
> to edit and send yourself.

## A4. Working your leads in the Google Sheet

![Google Sheet CRM](../automations/crm-sheet.png)

The `Leads` tab fills itself every 15 minutes with every **open** (New) lead:
Lead ID · Created (India time) · Name · Email · Phone · Service · Message · Source · **Status** · Synced At.

**To update a lead:** choose a value in the **Status** column:

| Status | Use it when |
|---|---|
| *(blank)* | Still new — nobody has replied yet |
| **Contacted** | You have replied or called |
| **Qualified** | They are a good fit and likely to book |
| **Lost** | Not interested, unreachable or spam |

Within 15 minutes your choice is saved in the system. Rules to remember:

- The **Status column is yours**: the automation never overwrites it.
- Do not edit the **Lead ID** column — it links the row to the system.
- Re-runs never duplicate rows; only *Synced At* changes.
- If you delete a row whose lead is no longer *New*, it is not added back.

## A5. Reading the daily report

![Report email](../automations/report-email.png)

Every morning at 08:00 you get an email with yesterday's numbers, and the same numbers are saved as one row per
day in the `Reports` tab.

| Line | Meaning |
|---|---|
| New leads / Leads by source | Enquiries received yesterday (India time), by channel: website-form, instagram, referral, google… |
| New customers | People who enquired for the first time |
| New bookings / Paid | Bookings created yesterday, and how many of them are paid |
| Revenue | Total of yesterday's bookings that are Paid |
| Pending | Total of yesterday's bookings still unpaid |
| Open leads | All leads still waiting for a first reply (status New), from any day |

Amounts use Indian grouping (₹1,25,000). A day with no activity still sends a report showing zeros.

## A6. Using the API documentation page (Scalar)

For tasks the automations don't do for you (bookings, payment links, looking things up), use the interactive page:

1. Open **https://servicedesk.narasimhasn.com/scalar** (the first load after a quiet period can take up to a minute).
2. Pick an endpoint on the left, e.g. *Bookings → POST /api/bookings*.
3. Click **Test Request**. Under *Headers* add `X-Api-Key` with the key your administrator gave you.
4. Fill in the body or parameters and press **Send**. The response appears on the right.

| Response code | Meaning |
|---|---|
| 200 / 201 / 204 | Done |
| 400 | Something you typed is invalid — the response lists each field and the problem |
| 401 | Missing or wrong API key |
| 404 | That id does not exist |
| 409 | Not allowed in the current state (duplicate email, already paid, customer has records, booking can't be marked Paid by hand…) — the response says why |
| 502 | The payment provider did not answer — try again shortly |
| 503 | Payments are not set up on the server — tell your administrator |
| 500 | Unexpected error — send the `traceId` from the response to your administrator |

Prefer Postman? Import `https://servicedesk.narasimhasn.com/openapi/v1.json` and add the `X-Api-Key` header.

## A7. Common tasks

### Find a customer or lead
- All customers (A–Z, 20 per page): `GET /api/customers?page=1&pageSize=20`
- One customer: `GET /api/customers/{id}`
- Open leads with contact details: `GET /api/leads/with-customer?status=New`
- One lead with the AI's suggestion and draft reply: `GET /api/leads/{id}` → `aiPriority`, `aiService`, `aiSummary`, `aiDraftReply`

### Add a customer by hand
`POST /api/customers`
```json
{ "name": "Priya Sharma", "email": "priya.sharma@example.com", "phone": "+91 90000 10001" }
```
Email must be unique, ignoring capital letters (`Priya@Example.com` and `priya@example.com` are the same person — 409 if it already exists). Emails are saved in lower case, up to 300 characters. Phone may contain digits, spaces, `-` and a leading `+`.

### Record a lead that came by phone or WhatsApp
Easiest: `POST /api/leads/intake` — it finds the customer by email or creates them:
```json
{ "name": "Arjun Mehta", "email": "arjun.mehta@example.com", "phone": "+91 90000 10002",
  "message": "Called to ask about group workshops for his team.", "source": "phone" }
```
The message must be at least 10 characters.

### Ask the AI to read a lead again
`POST /api/leads/{id}/triage` → returns priority, service, summary and draft reply (and saves them on the lead).

### Create a booking
`POST /api/bookings`
```json
{ "customerId": 3, "startsAt": "2026-12-20T10:00:00+05:30", "amount": 2500 }
```
The start time must be in the future; the amount must be between ₹1 and ₹10,00,000. New bookings are *Pending*.

### Get paid — create and share a payment link
1. `POST /api/bookings/{id}/payment-link` → copy `paymentLinkUrl` (`https://rzp.io/…`).
2. Send that link to the customer yourself (WhatsApp, email). Razorpay does **not** send it for you.
3. When the customer pays, the booking becomes **Paid** automatically within seconds. Check with
   `GET /api/bookings/{id}` → `paymentStatus: "Paid"`, `paidAt`.

![Razorpay payment page](case-studies/03-payment-page.png)

Calling it twice returns the same link. A Paid booking cannot get a new link (409).

### Change or cancel a booking
- Change time/amount: `PUT /api/bookings/{id}` with `startsAt`, `amount`, `paymentStatus`. A paid booking can be rescheduled, but its amount can't change.
- Cancel: `DELETE /api/bookings/{id}`.
- You can't set *Paid* with `PUT` (409). A booking becomes Paid when Razorpay confirms the payment, or when you record cash (below). To refund, set a Paid booking to *Refunded* (refund the money in Razorpay itself).

### Record a cash payment
When a customer pays in cash or by a transfer at the desk:
`POST /api/bookings/{id}/cash-payment`
```json
{ "amount": 2500, "recordedBy": "Owner", "note": "Paid in cash at the session", "receivedAt": "2026-12-16T11:00:00+05:30" }
```
- The amount must equal the booking amount exactly (409 "Amount mismatch" otherwise). `receivedAt` is optional (default: now).
- Who recorded it and why are saved with the booking (`paymentMethod: "Cash"`) and the payment counts in the daily report.
- If you had already sent a Razorpay link, cancel it in Razorpay. If the customer pays it anyway, the booking stays as cash and the payment needs a refund in Razorpay.

### See your best customers
`GET /api/reports/top-customers?days=30&limit=10` — paid revenue per customer over the last 30 full days.

### Re-check any day's numbers
`GET /api/reports/daily?date=2026-12-14` (no date = yesterday). Future dates are refused.

### Delete records
Delete leads and bookings first; a customer who still has any cannot be deleted (409).

## A8. Frequently asked questions

**A lead didn't appear in the sheet.** Wait up to 15 minutes. Only *New* leads are added; if you already set a status
and deleted the row, it won't return. The sync handles 100 new leads per run.

**The alert says "needs your review".** The AI didn't answer in time or gave an unusable answer twice. Read the
message yourself — the lead is saved normally.

**A customer paid but the booking still shows Pending.** Check the amount paid equals the booking amount exactly
(a different amount is logged but not applied) and that the link belongs to that booking. Ask your administrator to
check the webhook log.

**Why is "yesterday" different from my calendar?** It isn't — all days are India time. The database stores UTC
internally.

**Is my customers' data sent to the AI?** Only the enquiry text, with email addresses and phone numbers replaced by
`[email]` and `[phone]`. Names, email and phone fields are never sent.

## A9. When something goes wrong

1. Look at the Telegram failure alert: it names the workflow, the step and the error, with a link.
2. Check **https://servicedesk.narasimhasn.com/health** — it should say `Healthy`.
3. Forward the alert (and any `traceId`) to your administrator. Leads are never silently lost: either they were saved,
   or you received a failure or rejection alert.

---

# Part B — Administrator guide

## B1. Components you operate

| Component | Where | Notes |
|---|---|---|
| ServiceDesk API | Render (Docker) at `servicedesk.narasimhasn.com`; locally `https://localhost:7086` | Sleeps after 15 idle minutes on the free plan |
| Database | Neon PostgreSQL; locally Docker `servicedesk-db` | Migrations are a manual step in production |
| n8n | Docker `servicedesk-n8n` at `http://localhost:5678` | Schedules run only while it is running |
| Google Sheet | Tabs `Leads`, `Reports` | Shared with the service account as Editor |
| Telegram bot, SMTP, Razorpay, Gemini | External accounts | Credentials never stored in Git |

## B2. Run locally

Requirements: .NET 10 SDK, Docker Desktop, PowerShell.

```powershell
copy .env.example .env                 # set POSTGRES_PASSWORD and N8N_ENCRYPTION_KEY
docker compose up -d                   # Postgres 17 on 127.0.0.1:5432, n8n on 127.0.0.1:5678
dotnet tool restore                    # dotnet-ef
dotnet user-secrets set "ConnectionStrings:ServiceDesk" "Host=localhost;Port=5432;Database=servicedesk;Username=servicedesk;Password=<pw>" --project api/src/ServiceDesk.Api
dotnet user-secrets set "ApiKey" "<choose-a-long-key>" --project api/src/ServiceDesk.Api
dotnet run --project api/src/ServiceDesk.Api --launch-profile https
```
Open `https://localhost:7086/scalar`. In Development, migrations and sample data (20 customers, 20 leads,
10 bookings) are applied automatically.

## B3. Configuration and secrets

| Setting | Local (user-secrets) | Render (environment variable) |
|---|---|---|
| Database | `ConnectionStrings:ServiceDesk` | `ConnectionStrings__ServiceDesk` |
| API key | `ApiKey` | `ApiKey` |
| Razorpay | `Razorpay:KeyId`, `Razorpay:KeySecret`, `Razorpay:WebhookSecret` | `Razorpay__KeyId`, `Razorpay__KeySecret`, `Razorpay__WebhookSecret` |
| AI | `Ai:ApiKey` | `Ai__ApiKey` |
| Demo seeding | — | `SeedDemoData=true` (optional) |

Non-secret AI settings (endpoint, model `gemini-3.1-flash-lite`, the four services, 15 s timeout) are in
`appsettings.json`. Switching AI provider = change `Ai:Endpoint`, `Ai:Model`, `Ai:ApiKey`.

**Rotate the API key:** change `ApiKey` on Render, then update the *Header Auth* credential in n8n and tell staff.

## B4. Set up the automations

1. In n8n: **Workflows → Import from file** → `automations/lead-intake.json`, `crm-sync.json`, `daily-report.json`, `error-handler.json`.
2. Create credentials: **Header Auth** (`X-Api-Key` = API key), **SMTP**, **Telegram API** (bot token),
   **Google Service Account** (Sheets + Drive APIs enabled; share the sheet with its email).
3. Replace `YOUR_CHAT_ID` in every Telegram node and `YOUR_SHEET_ID` in the three Google Sheets nodes; set *Email owner → To*
   and the welcome email's *From*.
4. Create the sheet: tab `Leads` with header `Lead ID | Created | Name | Email | Phone | Service | Message | Source | Status | Synced At`
   and a dropdown (Contacted, Qualified, Lost) on Status; tab `Reports` with
   `Date | New Leads | Leads by Source | New Customers | New Bookings | Paid Bookings | Revenue (INR) | Pending (INR) | Open Leads | Sent At`.
5. If the API runs locally, change the Render URLs in the HTTP nodes.
6. **Publish Error Handler first**, set it as *Error workflow* in the other three (**⋯ → Settings**), then publish them.
7. Share the form's **Production URL** (not the test URL).

## B5. Set up payments (Razorpay test mode)

1. In Razorpay (Test Mode) create API keys and set them as secrets.
2. Add a webhook to `https://servicedesk.narasimhasn.com/webhooks/razorpay`, event **payment_link.paid**, with a secret;
   set the same secret as `Razorpay:WebhookSecret`.
3. Test without paying:
   ```powershell
   powershell -ExecutionPolicy Bypass -File tools/send-razorpay-test-webhook.ps1 -PaymentLinkId plink_XXXX -AmountPaise 150000 -Secret "<secret>" -EventId evt_test_1
   ```
   Same `-EventId` again → processed once; `-Tamper` → 400. Add `-Url https://servicedesk.narasimhasn.com/webhooks/razorpay` for the live API.

## B6. AI operations

| Task | How |
|---|---|
| Triage several existing leads | `$env:SERVICEDESK_API_KEY="<key>"; tools/triage-leads.ps1 -LeadIds 1,2,3` |
| Measure accuracy after a prompt or model change | `tools/run-ai-eval.ps1 -BaseUrl <api>` (uses `ai/eval/eval-set.json`, saves nothing); bump `LeadTriagePrompt.Version` when the prompt changes |
| Watch cost and speed | `GET /api/ai/usage?days=7` — calls by outcome, tokens, average and p95 duration |
| Data rules | [`ai/DATA-ACCESS-SPEC.md`](../ai/DATA-ACCESS-SPEC.md). Free tier: fictional data only |

## B7. Deploy and database changes

- Push to `main` → GitHub Actions builds and tests; Render rebuilds the Docker image (`api/Dockerfile`) and deploys.
- Schema change: add a migration locally (`dotnet ef migrations add <Name> --project api/src/ServiceDesk.Api`), then apply it
  to Neon as a separate, deliberate step (take a Neon backup branch first).
- **Pending migrations (Dec 2026): `20261215063000_NormalizeCustomerEmails` and `20261216080000_AddCashPayments`.** Apply them to Neon with
  `dotnet ef database update --project api/src/ServiceDesk.Api --connection "<Neon connection string>"`. It lower-cases stored
  emails and adds a case-insensitive unique index; the second adds the cash-payment columns. **Apply them before (or right after) deploying the cash-payment code**: the cash version of the API needs the new columns. The email change works before and after. If it stops with a unique-index error,
  two customers differ only by the case of their email: merge them (move their leads and bookings to one, delete the other), then run it again.
- Tests: `dotnet test api/ServiceDesk.slnx` needs Docker Desktop running (25 tests start a temporary PostgreSQL).
- Reset demo data: run `sql/demo/reset-demo-data.sql` in the Neon SQL editor (deletes all customers, leads and bookings).
- Performance scripts in `sql/performance/` are for a **local** database only.

## B8. Monitoring and troubleshooting

| Symptom | Check | Fix |
|---|---|---|
| Every call returns 401 | `X-Api-Key` header value | Use the current key; update n8n credential after rotation |
| 500 "API key is not configured on the server." | `ApiKey` setting on Render | Set it and redeploy |
| `/health` Unhealthy | Database connection string, Neon status | Fix the connection string / wake Neon |
| First call takes ~1 minute | Free plan cold start | Expected; automations wait and retry |
| Triage always NeedsHumanReview | `Ai:ApiKey`, provider quota, `GET /api/ai/usage` outcomes | Fix key/quota; consider a longer timeout |
| Payment link 502 | Razorpay keys, Razorpay status | Fix keys; retry |
| Payment link 503 "Payments not configured" | `Razorpay:KeyId` / `Razorpay:KeySecret` on Render | Set them and redeploy |
| Webhook 400 Invalid signature | Webhook secret in Razorpay vs `Razorpay:WebhookSecret` | Make them identical |
| Webhook 500 "Webhook not configured" | `Razorpay:WebhookSecret` | Set it |
| Daily report didn't arrive | n8n running at 08:00? Executions list | Start n8n; run Daily Report manually |
| No failure alerts | Error Handler published and selected in each workflow's settings? | Publish and select it |

Logs: Render dashboard (console), or `logs/servicedesk-YYYYMMDD.log` locally (kept 7 days). Each error response
carries a `traceId` to search for.
