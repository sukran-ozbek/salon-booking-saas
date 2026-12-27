# Salon Booking SaaS · multi-tenant booking with subscription plans

A small SaaS product built on top of my [salon booking app](https://github.com/sukran-ozbek/salon-booking). Any salon, barber or studio can sign up, set its own services, staff and hours, and get its own online booking page. A free trial turns into a monthly plan through a checkout. Plan limits are enforced by the API, and payment events arrive as signed webhooks.

Every business in the demo is fictional. **Payments run only in test mode:** the default "demo" provider moves no money at all, and the optional Stripe provider refuses anything but a Stripe test key.

> **Live demo:** https://lumen-salon-saas.vercel.app · **API docs:** https://lumen-salon-saas.vercel.app/swagger
>
> **Demo logins** (password `demo1234`): `owner@lumen.example` (Studio plan) · `maya@lumen.example` (staff) · `owner@northside.example` (Starter trial)

| Landing page | Plan & billing | Test checkout |
|---|---|---|
| ![Landing page](docs/landing.png) | ![Billing](docs/billing.png) | ![Demo checkout](docs/checkout.png) |

| Booking page | Staff and weekly hours | Owner calendar |
|---|---|---|
| ![Booking](docs/booking.png) | ![Staff](docs/staff.png) | ![Calendar](docs/calendar.png) |

## What it does

**For a business owner**
- Sign up in one form: business name, booking page address (`/s/your-name`), time zone and currency. A 14-day trial starts with no card.
- A setup checklist leads through adding services (duration, clean-up time, price), staff, weekly hours with lunch breaks, and who does which service.
- Booking rules per business: slot step, minimum notice, how far ahead, reminder timing and the free cancellation window.
- Plan & billing page: current plan, trial or renewal date, usage against the plan's limits, subscribe, switch plan, cancel at the end of the period and undo the cancellation.
- Everything from the original app: day calendar per staff member, completed / no-show / cancelled, time off, no-show report, and a log of every message sent.

**For customers**
- Each business has its own booking page with only real free times, in the business's own time zone.
- Confirmation and reminder by email (SMS on the Pro plan), with a link to view or cancel. No account needed.

**Plans**

| | Starter | Studio | Pro |
|---|---|---|---|
| Price (test mode) | £19 / month | £39 / month | £79 / month |
| Staff calendars | 1 | 5 | 15 |
| Bookings a month | 150 | unlimited | unlimited |
| No-show report | | ✓ | ✓ |
| SMS reminders | | | ✓ |

## How it works

### Multi-tenancy: one database, every row tagged

```
 /s/lumen/book ─▶ /api/t/lumen/...  ─┐  slug filter    ┌────────────────────┐
                                     ├─▶ TenantContext ─▶ AppDbContext       │
 /admin (JWT with tenant_id) ────────┘  token middleware│  query filter:     │
                                                        │  TenantId == current│
 Hangfire job (tenantId, bookingId) ─▶ sets the tenant ─▶ save: stamp + guard │
                                                        └────────────────────┘
```

- Every tenant-owned table (services, staff, hours, customers, bookings, users, messages) has a `TenantId`.
- **One place enforces isolation.** `AppDbContext` adds a global query filter to every tenant-owned table, and on save it stamps new rows with the current business and refuses rows that belong to another one. Feature code never writes `Where(x => x.TenantId == ...)`, so it can't forget to.
- **With no business selected, queries return nothing**, so a missing tenant fails closed instead of leaking data.
- The business comes from the URL on public pages (`/api/t/{slug}/...`) and from the `tenant_id` claim in the JWT on admin pages. Background jobs carry the business id and select it before reading anything.
- The same customer email at two businesses is two separate customer records.
- Integration tests run two demo businesses side by side and check that services, bookings, manage links, calendars, messages and edits never cross between them.

### Subscriptions: the provider is the source of truth

```
 Owner ── "Subscribe to Pro" ──▶ API ──▶ provider checkout (Stripe page, or the demo page)
                                              │
 Subscription row ◀── BillingEventProcessor ◀─┴── signed webhook (Stripe format)
        │
        └─▶ SubscriptionPolicy: is online booking open? what does the plan allow?
```

- The API only *asks* the provider for changes (checkout, plan switch, cancel). Its own records change when the provider confirms through a webhook, so the two can't drift apart.
- **Webhook safety:** the Stripe signature (`t=…,v1=HMAC-SHA256`) is checked with a time tolerance against replays; each event id is stored so a redelivery is applied once; an older subscription event that arrives late is ignored so it can't undo a newer state.
- **One code path for both providers.** The demo provider builds the same Stripe-shaped events, signs them with the webhook secret and passes them through the same ingress as a real webhook.
- **Subscription rules are pure functions** (`SubscriptionPolicy`): trial running or ended, active, cancelled but paid until the period ends, payment failed with a 7-day grace period, and the plan limits. Unit tests cover each state.
- Limits are enforced where they matter: adding staff (402 when the plan is full), downgrades that don't fit the active staff, Starter's monthly booking cap, SMS reminders and the no-show report.
- When online booking is paused, the booking page says so and asks customers to phone instead of failing at the last step.

## Tech stack

| Layer | Choice |
|---|---|
| API | ASP.NET Core 10 (minimal APIs), C# |
| Database | PostgreSQL, Entity Framework Core 10 with global query filters and migrations |
| Background jobs | Hangfire (PostgreSQL storage) for confirmations and scheduled reminders |
| Auth | JWT bearer tokens with a tenant claim, role policies (Owner, Staff), hashed passwords |
| Billing | Provider interface: built-in demo provider, or Stripe test mode over its REST API |
| Validation | FluentValidation, errors returned as ProblemDetails |
| Email / SMS | MailKit over SMTP; SMS behind an interface |
| API docs | Swagger / OpenAPI |
| Front end | Next.js 16, React 19, TypeScript, Tailwind CSS 4 |
| Tests | xUnit (unit + `WebApplicationFactory` integration), Vitest + Testing Library |
| CI | GitHub Actions: build, lint and tests for both apps |

```
api/SalonSaas.Api/
  Domain/            entities, Tenant, Subscription
  Data/              DbContext (tenant filter and guard), migrations, demo data for two businesses
  Infrastructure/    TenantContext, tenant from slug / token, errors, validation
  Billing/           plans, SubscriptionPolicy, webhook signature and parser, event processor,
                     demo and Stripe providers, billing endpoints
  Features/
    Platform/        sign-up and booking page address rules
    Admin/           setup (business, services, staff, hours), calendar, time off, messages
    Availability/    slot calculator (pure) and service
    Bookings/        create, view, cancel, with plan checks
    Reports/         no-show report (pure)
    Auth/            login and JWT
  Notifications/, Jobs/
api/SalonSaas.Tests/ unit and integration tests
web/src/app/
  /                  landing page with pricing     /signup        sign-up
  /s/[slug]/...      a business's booking pages    /admin/...     owner and staff panel
  /billing/demo-checkout/[session]                 test-mode checkout page
```

## Run it locally

You need the .NET 10 SDK, Node.js 22 and PostgreSQL 16 (or Docker).

**1. Database**

```bash
docker compose up -d db
```

Or use your own PostgreSQL with a `salon` user (password `salon`) and a `salon_saas` database, which is what `appsettings.Development.json` expects.

**2. API** (applies migrations and creates the two demo businesses on first start)

```bash
cd api/SalonSaas.Api
dotnet run
```

Swagger: http://localhost:5080/swagger · Hangfire dashboard (local only): http://localhost:5080/hangfire

**3. Web**

```bash
cd web
cp .env.example .env.local
npm install
npm run dev
```

Open http://localhost:3000. Try `/s/lumen` as a customer, sign in as an owner, or sign up a new business. On the billing page, "Subscribe" opens the test checkout; "Pay with test card" activates the plan through signed webhook events. A paid demo plan also has buttons to simulate a failed and a recovered renewal.

`docker compose up --build` runs PostgreSQL and the API together; then start the web app as in step 3.

## Connect Stripe in test mode (optional)

The Stripe provider is written against Stripe's REST API and unit tested with a fake HTTP handler, but it has **not been run against a Stripe account from this repository**. These steps connect your own test account:

1. Create a Stripe account and stay in **test mode**.
2. In Product catalog, create three monthly recurring prices (Starter, Studio, Pro) and copy their `price_…` ids.
3. Install the [Stripe CLI](https://docs.stripe.com/stripe-cli) and forward events to the API:
   ```bash
   stripe listen --forward-to localhost:5080/api/billing/webhook
   ```
   Copy the `whsec_…` secret it prints.
4. Set the API's settings (environment variables shown):

   | Variable | Value |
   |---|---|
   | `Billing__Provider` | `Stripe` |
   | `Billing__Stripe__SecretKey` | your `sk_test_…` key (a live key is refused at startup) |
   | `Billing__Stripe__Prices__starter` / `__studio` / `__pro` | the three `price_…` ids |
   | `Billing__WebhookSecret` | the `whsec_…` value from step 3 |

5. Restart the API, subscribe from the billing page and pay with Stripe's test card `4242 4242 4242 4242`, any future date and any CVC.

Events used: `checkout.session.completed`, `customer.subscription.created/updated/deleted`, `invoice.payment_failed`, `invoice.paid`. In production, register the webhook endpoint in the Stripe dashboard instead of using `stripe listen`.

Taking real payments would mean deliberately removing the test-key check, adding a customer billing portal (card updates, invoices), and sorting out tax and terms. None of that is part of this demo.

## Tests

```bash
cd api && dotnet test SalonSaas.slnx   # 128 tests
cd web && npm test                     # 53 tests
cd web && npm run lint && npm run typecheck
```

- **Unit:** slot calculation and time zones, reminder timing, no-show report, subscription states and plan limits, webhook signatures, Stripe event parsing (old and new API shapes), Stripe request shapes against a fake HTTP handler, sign-up and working-hours validation.
- **Integration** (the real API in memory with a frozen clock, an in-memory database and fake jobs): tenant isolation between two businesses, sign-up to first booking, demo checkout through signed webhooks, plan change and cancellation, grace period, plan limits, duplicate and out-of-order webhooks, forged signatures.
- **Web:** booking wizard (including plan-dependent SMS and paused booking), sign-up form, billing page, manage page and helpers.

The double-booking constraint needs PostgreSQL, so it was checked against a real database: six simultaneous requests for one slot gave one 201 and five 409s.

## Deploy

**API and database** (for example Render, Railway or Fly.io, with PostgreSQL from the same host or Neon):

1. Create a PostgreSQL database and copy its connection string.
2. Create a web service from this repo using `api/Dockerfile` (root directory `api`).
3. Set these environment variables:

| Variable | Example |
|---|---|
| `ConnectionStrings__Default` | `Host=…;Database=…;Username=…;Password=…;SSL Mode=Require` |
| `Jwt__SigningKey` | a random string of 32+ characters |
| `Platform__PublicSiteUrl` | `https://your-site.vercel.app` (email links and checkout return pages) |
| `Cors__AllowedOrigins__0` | `https://your-site.vercel.app` |
| `Billing__Provider` | `Demo` (default) or `Stripe` with the settings above |
| `Smtp__Host`, `Smtp__User`, `Smtp__Password`, `Smtp__FromAddress` | optional; leave empty to keep demo mode |

Free tiers often sleep: the first request after a while can take 30 seconds or more.

**Web** (Vercel): import the repo, set the root directory to `web`, add `NEXT_PUBLIC_API_URL` with the API's address, and deploy.

Making the repository public, creating hosting or Stripe accounts and connecting a real email or SMS provider are steps for the repository owner.

## Known limits and next steps

- Booking pages live under a path (`/s/lumen`). Custom domains or subdomains per business would be the next step.
- A business has one owner login; inviting staff logins from the panel isn't built yet (the demo has a seeded staff account).
- No customer billing portal or invoices page; with Stripe, the hosted Customer Portal is the natural fit.
- The admin token is kept in `sessionStorage` for simplicity. A production version should use an httpOnly cookie.
- Anyone can sign in to the public demo and change demo data; reseed by emptying the database.

## License

MIT
