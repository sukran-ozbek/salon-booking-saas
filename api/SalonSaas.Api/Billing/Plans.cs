namespace SalonSaas.Api.Billing;

/// <summary>A subscription plan. Prices are what the payment provider charges; limits are enforced by the API.</summary>
public sealed record Plan(
    string Code,
    string Name,
    decimal MonthlyPrice,
    string Currency,
    int MaxStaff,
    int? MaxBookingsPerMonth,
    bool SmsReminders,
    bool NoShowReport,
    IReadOnlyList<string> Highlights);

public static class Plans
{
    public const string Starter = "starter";
    public const string Studio = "studio";
    public const string Pro = "pro";

    /// <summary>New businesses try this plan for free during the trial.</summary>
    public const string TrialPlan = Studio;

    public static readonly IReadOnlyList<Plan> All =
    [
        new(Starter, "Starter", 19m, "GBP", MaxStaff: 1, MaxBookingsPerMonth: 150, SmsReminders: false, NoShowReport: false,
            ["1 staff calendar", "150 bookings a month", "Online booking page", "Email confirmations and reminders"]),
        new(Studio, "Studio", 39m, "GBP", MaxStaff: 5, MaxBookingsPerMonth: null, SmsReminders: false, NoShowReport: true,
            ["Up to 5 staff calendars", "Unlimited bookings", "No-show report", "Email confirmations and reminders"]),
        new(Pro, "Pro", 79m, "GBP", MaxStaff: 15, MaxBookingsPerMonth: null, SmsReminders: true, NoShowReport: true,
            ["Up to 15 staff calendars", "Unlimited bookings", "SMS reminders", "No-show report"]),
    ];

    public static Plan? Find(string? code) => All.FirstOrDefault(p => p.Code == code);

    public static Plan Get(string code) => Find(code) ?? throw new InvalidOperationException($"Unknown plan '{code}'.");
}
