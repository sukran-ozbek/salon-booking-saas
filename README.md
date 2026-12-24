# Salon Booking · online booking, staff calendars and no-show report

A full stack booking system for hair and beauty salons. Customers book online in a few taps; staff see their day as a calendar; the owner sees who doesn't turn up and what it costs. The booking core (services, staff hours, slots, reminders) fits any appointment business: clinics, studios, consultants.

The demo salon, **Lumen Hair & Beauty**, and every name in it are fictional.

> **Live demo:** _add your Vercel link here_ · **API docs:** _add your API link here_/swagger
>
> **Demo logins** (password `demo1234`): owner `owner@lumen.example` · stylist `maya@lumen.example`
>
> ![Booking screen](docs/booking.png) ![Admin calendar](docs/calendar.png)
> _Add screenshots to `docs/` after the first run._

## What it does

**For customers**
- Pick a service, a stylist or "anyone available", a day and a free time. Only real free times are offered.
- Get a confirmation and a reminder by email, SMS or both, with a link to view or cancel the booking. No account needed.
- Free online cancellation until 2 hours before; after that the page asks them to call.
- "Add to calendar" downloads an `.ics` file.

**For staff and the owner**
- Day calendar with one column per stylist, working hours, lunch breaks and time off.
- Mark appointments as completed, no-show or cancelled.
- Roles: the owner sees everything; a stylist sees only their own column and bookings.
- No-show report: rate and lost revenue by stylist, service and weekday, plus late cancellations.
- Messages page: every confirmation, reminder and cancellation the system sent.
- Time off that refuses to cover existing bookings.

## Tech stack

| Layer | Choice |
|---|---|
| API | ASP.NET Core 10 (minimal APIs), C# |
| Database | PostgreSQL with Entity Framework Core 10 and migrations |
| Background jobs | Hangfire (PostgreSQL storage) for confirmations and scheduled reminders |
| Auth | JWT bearer tokens, role-based policies (Owner, Staff), hashed passwords |
| Validation | FluentValidation, errors returned as ProblemDetails |
| Email | MailKit over any SMTP provider; SMS behind an interface |
| API docs | Swagger / OpenAPI |
| Front end | Next.js 16, React 19, TypeScript, Tailwind CSS 4 |
| Tests | xUnit (unit + integration with `WebApplicationFactory`), Vitest + Testing Library |
| CI | GitHub Actions: build, lint and tests for both apps |

## Architecture

```
 Next.js (Vercel)                       ASP.NET Core API (Render / Railway)
 ┌──────────────────────┐   HTTPS/JSON  ┌────────────────────────────────────┐
 │ /          salon page│──────────────▶│ /api/services, /api/staff          │
 │ /book      wizard    │               │ /api/availability ─▶ Availability  │
 │ /manage/…  cancel    │               │                     Calculator     │
 │ /admin     calendar  │  JWT bearer   │ /api/bookings ─────▶ BookingService│
 │ /admin/reports       │──────────────▶│ /api/admin/*  (Owner / Staff)      │
 └──────────────────────┘               │        │                           │
                                        │        ▼ enqueue / schedule        │
                                        │ Hangfire ─▶ BookingNotifier ─▶ SMTP│
                                        └────────┬───────────────────────────┘
                                                 ▼
                                            PostgreSQL
```

```
api/
  SalonBooking.Api/
    Domain/            entities and salon settings
    Data/              DbContext, migrations, demo data
    Features/          one folder per feature: endpoints + logic
      Availability/    AvailabilityCalculator (pure) + AvailabilityService (database)
      Bookings/        create, view, cancel
      Admin/           calendar, status changes, time off, messages
      Reports/         no-show report (pure)
      Auth/            login, JWT, roles
    Notifications/     templates, reminder timing, email/SMS senders
    Jobs/              Hangfire job and the scheduler interface
  SalonBooking.Tests/  unit and integration tests
web/
  src/app/             pages (public site, booking, manage, admin)
  src/components/      booking wizard, calendar, report
  src/lib/             API client, date and calendar helpers (unit tested)
```

## Decisions worth explaining

