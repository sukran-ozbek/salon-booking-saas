using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SalonSaas.Api.Data;
using SalonSaas.Api.Domain;
using SalonSaas.Api.Features.Availability;
using SalonSaas.Api.Infrastructure;

namespace SalonSaas.Api.Billing;

public sealed record PlanDto(
    string Code, string Name, decimal MonthlyPrice, string Currency, int MaxStaff, int? MaxBookingsPerMonth,
    bool SmsReminders, bool NoShowReport, IReadOnlyList<string> Highlights);

public sealed record PlanOption(PlanDto Plan, bool IsCurrent, string? Unavailable);

public sealed record UsageDto(int ActiveStaff, int MaxStaff, int BookingsThisMonth, int? MaxBookingsPerMonth);

public sealed record BillingOverview(
    string Mode,
    PlanDto Plan,
    string Status,
    string State,
    string Message,
    bool CanTakeBookings,
    int? DaysLeft,
    DateTime? TrialEndsAtUtc,
    DateTime? CurrentPeriodEndUtc,
    bool CancelAtPeriodEnd,
    bool HasPaidSubscription,
    UsageDto Usage,
    IReadOnlyList<PlanOption> Plans);

public sealed record PlanChoice(string PlanCode);

public sealed record CheckoutStarted(string CheckoutUrl);

public sealed record DemoCheckoutInfo(string SessionId, string BusinessName, PlanDto Plan, string OwnerEmail);

public sealed class PlanChoiceValidator : AbstractValidator<PlanChoice>
{
    public PlanChoiceValidator()
    {
        RuleFor(x => x.PlanCode).Must(code => Plans.Find(code) is not null).WithMessage("Choose one of the listed plans.");
    }
}

