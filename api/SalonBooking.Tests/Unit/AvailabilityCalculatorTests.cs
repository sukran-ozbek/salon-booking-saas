using SalonBooking.Api.Features.Availability;

namespace SalonBooking.Tests.Unit;

public class AvailabilityCalculatorTests
{
    private static readonly TimeZoneInfo London = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");

    // A Tuesday in winter, when London is on UTC.
    private static readonly DateOnly Winter = new(2027, 1, 12);

    private static readonly Guid Maya = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Leo = Guid.Parse("00000000-0000-0000-0000-000000000002");

    private static SlotRequest Request(DateOnly date, int duration = 60, int buffer = 0, int step = 30, DateTime? earliest = null) =>
        new(date, London, duration, buffer, step, earliest ?? DateTime.MinValue);

    private static StaffDay Day(Guid id, params (string Start, string End)[] blocks) =>
        new(id, 0, blocks.Select(b => new LocalBlock(TimeOnly.Parse(b.Start), TimeOnly.Parse(b.End))).ToList(), []);

    private static DateTime Utc(int y, int m, int d, int h, int min = 0) => new(y, m, d, h, min, 0, DateTimeKind.Utc);

    private static List<string> Times(IEnumerable<Slot> slots) => slots.Select(s => s.LocalStart.ToString("HH:mm")).ToList();

    [Fact]
    public void Offers_every_start_that_fits_inside_the_working_block()
    {
        var slots = AvailabilityCalculator.GetSlots(Request(Winter), [Day(Maya, ("09:00", "11:00"))]);

        Assert.Equal(["09:00", "09:30", "10:00"], Times(slots));
    }

    [Fact]
    public void Lunch_break_is_never_booked()
    {
        var slots = AvailabilityCalculator.GetSlots(Request(Winter), [Day(Maya, ("09:00", "10:30"), ("11:30", "13:00"))]);

        Assert.Equal(["09:00", "09:30", "11:30", "12:00"], Times(slots));
    }

    [Fact]
    public void Existing_booking_and_its_buffer_block_the_chair()
    {
        // Booked 10:00-10:45, clean-up until 11:00.
        var busy = new UtcRange(Utc(2027, 1, 12, 10), Utc(2027, 1, 12, 11));
        var staff = new StaffDay(Maya, 0, [new LocalBlock(new TimeOnly(9, 0), new TimeOnly(13, 0))], [busy]);

        // A 45 minute service with 15 minutes buffer needs a free hour.
        var slots = AvailabilityCalculator.GetSlots(Request(Winter, duration: 45, buffer: 15, step: 15), [staff]);

        Assert.DoesNotContain("09:15", Times(slots)); // its buffer would run into the 10:00 booking
        Assert.Contains("09:00", Times(slots));
        Assert.DoesNotContain("10:30", Times(slots));
        Assert.Contains("11:00", Times(slots));
    }

    [Fact]
    public void Last_appointment_may_end_exactly_at_closing_even_with_buffer()
    {
        var slots = AvailabilityCalculator.GetSlots(Request(Winter, duration: 60, buffer: 15, step: 15), [Day(Maya, ("16:00", "18:00"))]);

        Assert.Equal("17:00", Times(slots).Last());
    }

    [Fact]
    public void Time_off_removes_slots()
    {
        var off = new UtcRange(Utc(2027, 1, 12, 9), Utc(2027, 1, 12, 12));
        var staff = new StaffDay(Maya, 0, [new LocalBlock(new TimeOnly(9, 0), new TimeOnly(14, 0))], [off]);

        var slots = AvailabilityCalculator.GetSlots(Request(Winter), [staff]);

        Assert.Equal(["12:00", "12:30", "13:00"], Times(slots));
    }

    [Fact]
    public void Minimum_notice_hides_slots_that_are_too_soon()
    {
        var earliest = Utc(2027, 1, 12, 10, 15);

        var slots = AvailabilityCalculator.GetSlots(Request(Winter, earliest: earliest), [Day(Maya, ("09:00", "12:00"))]);

        Assert.Equal(["10:30", "11:00"], Times(slots));
    }

    [Fact]
    public void Service_longer_than_any_block_has_no_slots()
    {
        var slots = AvailabilityCalculator.GetSlots(Request(Winter, duration: 180), [Day(Maya, ("09:00", "11:00"), ("12:00", "14:00"))]);

        Assert.Empty(slots);
    }

    [Fact]
    public void Anyone_option_merges_staff_and_puts_the_least_busy_first()
    {
        var leoBooking = new UtcRange(Utc(2027, 1, 12, 15), Utc(2027, 1, 12, 16));
        var maya = Day(Maya, ("09:00", "10:00"));
        var leo = new StaffDay(Leo, 1, [new LocalBlock(new TimeOnly(9, 0), new TimeOnly(10, 0))], [leoBooking]);

        var slots = AvailabilityCalculator.GetSlots(Request(Winter), [leo, maya]);

        var nine = Assert.Single(slots);
        Assert.Equal([Maya, Leo], nine.StaffIds);
    }

    [Fact]
    public void Summer_time_converts_local_opening_hours_to_the_right_utc_time()
    {
        var summer = new DateOnly(2027, 7, 13);

        var slots = AvailabilityCalculator.GetSlots(Request(summer), [Day(Maya, ("09:00", "10:00"))]);

        // 09:00 in London in July is 08:00 UTC.
        Assert.Equal(Utc(2027, 7, 13, 8), Assert.Single(slots).StartUtc);
    }

    [Fact]
    public void Clocks_going_forward_skip_the_missing_hour()
    {
        // 28 March 2027: at 01:00 London jumps to 02:00.
        var changeDay = new DateOnly(2027, 3, 28);

        var slots = AvailabilityCalculator.GetSlots(Request(changeDay, duration: 30), [Day(Maya, ("00:00", "03:00"))]);

        Assert.DoesNotContain("01:00", Times(slots));
        Assert.DoesNotContain("01:30", Times(slots));
        Assert.Contains("02:00", Times(slots));
        Assert.All(slots, s => Assert.Equal(DateTimeKind.Utc, s.StartUtc.Kind));
    }

    [Fact]
    public void Local_day_is_23_hours_when_clocks_go_forward()
    {
        var range = AvailabilityCalculator.LocalDayInUtc(new DateOnly(2027, 3, 28), London);

        Assert.Equal(TimeSpan.FromHours(23), range.End - range.Start);
    }

    [Fact]
    public void Invalid_duration_is_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            AvailabilityCalculator.GetSlots(Request(Winter, duration: 0), [Day(Maya, ("09:00", "10:00"))]));
    }
}