- **No double bookings, even under load.** The API only accepts a start time it would offer right now, and PostgreSQL has an exclusion constraint (`btree_gist`, `tstzrange && ...`) so two overlapping active bookings for the same stylist can't both be saved. When six requests for the same slot arrive at once, one succeeds and five get a clear "someone just booked that time" message.
- **Time zones done properly.** Opening hours are stored in salon local time; bookings in UTC. The availability calculator converts with the salon's time zone, so the hour that disappears when clocks go forward is never offered and July's 09:00 is 08:00 UTC. Tests cover both.
- **Clean-up time is part of the booking.** Each service has a buffer that blocks the chair after the customer leaves but is never shown to them.
- **The tricky logic is pure.** Slot calculation, reminder timing and the no-show report don't touch the database, so they are covered by fast unit tests.
- **Reminders are idempotent.** A reminder job checks that the booking is still confirmed, not already reminded and not started, so a retry or a late job can't send twice. Cancelling removes the scheduled job.
- **Fair no-show rate.** No-shows ÷ (completed + no-shows). Cancellations are counted separately, and past bookings still marked "confirmed" are shown as open instead of silently counted.
- **Customers don't need accounts.** Each booking gets a random 256-bit token for its manage link.
- **Demo mode is safe.** Without SMTP settings, messages are only logged and shown on the Messages page, so a public demo never emails strangers.
- **Public endpoints are rate limited** (bookings per hour and logins per minute per IP).

## Run it locally

You need the .NET 10 SDK, Node.js 22 and PostgreSQL 16 (or Docker).

**1. Database**

```bash
docker compose up -d db
```

Or use your own PostgreSQL with a `salon` user (password `salon`) and a `salon_booking` database, which is what `appsettings.Development.json` expects.

**2. API** (applies migrations and creates the demo salon on first start)

```bash
cd api/SalonBooking.Api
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

Open http://localhost:3000.

Prefer one command? `docker compose up --build` runs PostgreSQL and the API together; then start the web app as in step 3.

## Tests

```bash
cd api && dotnet test SalonBooking.slnx   # 49 tests: availability, time zones, reminders, report, API flows, roles
cd web && npm test                         # 31 tests: helpers and the booking and manage screens
cd web && npm run lint && npm run typecheck
```

The API integration tests run the real app in memory with a frozen clock, an in-memory database and fake background jobs. The double-booking constraint itself needs PostgreSQL, so it is checked against a real database rather than in the in-memory tests.

## Deploy

**API and database** (for example Render, Railway or Fly.io, with a PostgreSQL database from the same host or Neon):

1. Create a PostgreSQL database and copy its connection string.
2. Create a web service from this repo using `api/Dockerfile` (root directory `api`).
3. Set these environment variables:

| Variable | Example |
|---|---|
| `ConnectionStrings__Default` | `Host=…;Database=…;Username=…;Password=…;SSL Mode=Require` |
| `Jwt__SigningKey` | a random string of 32+ characters |
| `Salon__PublicSiteUrl` | `https://your-site.vercel.app` (used in email links) |
| `Cors__AllowedOrigins__0` | `https://your-site.vercel.app` |
| `Smtp__Host`, `Smtp__User`, `Smtp__Password`, `Smtp__FromAddress` | optional; leave empty to keep demo mode |

Free tiers often sleep: the first request after a while can take 30 seconds or more.

**Web** (Vercel): import the repo, set the root directory to `web`, add `NEXT_PUBLIC_API_URL` with the API's address, and deploy.

Making the GitHub repository public, creating hosting accounts and connecting a real email or SMS provider are steps for the repository owner.

## Known limits and next steps

- One salon per installation. The next step is a multi-tenant version: salons sign up, set their own services and hours, and pay a subscription.
- The admin token is kept in `sessionStorage` for simplicity. A production version should use an httpOnly cookie.
- Anyone can log in to the public demo and change demo bookings; reseed by emptying the database.
- SMS sending is an interface with a logging implementation; plug in a provider such as Twilio with one class.
- Rescheduling is done by cancelling and booking again.

## License

MIT