/// <summary>The owner's billing actions. Every change is asked of the provider; records change when its webhook arrives.</summary>
public sealed class BillingService(
    AppDbContext db,
    ITenantContext tenants,
    IBillingProvider provider,
    IOptions<BillingOptions> options,
    IOptions<PlatformOptions> platform,
    IClock clock)
{
    public static PlanDto ToDto(Plan p) =>
        new(p.Code, p.Name, p.MonthlyPrice, p.Currency, p.MaxStaff, p.MaxBookingsPerMonth, p.SmsReminders, p.NoShowReport, p.Highlights);

    public async Task<BillingOverview> GetOverviewAsync(CancellationToken ct)
    {
        var subscription = await CurrentAsync(ct);
        var plan = Plans.Get(subscription.PlanCode);
        var access = SubscriptionPolicy.Evaluate(subscription, clock.UtcNow, options.Value.PastDueGraceDays);
        var activeStaff = await db.Staff.CountAsync(s => s.IsActive, ct);
        var bookings = await CountBookingsThisMonthAsync(db, tenants.Current, clock.UtcNow, ct);

        var choices = Plans.All
            .Select(p => new PlanOption(ToDto(p), p.Code == plan.Code, p.Code == plan.Code ? null : SubscriptionPolicy.WhyNotSwitchTo(p, activeStaff)))
            .ToList();

        return new BillingOverview(
            provider.Mode,
            ToDto(plan),
            subscription.Status.ToString(),
            access.State,
            access.Message,
            access.CanTakeBookings,
            access.DaysLeft,
            subscription.TrialEndsAtUtc,
            subscription.CurrentPeriodEndUtc,
            subscription.CancelAtPeriodEnd,
            HasPaidSubscription(subscription),
            new UsageDto(activeStaff, plan.MaxStaff, bookings, plan.MaxBookingsPerMonth),
            choices);
    }

    /// <summary>First payment: send the owner to the provider's checkout. Existing subscribers change plan instead.</summary>
    public async Task<CheckoutStarted> StartCheckoutAsync(string planCode, string ownerEmail, CancellationToken ct)
    {
        var subscription = await CurrentAsync(ct);
        if (HasPaidSubscription(subscription))
        {
            throw AppException.Conflict("already_subscribed", "You already have a paid plan. Change plan instead of starting a new checkout.");
        }

        var plan = Plans.Get(planCode);
        await EnsureFitsAsync(plan, ct);

        var site = platform.Value.PublicSiteUrl.TrimEnd('/');
        var session = await provider.CreateCheckoutAsync(new CheckoutRequest(
            tenants.Current,
            plan,
            ownerEmail,
            subscription.ProviderCustomerId,
            $"{site}/admin/billing?checkout=success",
            $"{site}/admin/billing?checkout=canceled"), ct);

        subscription.PendingCheckoutId = session.Id;
        subscription.PendingPlanCode = plan.Code;
        await db.SaveChangesAsync(ct);
        return new CheckoutStarted(session.Url);
    }

    public async Task<BillingOverview> ChangePlanAsync(string planCode, CancellationToken ct)
    {
        var subscription = await CurrentAsync(ct);
        if (!HasPaidSubscription(subscription))
        {
            throw AppException.Conflict("no_subscription", "Start a plan through checkout first.");
        }

        var plan = Plans.Get(planCode);
        if (plan.Code == subscription.PlanCode) return await GetOverviewAsync(ct);
        await EnsureFitsAsync(plan, ct);

        await provider.ChangePlanAsync(subscription, plan, ct);
        return await GetOverviewAsync(ct);
    }

    public async Task<BillingOverview> SetCancelAtPeriodEndAsync(bool cancel, CancellationToken ct)
    {
        var subscription = await CurrentAsync(ct);
        if (!HasPaidSubscription(subscription))
        {
            throw AppException.Conflict("no_subscription", "There's no paid plan to cancel. The free trial simply ends.");
        }

        await provider.SetCancelAtPeriodEndAsync(subscription, cancel, ct);
        return await GetOverviewAsync(ct);
    }

    // ── Demo mode only ─────────────────────────────────────────────────────

    public async Task<DemoCheckoutInfo> GetDemoCheckoutAsync(string sessionId, string ownerEmail, CancellationToken ct)
    {
        var (subscription, _) = await DemoCheckoutAsync(sessionId, ct);
        return new DemoCheckoutInfo(sessionId, tenants.Current.Name, ToDto(Plans.Get(subscription.PendingPlanCode!)), ownerEmail);
    }

    public async Task<BillingOverview> PayDemoCheckoutAsync(string sessionId, CancellationToken ct)
    {
        var (subscription, demo) = await DemoCheckoutAsync(sessionId, ct);
        await demo.CompleteCheckoutAsync(subscription, sessionId, Plans.Get(subscription.PendingPlanCode!), ct);
        return await GetOverviewAsync(ct);
    }

    public async Task<BillingOverview> SimulateRenewalAsync(bool succeeds, CancellationToken ct)
    {
        var demo = Demo();
        var subscription = await CurrentAsync(ct);
        if (!HasPaidSubscription(subscription)) throw AppException.Conflict("no_subscription", "Start a plan first.");

        if (succeeds) await demo.SimulatePaymentRecoveredAsync(subscription, ct);
        else await demo.SimulatePaymentFailedAsync(subscription, ct);
        return await GetOverviewAsync(ct);
    }

    private async Task<(Subscription, DemoBillingProvider)> DemoCheckoutAsync(string sessionId, CancellationToken ct)
    {
        var demo = Demo();
        var subscription = await CurrentAsync(ct);
        if (subscription.PendingCheckoutId != sessionId || subscription.PendingPlanCode is null)
        {
            throw AppException.NotFound("Checkout");
        }
        return (subscription, demo);
    }

    private DemoBillingProvider Demo() =>
        provider as DemoBillingProvider ?? throw AppException.NotFound("Demo checkout");

    // ── Helpers ────────────────────────────────────────────────────────────

    private async Task EnsureFitsAsync(Plan plan, CancellationToken ct)
    {
        var activeStaff = await db.Staff.CountAsync(s => s.IsActive, ct);
        if (SubscriptionPolicy.WhyNotSwitchTo(plan, activeStaff) is { } reason)
        {
            throw AppException.Conflict("plan_too_small", reason);
        }
    }

    private static bool HasPaidSubscription(Subscription s) =>
        s.ProviderSubscriptionId is not null && s.Status is SubscriptionStatus.Active or SubscriptionStatus.PastDue;

    private Task<Subscription> CurrentAsync(CancellationToken ct) =>
        db.Subscriptions.FirstAsync(s => s.TenantId == tenants.Current.Id, ct);

    /// <summary>Bookings made for this calendar month in the business's own time zone, cancelled ones included.</summary>
    public static Task<int> CountBookingsThisMonthAsync(AppDbContext db, Tenant tenant, DateTime nowUtc, CancellationToken ct)
    {
        var tz = tenant.GetTimeZone();
        var local = AvailabilityCalculator.ToLocal(nowUtc, tz);
        var firstOfMonth = new DateOnly(local.Year, local.Month, 1);
        var startUtc = AvailabilityCalculator.LocalDayInUtc(firstOfMonth, tz).Start;
        return db.Bookings.CountAsync(b => b.CreatedAtUtc >= startUtc, ct);
    }
}
