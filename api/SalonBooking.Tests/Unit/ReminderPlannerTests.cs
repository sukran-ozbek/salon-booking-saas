using SalonBooking.Api.Notifications;

namespace SalonBooking.Tests.Unit;

public class ReminderPlannerTests
{
    private static readonly DateTime Now = new(2027, 1, 12, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Sends_the_day_before_when_booked_well_ahead()
    {
        var start = Now.AddDays(5);

        Assert.Equal(start.AddHours(-24), ReminderPlanner.GetReminderTimeUtc(start, Now, 24));
    }

    [Fact]
    public void Sends_two_hours_before_when_booked_for_later_today()
    {
        var start = Now.AddHours(6);

        Assert.Equal(start.AddHours(-2), ReminderPlanner.GetReminderTimeUtc(start, Now, 24));
    }

    [Fact]
    public void Skips_the_reminder_when_the_appointment_is_very_soon()
    {
        Assert.Null(ReminderPlanner.GetReminderTimeUtc(Now.AddHours(2), Now, 24));
    }
}
