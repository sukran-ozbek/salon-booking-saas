namespace SalonBooking.Api.Domain;

/// <summary>Salon-wide settings, bound from the "Salon" config section.</summary>
public class SalonOptions
{
    public const string Section = "Salon";

    public string Name { get; set; } = "Lumen Hair & Beauty";
    public string Tagline { get; set; } = "Hair, nails and skin care in the heart of town";
    public string Address { get; set; } = "12 Example Street, Springfield";
    public string Phone { get; set; } = "+44 20 0000 0000";
    public string Currency { get; set; } = "GBP";

    /// <summary>IANA time zone of the salon. Opening hours are in this zone; the database stores UTC.</summary>
    public string TimeZone { get; set; } = "Europe/London";

    public int SlotStepMinutes { get; set; } = 15;
    public int MinNoticeMinutes { get; set; } = 60;
    public int MaxDaysAhead { get; set; } = 30;
    public int ReminderHoursBefore { get; set; } = 24;
    public int FreeCancellationHours { get; set; } = 2;

    /// <summary>Public site address, used for links in emails.</summary>
    public string PublicSiteUrl { get; set; } = "http://localhost:3000";

    public TimeZoneInfo GetTimeZone() => TimeZoneInfo.FindSystemTimeZoneById(TimeZone);
}
