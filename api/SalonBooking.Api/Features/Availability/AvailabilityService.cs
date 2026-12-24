using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SalonBooking.Api.Data;
using SalonBooking.Api.Domain;
using SalonBooking.Api.Infrastructure;

namespace SalonBooking.Api.Features.Availability;

public sealed record SlotDto(DateTime StartUtc, string LocalTime, IReadOnlyList<Guid> StaffIds);

public sealed record AvailabilityResponse(DateOnly Date, string TimeZone, Guid ServiceId, int DurationMinutes, IReadOnlyList<SlotDto> Slots);

/// <summary>Loads schedules and bookings from the database and hands them to <see cref="AvailabilityCalculator"/>.</summary>
public sealed class AvailabilityService(AppDbContext db, IOptions<SalonOptions> options, IClock clock)
{
    public async Task<(Service Service, IReadOnlyList<Slot> Slots)> GetSlotsAsync(
        Guid serviceId, DateOnly date, Guid? staffId, CancellationToken ct)
    {
        var salon = options.Value;
        var tz = salon.GetTimeZone();

        var service = await db.Services.FirstOrDefaultAsync(s => s.Id == serviceId && s.IsActive, ct)
                      ?? throw AppException.NotFound("Service");

        var today = DateOnly.FromDateTime(AvailabilityCalculator.ToLocal(clock.UtcNow, tz));
        if (date < today || date > today.AddDays(salon.MaxDaysAhead))
        {
            return (service, []);
        }

        var staffQuery = db.Staff
            .Where(s => s.IsActive && s.StaffServices.Any(ss => ss.ServiceId == serviceId));
        if (staffId is { } sid)
        {
            staffQuery = staffQuery.Where(s => s.Id == sid);
        }

        var dayOfWeek = date.DayOfWeek;
        var staff = await staffQuery
            .Select(s => new
            {
                s.Id,
                s.SortOrder,
                Blocks = s.WorkingHours.Where(w => w.DayOfWeek == dayOfWeek).Select(w => new { w.Start, w.End }).ToList(),
            })
            .ToListAsync(ct);

        if (staff.Count == 0)
        {
            if (staffId is not null) throw AppException.BadRequest("staff_not_available", "This staff member doesn't offer that service.");
            return (service, []);
        }

        var day = AvailabilityCalculator.LocalDayInUtc(date, tz);
        var ids = staff.Select(s => s.Id).ToList();

        // Look a little beyond the day so a booking that starts late the previous evening is still seen.
        var windowStart = day.Start.AddHours(-12);
        var bookings = await db.Bookings
            .Where(b => ids.Contains(b.StaffMemberId)
                        && b.Status != BookingStatus.Cancelled
                        && b.StartUtc < day.End
                        && b.BlockedUntilUtc > windowStart)
            .Select(b => new { b.StaffMemberId, b.StartUtc, b.BlockedUntilUtc })
            .ToListAsync(ct);

        var timeOff = await db.TimeOff
            .Where(t => ids.Contains(t.StaffMemberId) && t.StartUtc < day.End && t.EndUtc > day.Start)
            .Select(t => new { t.StaffMemberId, t.StartUtc, t.EndUtc })
            .ToListAsync(ct);

        var staffDays = staff.Select(s => new StaffDay(
                s.Id,
                s.SortOrder,
                s.Blocks.Select(b => new LocalBlock(b.Start, b.End)).ToList(),
                bookings.Where(b => b.StaffMemberId == s.Id).Select(b => new UtcRange(b.StartUtc, b.BlockedUntilUtc))
                    .Concat(timeOff.Where(t => t.StaffMemberId == s.Id).Select(t => new UtcRange(t.StartUtc, t.EndUtc)))
                    .ToList()))
            .ToList();

        var request = new SlotRequest(
            date,
            tz,
            service.DurationMinutes,
            service.BufferMinutes,
            salon.SlotStepMinutes,
            clock.UtcNow.AddMinutes(salon.MinNoticeMinutes));

        return (service, AvailabilityCalculator.GetSlots(request, staffDays));
    }
}

public static class AvailabilityEndpoints
{
    public static void MapAvailabilityEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/availability", async (
                Guid serviceId,
                DateOnly date,
                Guid? staffId,
                AvailabilityService availability,
                IOptions<SalonOptions> options,
                CancellationToken ct) =>
            {
                var (service, slots) = await availability.GetSlotsAsync(serviceId, date, staffId, ct);
                return TypedResults.Ok(new AvailabilityResponse(
                    date,
                    options.Value.TimeZone,
                    service.Id,
                    service.DurationMinutes,
                    slots.Select(s => new SlotDto(s.StartUtc, s.LocalStart.ToString("HH:mm"), s.StaffIds)).ToList()));
            })
            .WithTags("Booking")
            .WithSummary("Free start times for a service on a day (salon local date), for one staff member or anyone.");
    }
}
