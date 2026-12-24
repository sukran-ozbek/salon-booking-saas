using SalonBooking.Api.Domain;
using SalonBooking.Api.Features.Reports;

namespace SalonBooking.Tests.Unit;

public class NoShowReportTests
{
    private static readonly Guid Maya = Guid.NewGuid();
    private static readonly Guid Leo = Guid.NewGuid();
    private static readonly Guid Cut = Guid.NewGuid();

    private static ReportBooking B(Guid staff, BookingStatus status, decimal price = 50m, bool late = false, DayOfWeek day = DayOfWeek.Monday) =>
        new(staff, staff == Maya ? "Maya" : "Leo", Cut, "Cut", day, status, price, late);

    [Fact]
    public void Rate_is_no_shows_out_of_appointments_that_happened_or_were_missed()
    {
        var items = new[]
        {
            B(Maya, BookingStatus.Completed), B(Maya, BookingStatus.Completed), B(Maya, BookingStatus.Completed),
            B(Maya, BookingStatus.NoShow),
            B(Maya, BookingStatus.Cancelled), // not part of the rate
        };

        var report = NoShowReport.Build(new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31), "GBP", items);

        Assert.Equal(0.25m, report.Overall.NoShowRate);
        Assert.Equal(1, report.Overall.NoShows);
        Assert.Equal(1, report.Overall.Cancelled);
    }

    [Fact]
    public void Lost_revenue_counts_no_shows_and_late_cancellations_only()
    {
        var items = new[]
        {
            B(Maya, BookingStatus.NoShow, 40m),
            B(Maya, BookingStatus.Cancelled, 30m, late: true),
            B(Maya, BookingStatus.Cancelled, 99m, late: false),
            B(Maya, BookingStatus.Completed, 70m),
        };

        var report = NoShowReport.Build(default, default, "GBP", items);

        Assert.Equal(70m, report.Overall.LostRevenue);
        Assert.Equal(1, report.Overall.LateCancellations);
    }

    [Fact]
    public void Open_past_bookings_are_reported_but_left_out_of_the_rate()
    {
        var items = new[] { B(Leo, BookingStatus.Confirmed), B(Leo, BookingStatus.Completed) };

        var report = NoShowReport.Build(default, default, "GBP", items);

        Assert.Equal(1, report.OpenPastBookings);
        Assert.Equal(1, report.Overall.Total);
        Assert.Equal(0m, report.Overall.NoShowRate);
    }

    [Fact]
    public void Groups_by_staff_with_the_worst_rate_first_and_weekdays_from_monday()
    {
        var items = new[]
        {
            B(Maya, BookingStatus.Completed, day: DayOfWeek.Sunday),
            B(Leo, BookingStatus.NoShow, day: DayOfWeek.Wednesday),
            B(Leo, BookingStatus.Completed, day: DayOfWeek.Monday),
        };

        var report = NoShowReport.Build(default, default, "GBP", items);

        Assert.Equal(["Leo", "Maya"], report.ByStaff.Select(r => r.Label));
        Assert.Equal(["Monday", "Wednesday", "Sunday"], report.ByWeekday.Select(r => r.Label));
    }
}
