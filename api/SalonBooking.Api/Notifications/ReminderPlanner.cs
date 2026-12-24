namespace SalonBooking.Api.Notifications;

/// <summary>Decides when the reminder for a booking should go out.</summary>
public static class ReminderPlanner
{
    /// <summary>Shortest gap for a same-day reminder: no point reminding someone who booked an hour ago.</summary>
    public static readonly TimeSpan MinimumLeadForShortReminder = TimeSpan.FromHours(3);

    public static readonly TimeSpan ShortReminderBefore = TimeSpan.FromHours(2);

    /// <summary>
    /// Normally <paramref name="hoursBefore"/> hours before the start. If the booking was made later than that,
    /// a short reminder 2 hours before, as long as the booking is at least 3 hours away. Otherwise no reminder.
    /// </summary>
    public static DateTime? GetReminderTimeUtc(DateTime startUtc, DateTime nowUtc, int hoursBefore)
    {
        var standard = startUtc.AddHours(-hoursBefore);
        if (standard > nowUtc) return standard;

        if (startUtc - nowUtc >= MinimumLeadForShortReminder)
        {
            return startUtc - ShortReminderBefore;
        }

        return null;
    }
}
