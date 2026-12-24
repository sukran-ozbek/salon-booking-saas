using SalonBooking.Api.Domain;

namespace SalonBooking.Api.Features.Reports;

public sealed record ReportBooking(
    Guid StaffId,
    string StaffName,
    Guid ServiceId,
    string ServiceName,
    DayOfWeek LocalDayOfWeek,
    BookingStatus Status,
    decimal Price,
    bool CancelledLate);

public sealed record ReportRow(
    string Key,
    string Label,
    int Total,
    int Completed,
    int NoShows,
    int Cancelled,
    int LateCancellations,
    decimal NoShowRate,
    decimal LostRevenue);

public sealed record NoShowReportResult(
    DateOnly From,
    DateOnly To,
    string Currency,
    ReportRow Overall,
    IReadOnlyList<ReportRow> ByStaff,
    IReadOnlyList<ReportRow> ByService,
    IReadOnlyList<ReportRow> ByWeekday,
    int OpenPastBookings);

/// <summary>
/// No-show rate = no-shows / (completed + no-shows). Cancellations are counted separately,
/// and bookings still marked "confirmed" after their time are reported as open so they don't skew the rate.
/// Lost revenue = the booked price of no-shows and late cancellations.
/// </summary>
public static class NoShowReport
{
    public static NoShowReportResult Build(
        DateOnly from,
        DateOnly to,
        string currency,
        IReadOnlyCollection<ReportBooking> bookings)
    {
        var closed = bookings.Where(b => b.Status != BookingStatus.Confirmed).ToList();
        var open = bookings.Count - closed.Count;

        var byStaff = closed
            .GroupBy(b => (b.StaffId, b.StaffName))
            .Select(g => Row(g.Key.StaffId.ToString(), g.Key.StaffName, g))
            .OrderByDescending(r => r.NoShowRate).ThenBy(r => r.Label)
            .ToList();

        var byService = closed
            .GroupBy(b => (b.ServiceId, b.ServiceName))
            .Select(g => Row(g.Key.ServiceId.ToString(), g.Key.ServiceName, g))
            .OrderByDescending(r => r.NoShowRate).ThenBy(r => r.Label)
            .ToList();

        // Monday first, the way salons plan their week.
        var byWeekday = closed
            .GroupBy(b => b.LocalDayOfWeek)
            .OrderBy(g => ((int)g.Key + 6) % 7)
            .Select(g => Row(g.Key.ToString(), g.Key.ToString(), g))
            .ToList();

        return new NoShowReportResult(
            from, to, currency,
            Row("all", "All bookings", closed),
            byStaff, byService, byWeekday, open);
    }

    public static ReportRow Row(string key, string label, IEnumerable<ReportBooking> items)
    {
        var list = items as IReadOnlyCollection<ReportBooking> ?? items.ToList();
        var completed = list.Count(b => b.Status == BookingStatus.Completed);
        var noShows = list.Count(b => b.Status == BookingStatus.NoShow);
        var cancelled = list.Count(b => b.Status == BookingStatus.Cancelled);
        var late = list.Count(b => b.Status == BookingStatus.Cancelled && b.CancelledLate);
        var attendedOrMissed = completed + noShows;
        var rate = attendedOrMissed == 0 ? 0m : Math.Round((decimal)noShows / attendedOrMissed, 4);
        var lost = list
            .Where(b => b.Status == BookingStatus.NoShow || (b.Status == BookingStatus.Cancelled && b.CancelledLate))
            .Sum(b => b.Price);

        return new ReportRow(key, label, list.Count, completed, noShows, cancelled, late, rate, lost);
    }
}
