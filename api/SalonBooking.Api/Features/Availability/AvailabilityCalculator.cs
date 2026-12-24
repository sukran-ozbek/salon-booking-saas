namespace SalonBooking.Api.Features.Availability;

/// <summary>A time range in UTC, end exclusive.</summary>
public readonly record struct UtcRange(DateTime Start, DateTime End)
{
    public bool Overlaps(UtcRange other) => Start < other.End && other.Start < End;
}

/// <summary>A local working block, such as 09:00-13:00.</summary>
public readonly record struct LocalBlock(TimeOnly Start, TimeOnly End);

/// <summary>What the calculator needs to know about one staff member on one day.</summary>
public sealed record StaffDay(
    Guid StaffId,
    int SortOrder,
    IReadOnlyList<LocalBlock> WorkingBlocks,
    IReadOnlyList<UtcRange> Busy);

public sealed record SlotRequest(
    DateOnly Date,
    TimeZoneInfo TimeZone,
    int DurationMinutes,
    int BufferMinutes,
    int StepMinutes,
    DateTime EarliestStartUtc);

/// <summary>A start time and the staff who can take it, least busy first.</summary>
public sealed record Slot(DateTime StartUtc, DateTime LocalStart, IReadOnlyList<Guid> StaffIds);

/// <summary>
/// Works out free start times for one service on one day. Pure logic with no database,
/// so the tricky parts (breaks, buffers, time off, daylight saving) are covered by unit tests.
/// </summary>
public static class AvailabilityCalculator
{
    public static IReadOnlyList<Slot> GetSlots(SlotRequest request, IReadOnlyList<StaffDay> staff)
    {
        if (request.DurationMinutes <= 0) throw new ArgumentOutOfRangeException(nameof(request), "Duration must be positive.");
        if (request.StepMinutes <= 0) throw new ArgumentOutOfRangeException(nameof(request), "Step must be positive.");

        var duration = TimeSpan.FromMinutes(request.DurationMinutes);
        var blocked = TimeSpan.FromMinutes(request.DurationMinutes + request.BufferMinutes);
        var step = TimeSpan.FromMinutes(request.StepMinutes);

        // start (UTC) -> (local start, staff who are free)
        var byStart = new SortedDictionary<DateTime, (DateTime Local, List<StaffDay> Staff)>();

        foreach (var person in staff)
        {
            foreach (var block in person.WorkingBlocks)
            {
                var localStart = request.Date.ToDateTime(block.Start);
                var localEnd = request.Date.ToDateTime(block.End);
                if (localEnd <= localStart) continue;

                var blockEndUtc = ToUtc(localEnd, request.TimeZone);
                if (blockEndUtc is null) continue;

                for (var local = localStart; local + duration <= localEnd; local += step)
                {
                    // Skip local times that don't exist on the day clocks go forward.
                    var startUtc = ToUtc(local, request.TimeZone);
                    if (startUtc is null) continue;

                    var appointment = new UtcRange(startUtc.Value, startUtc.Value + duration);
                    if (appointment.End > blockEndUtc.Value) continue;
                    if (appointment.Start < request.EarliestStartUtc) continue;

                    var chair = new UtcRange(startUtc.Value, startUtc.Value + blocked);
                    if (person.Busy.Any(b => b.Overlaps(chair))) continue;

                    if (!byStart.TryGetValue(startUtc.Value, out var entry))
                    {
                        entry = (local, new List<StaffDay>());
                        byStart[startUtc.Value] = entry;
                    }
                    entry.Staff.Add(person);
                }
            }
        }

        return byStart
            .Select(kv => new Slot(
                kv.Key,
                kv.Value.Local,
                kv.Value.Staff
                    .Distinct()
                    .OrderBy(s => s.Busy.Count)
                    .ThenBy(s => s.SortOrder)
                    .Select(s => s.StaffId)
                    .ToList()))
            .ToList();
    }

    /// <summary>The UTC range of a whole local day. A day can be 23 or 25 hours long when clocks change.</summary>
    public static UtcRange LocalDayInUtc(DateOnly date, TimeZoneInfo tz)
    {
        var start = ToUtc(date.ToDateTime(TimeOnly.MinValue), tz) ?? ToUtc(date.ToDateTime(new TimeOnly(1, 0)), tz)!.Value;
        var next = date.AddDays(1);
        var end = ToUtc(next.ToDateTime(TimeOnly.MinValue), tz) ?? ToUtc(next.ToDateTime(new TimeOnly(1, 0)), tz)!.Value;
        return new UtcRange(start, end);
    }

    /// <summary>Converts salon local time to UTC, or null when that local time is skipped by a clock change.</summary>
    public static DateTime? ToUtc(DateTime local, TimeZoneInfo tz)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (tz.IsInvalidTime(unspecified)) return null;
        return TimeZoneInfo.ConvertTimeToUtc(unspecified, tz);
    }

    public static DateTime ToLocal(DateTime utc, TimeZoneInfo tz) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), tz);
}
