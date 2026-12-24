namespace SalonSaas.Api.Domain;

/// <summary>
/// One business on the platform (a salon, a barber, a nail studio). Everything a business owns carries its id.
/// The booking rules that used to live in config are per business now, so each one can set its own.
/// </summary>
public class Tenant
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Used in the public booking address, for example /s/lumen.</summary>
    public required string Slug { get; set; }

    public required string Name { get; set; }
    public string? Tagline { get; set; }
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string Currency { get; set; } = "GBP";

    /// <summary>IANA time zone of the business. Opening hours are in this zone; the database stores UTC.</summary>
    public string TimeZone { get; set; } = "Europe/London";

    public int SlotStepMinutes { get; set; } = 15;
    public int MinNoticeMinutes { get; set; } = 60;
    public int MaxDaysAhead { get; set; } = 30;
    public int ReminderHoursBefore { get; set; } = 24;
    public int FreeCancellationHours { get; set; } = 2;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public Subscription? Subscription { get; set; }

    public TimeZoneInfo GetTimeZone() => TimeZoneInfo.FindSystemTimeZoneById(TimeZone);
}

public enum SubscriptionStatus
{
    /// <summary>Free trial, no card yet.</summary>
    Trialing = 0,
    Active = 1,

    /// <summary>The last renewal payment failed. Bookings keep working for a grace period while the provider retries.</summary>
    PastDue = 2,
    Canceled = 3,

    /// <summary>Checkout started but the first payment didn't go through.</summary>
    Incomplete = 4,
}

/// <summary>The business's plan and where it stands with the payment provider. One row per business.</summary>
public class Subscription
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Tenant Tenant { get; set; } = null!;

    public required string PlanCode { get; set; }
    public SubscriptionStatus Status { get; set; } = SubscriptionStatus.Trialing;
    public DateTime? TrialEndsAtUtc { get; set; }
    public DateTime? CurrentPeriodEndUtc { get; set; }
    public bool CancelAtPeriodEnd { get; set; }
    public DateTime? PastDueSinceUtc { get; set; }

    public string? ProviderCustomerId { get; set; }
    public string? ProviderSubscriptionId { get; set; }

    /// <summary>The checkout the owner started last, so the demo checkout page can find it.</summary>
    public string? PendingCheckoutId { get; set; }
    public string? PendingPlanCode { get; set; }

    /// <summary>Creation time of the newest provider event applied. Older events that arrive late are ignored.</summary>
    public DateTime? LastEventAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>Every webhook event handled, by the provider's event id, so a retried delivery is applied only once.</summary>
public class BillingEventLog
{
    public required string Id { get; set; }
    public required string Type { get; set; }
    public Guid? TenantId { get; set; }
    public required string Outcome { get; set; }
    public DateTime ReceivedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>Platform-wide settings, bound from the "Platform" config section.</summary>
public class PlatformOptions
{
    public const string Section = "Platform";

    public string Name { get; set; } = "Salon Booking SaaS";

    /// <summary>Public site address, used for links in emails and for checkout return pages.</summary>
    public string PublicSiteUrl { get; set; } = "http://localhost:3000";
}
