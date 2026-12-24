using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using SalonSaas.Api.Billing;
using SalonSaas.Api.Domain;
using SalonSaas.Api.Features.Admin;
using SalonSaas.Api.Features.Auth;
using SalonSaas.Api.Features.Availability;
using SalonSaas.Api.Features.Bookings;
using SalonSaas.Api.Features.Catalog;
using SalonSaas.Api.Features.Platform;
using static SalonSaas.Tests.Integration.SalonApiFactory;

namespace SalonSaas.Tests.Integration;

public class SignupTests
{
    private static object Signup(string slug = "fern-nails", string email = "ida@fern.example") => new
    {
        businessName = "Fern Nail Studio",
        slug,
        ownerName = "Ida Fern",
        email,
        password = "a-long-password",
        timeZone = "Europe/Istanbul",
        currency = "TRY",
    };

    private static async Task<HttpClient> SignUpAsync(SalonApiFactory app, string slug = "fern-nails")
    {
        var client = app.CreateClient();
        var response = await client.PostAsJsonAsync("/api/signup", Signup(slug), Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>(Json);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        return client;
    }

    [Fact]
    public async Task A_new_business_signs_up_sets_up_and_takes_its_first_booking()
    {
        await using var app = await CreateSeededAsync();
        var owner = await SignUpAsync(app);

        var billing = await owner.GetFromJsonAsync<BillingOverview>("/api/admin/billing", Json);
        Assert.Equal("trialing", billing!.State);
        Assert.Equal(14, billing.DaysLeft);
        Assert.Equal(Plans.TrialPlan, billing.Plan.Code);

        var empty = await owner.GetFromJsonAsync<BusinessDto>("/api/admin/business", Json);
        Assert.False(empty!.Setup.Done);
        Assert.Equal("Europe/Istanbul", empty.TimeZone);

        var service = await (await owner.PostAsJsonAsync("/api/admin/services", new
        {
            name = "Gel manicure", category = "Nails", durationMinutes = 45, bufferMinutes = 10, price = 450,
        }, Json)).Content.ReadFromJsonAsync<AdminServiceDto>(Json);
        var staffResponse = await owner.PostAsJsonAsync("/api/admin/staff", new
        {
            name = "Deniz Ak", title = "Nail artist", color = "#7c3aed", isActive = true, sortOrder = 1,
            serviceIds = new[] { service!.Id },
            workingHours = new[] { new { dayOfWeek = "Wednesday", start = "10:00", end = "18:00" } },
        }, Json);
        Assert.Equal(HttpStatusCode.Created, staffResponse.StatusCode);
        Assert.True((await owner.GetFromJsonAsync<BusinessDto>("/api/admin/business", Json))!.Setup.Done);

        // The public page is live under the chosen address, in the business's own time zone.
        var publicClient = app.CreateClient();
        var info = await publicClient.GetFromJsonAsync<SalonInfo>("/api/t/fern-nails", Json);
        Assert.True(info!.AcceptingBookings);
        var availability = await publicClient.GetFromJsonAsync<AvailabilityResponse>(
            $"/api/t/fern-nails/availability?serviceId={service.Id}&date=2027-03-03", Json);
        Assert.Equal("10:00", availability!.Slots[0].LocalTime);
        Assert.Equal(new DateTime(2027, 3, 3, 7, 0, 0, DateTimeKind.Utc), availability.Slots[0].StartUtc);

        var booking = await publicClient.PostAsJsonAsync("/api/t/fern-nails/bookings", new
        {
            serviceId = service.Id,
            start = availability.Slots[0].StartUtc,
            customer = new { name = "Elif Test", email = "elif@example.com" },
        }, Json);
        Assert.Equal(HttpStatusCode.Created, booking.StatusCode);
        var created = await booking.Content.ReadFromJsonAsync<CreateBookingResponse>(Json);
        Assert.Equal("TRY", created!.Booking.Currency);
    }

    [Fact]
    public async Task A_taken_or_reserved_address_is_refused()
    {
        await using var app = await CreateSeededAsync();
        var client = app.CreateClient();

        var taken = await client.PostAsJsonAsync("/api/signup", Signup("lumen", "new@fern.example"), Json);
        var reserved = await client.PostAsJsonAsync("/api/signup", Signup("admin", "new@fern.example"), Json);
        var check = await client.GetFromJsonAsync<SlugCheck>("/api/signup/slug?slug=lumen", Json);

        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
        Assert.Equal("slug_taken", (await taken.Content.ReadFromJsonAsync<ProblemDetails>(Json))!.Type);
        Assert.Equal(HttpStatusCode.BadRequest, reserved.StatusCode);
        Assert.False(check!.Available);
    }

    [Fact]
    public async Task An_email_can_own_only_one_business()
    {
        await using var app = await CreateSeededAsync();
        var response = await app.CreateClient().PostAsJsonAsync("/api/signup", Signup("another-one", "owner@lumen.example"), Json);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("email_taken", (await response.Content.ReadFromJsonAsync<ProblemDetails>(Json))!.Type);
    }

    [Fact]
    public async Task When_the_trial_ends_the_booking_page_stops_taking_bookings()
    {
        await using var app = await CreateSeededAsync();
        app.UpdateSubscription("northside", s => s.TrialEndsAtUtc = Now.AddMinutes(-1));
        var client = app.CreateClient();
        var service = (await client.GetFromJsonAsync<List<ServiceDto>>("/api/t/northside/services", Json))![0];

        var info = await client.GetFromJsonAsync<SalonInfo>("/api/t/northside", Json);
        var response = await client.PostAsJsonAsync("/api/t/northside/bookings", new
        {
            serviceId = service.Id,
            start = new DateTime(2027, 3, 3, 10, 0, 0, DateTimeKind.Utc),
            customer = new { name = "Late Customer", email = "late@example.com" },
        }, Json);

        Assert.False(info!.AcceptingBookings);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("bookings_paused", (await response.Content.ReadFromJsonAsync<ProblemDetails>(Json))!.Type);
    }
}

public class BillingTests
{
    private const string LumenOwner = "owner@lumen.example";
    private const string NorthsideOwner = "owner@northside.example";

    private static async Task<string> StartCheckoutAsync(HttpClient owner, string plan)
    {
        var response = await owner.PostAsJsonAsync("/api/admin/billing/checkout", new { planCode = plan }, Json);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var started = await response.Content.ReadFromJsonAsync<CheckoutStarted>(Json);
        Assert.StartsWith("http://localhost:3000/billing/demo-checkout/cs_test_demo_", started!.CheckoutUrl);
        return started.CheckoutUrl.Split('/')[^1];
    }

    [Fact]
    public async Task Paying_the_demo_checkout_turns_the_trial_into_a_paid_plan_through_signed_webhooks()
    {
        await using var app = await CreateSeededAsync();
        var owner = await app.SignedInClientAsync(NorthsideOwner);
        var session = await StartCheckoutAsync(owner, Plans.Pro);

        var page = await owner.GetFromJsonAsync<DemoCheckoutInfo>($"/api/admin/billing/demo/checkout/{session}", Json);
        Assert.Equal("Northside Barbers", page!.BusinessName);
        Assert.Equal(79m, page.Plan.MonthlyPrice);

        var paid = await (await owner.PostAsync($"/api/admin/billing/demo/checkout/{session}/pay", null))
            .Content.ReadFromJsonAsync<BillingOverview>(Json);

        Assert.Equal("pro", paid!.Plan.Code);
        Assert.Equal("Active", paid.Status);
        Assert.True(paid.HasPaidSubscription);
        Assert.Null(paid.TrialEndsAtUtc);
        Assert.Equal(Now.AddMonths(1), paid.CurrentPeriodEndUtc);

        var events = app.WithDb(db => db.BillingEvents.OrderBy(e => e.ReceivedAtUtc).Select(e => e.Type).ToList());
        Assert.Equal(["checkout.session.completed", "customer.subscription.created"], events);

        // The same session can't be paid twice.
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PostAsync($"/api/admin/billing/demo/checkout/{session}/pay", null)).StatusCode);
    }

    [Fact]
    public async Task Another_owner_cannot_open_someone_elses_checkout()
    {
        await using var app = await CreateSeededAsync();
        var northside = await app.SignedInClientAsync(NorthsideOwner);
        var lumen = await app.SignedInClientAsync(LumenOwner);
        var session = await StartCheckoutAsync(northside, Plans.Studio);

        Assert.Equal(HttpStatusCode.NotFound, (await lumen.GetAsync($"/api/admin/billing/demo/checkout/{session}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await lumen.PostAsync($"/api/admin/billing/demo/checkout/{session}/pay", null)).StatusCode);
    }

    [Fact]
    public async Task Staff_cannot_see_billing()
    {
        await using var app = await CreateSeededAsync();
        var maya = await app.SignedInClientAsync("maya@lumen.example");
        Assert.Equal(HttpStatusCode.Forbidden, (await maya.GetAsync("/api/admin/billing")).StatusCode);
    }

    [Fact]
    public async Task A_paid_plan_can_be_changed_cancelled_and_resumed()
    {
        await using var app = await CreateSeededAsync();
        var owner = await app.SignedInClientAsync(LumenOwner);

        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync("/api/admin/billing/checkout", new { planCode = "pro" }, Json)).StatusCode);

        var upgraded = await (await owner.PostAsJsonAsync("/api/admin/billing/change-plan", new { planCode = "pro" }, Json))
            .Content.ReadFromJsonAsync<BillingOverview>(Json);
        var cancelled = await (await owner.PostAsync("/api/admin/billing/cancel", null)).Content.ReadFromJsonAsync<BillingOverview>(Json);
        var resumed = await (await owner.PostAsync("/api/admin/billing/resume", null)).Content.ReadFromJsonAsync<BillingOverview>(Json);

        Assert.Equal("pro", upgraded!.Plan.Code);
        Assert.Equal("canceling", cancelled!.State);
        Assert.True(cancelled.CanTakeBookings);
        Assert.Equal("active", resumed!.State);
    }

    [Fact]
    public async Task A_downgrade_that_does_not_fit_the_staff_is_refused()
    {
        await using var app = await CreateSeededAsync();
        var owner = await app.SignedInClientAsync(LumenOwner);

        var overview = await owner.GetFromJsonAsync<BillingOverview>("/api/admin/billing", Json);
        var response = await owner.PostAsJsonAsync("/api/admin/billing/change-plan", new { planCode = "starter" }, Json);

        Assert.Contains("you have 3 active", overview!.Plans.Single(p => p.Plan.Code == "starter").Unavailable);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("plan_too_small", (await response.Content.ReadFromJsonAsync<ProblemDetails>(Json))!.Type);
    }

    [Fact]
    public async Task A_failed_renewal_keeps_booking_open_for_the_grace_period_then_pauses_it()
    {
        await using var app = await CreateSeededAsync();
        var owner = await app.SignedInClientAsync(LumenOwner);

        var failed = await (await owner.PostAsync("/api/admin/billing/demo/renewal-failed", null)).Content.ReadFromJsonAsync<BillingOverview>(Json);
        Assert.Equal("past_due", failed!.State);
        Assert.True(failed.CanTakeBookings);
        Assert.Equal(7, failed.DaysLeft);

        app.Clock.UtcNow = Now.AddDays(8);
        var locked = await owner.GetFromJsonAsync<BillingOverview>("/api/admin/billing", Json);
        Assert.Equal("past_due_locked", locked!.State);
        Assert.False((await app.CreateClient().GetFromJsonAsync<SalonInfo>("/api/t/lumen", Json))!.AcceptingBookings);

        var recovered = await (await owner.PostAsync("/api/admin/billing/demo/renewal-paid", null)).Content.ReadFromJsonAsync<BillingOverview>(Json);
        Assert.Equal("active", recovered!.State);
    }

    [Fact]
    public async Task Starter_limits_staff_reports_and_sms()
    {
        await using var app = await CreateSeededAsync();
        var owner = await app.SignedInClientAsync(NorthsideOwner);

        var addStaff = await owner.PostAsJsonAsync("/api/admin/staff", new
        {
            name = "Second Barber", title = "Barber", color = "#0f766e", isActive = true, sortOrder = 2,
            serviceIds = Array.Empty<Guid>(), workingHours = Array.Empty<object>(),
        }, Json);
        var addInactive = await owner.PostAsJsonAsync("/api/admin/staff", new
        {
            name = "Weekend Barber", title = "Barber", color = "#0f766e", isActive = false, sortOrder = 3,
            serviceIds = Array.Empty<Guid>(), workingHours = Array.Empty<object>(),
        }, Json);
        var report = await owner.GetAsync("/api/admin/reports/no-shows");

        Assert.Equal(HttpStatusCode.PaymentRequired, addStaff.StatusCode);
        Assert.Equal(HttpStatusCode.Created, addInactive.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, report.StatusCode);

        var client = app.CreateClient();
        Assert.False((await client.GetFromJsonAsync<SalonInfo>("/api/t/northside", Json))!.SmsReminders);
        var service = (await client.GetFromJsonAsync<List<ServiceDto>>("/api/t/northside/services", Json))![0];
        var slot = (await client.GetFromJsonAsync<AvailabilityResponse>(
            $"/api/t/northside/availability?serviceId={service.Id}&date=2027-03-03", Json))!.Slots[0];
        var sms = await client.PostAsJsonAsync("/api/t/northside/bookings", new
        {
            serviceId = service.Id,
            start = slot.StartUtc,
            reminderChannel = "Sms",
            customer = new { name = "Text Me", email = "text@example.com", phone = "+44 7700 900777" },
        }, Json);
        Assert.Equal(HttpStatusCode.BadRequest, sms.StatusCode);
        Assert.Equal("sms_not_available", (await sms.Content.ReadFromJsonAsync<ProblemDetails>(Json))!.Type);
    }

    [Fact]
    public async Task Starter_stops_online_booking_at_the_monthly_cap()
    {
        await using var app = await CreateSeededAsync();
        var northsideId = app.WithDb(db => db.Tenants.Single(t => t.Slug == "northside").Id, "northside");
        app.WithDb(db =>
        {
            // 150 bookings made this month, all cancelled so the calendar stays free.
            var service = db.Services.First();
            var staff = db.Staff.First();
            var customer = db.Customers.First();
            for (var i = 0; i < 150; i++)
            {
                db.Bookings.Add(new Booking
                {
                    ServiceId = service.Id, StaffMemberId = staff.Id, CustomerId = customer.Id,
                    StartUtc = Now.AddDays(-1), EndUtc = Now.AddDays(-1).AddMinutes(30), BlockedUntilUtc = Now.AddDays(-1).AddMinutes(30),
                    Status = BookingStatus.Cancelled, ManageToken = Guid.NewGuid().ToString("N"), CreatedAtUtc = Now.AddHours(-1),
                });
            }
            return db.SaveChanges();
        }, "northside");
        Assert.NotEqual(Guid.Empty, northsideId);

        var client = app.CreateClient();
        var service = (await client.GetFromJsonAsync<List<ServiceDto>>("/api/t/northside/services", Json))![0];
        var slot = (await client.GetFromJsonAsync<AvailabilityResponse>(
            $"/api/t/northside/availability?serviceId={service.Id}&date=2027-03-03", Json))!.Slots[0];
        var response = await client.PostAsJsonAsync("/api/t/northside/bookings", new
        {
            serviceId = service.Id,
            start = slot.StartUtc,
            customer = new { name = "One Too Many", email = "late@example.com" },
        }, Json);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("monthly_limit_reached", (await response.Content.ReadFromJsonAsync<ProblemDetails>(Json))!.Type);
    }

    // ── The webhook endpoint itself ───────────────────────────────────────

    private static StringContent Signed(string payload, string secret, DateTime at)
    {
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        content.Headers.Add("Stripe-Signature", StripeWebhookSignature.Sign(payload, secret, new DateTimeOffset(at, TimeSpan.Zero)));
        return content;
    }

    private static string SubscriptionEvent(string id, Guid tenantId, string status, long created) => $$"""
        {"id":"{{id}}","type":"customer.subscription.updated","created":{{created}},
         "data":{"object":{"id":"sub_demo_lumen","customer":"cus_demo_lumen","status":"{{status}}","cancel_at_period_end":false,
                           "metadata":{"tenant_id":"{{tenantId}}","plan_code":"studio"} } } }
        """;

    [Fact]
    public async Task The_webhook_refuses_unsigned_or_wrongly_signed_events()
    {
        await using var app = await CreateSeededAsync();
        var client = app.CreateClient();
        var tenant = app.WithDb(db => db.Tenants.Single(t => t.Slug == "lumen").Id);
        var payload = SubscriptionEvent("evt_forged", tenant, "canceled", new DateTimeOffset(Now).ToUnixTimeSeconds());

        var unsigned = await client.PostAsync("/api/billing/webhook", new StringContent(payload, Encoding.UTF8, "application/json"));
        var forged = await client.PostAsync("/api/billing/webhook", Signed(payload, "whsec_not_the_secret", Now));

        Assert.Equal(HttpStatusCode.BadRequest, unsigned.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);
        Assert.Equal(SubscriptionStatus.Active, app.WithDb(db => db.Subscriptions.Single(s => s.TenantId == tenant).Status));
    }

    [Fact]
    public async Task A_redelivered_event_is_applied_once_and_an_older_one_is_ignored()
    {
        await using var app = await CreateSeededAsync();
        var client = app.CreateClient();
        var tenant = app.WithDb(db => db.Tenants.Single(t => t.Slug == "lumen").Id);
        var now = new DateTimeOffset(Now).ToUnixTimeSeconds();

        var pastDue = SubscriptionEvent("evt_new", tenant, "past_due", now);
        var first = await client.PostAsync("/api/billing/webhook", Signed(pastDue, WebhookSecretValue, Now));
        var again = await client.PostAsync("/api/billing/webhook", Signed(pastDue, WebhookSecretValue, Now));
        // Sent earlier, delivered later: must not undo the newer state.
        var stale = await client.PostAsync("/api/billing/webhook",
            Signed(SubscriptionEvent("evt_old", tenant, "active", now - 3600), WebhookSecretValue, Now));

        Assert.Contains("Applied", await first.Content.ReadAsStringAsync());
        Assert.Contains("Duplicate", await again.Content.ReadAsStringAsync());
        Assert.Contains("Ignored", await stale.Content.ReadAsStringAsync());
        Assert.Equal(SubscriptionStatus.PastDue, app.WithDb(db => db.Subscriptions.Single(s => s.TenantId == tenant).Status));
        Assert.Equal(2, app.WithDb(db => db.BillingEvents.Count()));
    }

    [Fact]
    public async Task Plans_are_public()
    {
        await using var app = await CreateSeededAsync();
        var plans = await app.CreateClient().GetFromJsonAsync<List<PlanDto>>("/api/plans", Json);
        Assert.Equal(["starter", "studio", "pro"], plans!.Select(p => p.Code));
    }
}
