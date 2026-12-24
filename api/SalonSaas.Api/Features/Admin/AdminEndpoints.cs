using System.Security.Claims;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SalonSaas.Api.Billing;
using SalonSaas.Api.Data;
using SalonSaas.Api.Domain;
using SalonSaas.Api.Features.Auth;
using SalonSaas.Api.Features.Availability;
using SalonSaas.Api.Features.Bookings;
using SalonSaas.Api.Features.Reports;
using SalonSaas.Api.Infrastructure;

namespace SalonSaas.Api.Features.Admin;

public sealed record CalendarBooking(
    Guid Id,
    string Status,
    DateTime StartUtc,
    DateTime EndUtc,
    string LocalStart,
    string LocalEnd,
    int StartMinute,
    int DurationMinutes,
    string ServiceName,
    string CustomerName,
    string? CustomerPhone,
    string CustomerEmail,
    string? Notes,
    decimal Price);

public sealed record CalendarBlock(string Start, string End);

public sealed record CalendarTimeOff(Guid Id, string LocalStart, string LocalEnd, int StartMinute, int DurationMinutes, string? Reason);

public sealed record CalendarColumn(
    Guid StaffId,
    string StaffName,
    string Title,
    string Color,
    IReadOnlyList<CalendarBlock> WorkingHours,
    IReadOnlyList<CalendarBooking> Bookings,
    IReadOnlyList<CalendarTimeOff> TimeOff);

public sealed record CalendarResponse(DateOnly Date, string TimeZone, string Currency, IReadOnlyList<CalendarColumn> Columns);

public sealed record UpdateStatusRequest(BookingStatus Status);

public sealed record TimeOffRequest(Guid StaffId, DateTimeOffset Start, DateTimeOffset End, string? Reason);

public sealed record TimeOffDto(Guid Id, Guid StaffId, string StaffName, DateTime StartUtc, DateTime EndUtc, string? Reason);

public sealed record NotificationDto(
    Guid Id, Guid BookingId, string Kind, string Channel, string Recipient, string Subject, string Body,
    bool Delivered, bool Simulated, string? Error, DateTime CreatedAtUtc);

public sealed class UpdateStatusRequestValidator : AbstractValidator<UpdateStatusRequest>
{
    public UpdateStatusRequestValidator()
    {
        RuleFor(x => x.Status).IsInEnum().NotEqual(BookingStatus.Confirmed)
            .WithMessage("Choose completed, no-show or cancelled.");
    }
}

public sealed class TimeOffRequestValidator : AbstractValidator<TimeOffRequest>
{
    public TimeOffRequestValidator()
    {
        RuleFor(x => x.StaffId).NotEmpty();
        RuleFor(x => x.End).GreaterThan(x => x.Start).WithMessage("End must be after start.");
        RuleFor(x => x).Must(x => x.End - x.Start <= TimeSpan.FromDays(60)).WithMessage("Time off can be at most 60 days at once.");
        RuleFor(x => x.Reason).MaximumLength(200);
    }
}

public static class AdminEndpoints
{
    public static void MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var staff = app.MapGroup("/api/admin").WithTags("Admin").RequireAuthorization(Policies.AnyStaff);
        var owner = app.MapGroup("/api/admin").WithTags("Admin (owner)").RequireAuthorization(Policies.Owner);

        staff.MapGet("/calendar", GetCalendar)
            .WithSummary("One day, one column per staff member. Staff accounts see only their own column.");

        staff.MapPatch("/bookings/{id:guid}/status", async (
                Guid id, UpdateStatusRequest request, ClaimsPrincipal user, BookingService bookings, CancellationToken ct) =>
                TypedResults.Ok(await bookings.ChangeStatusByStaffAsync(id, request.Status, user.IsOwner() ? null : user.StaffId(), ct)))
            .Validate<UpdateStatusRequest>()
            .WithSummary("Mark a booking completed, no-show or cancelled.");

        owner.MapGet("/reports/no-shows", GetNoShowReport)
            .WithSummary("No-show rate and lost revenue by staff, service and weekday.");

        owner.MapGet("/notifications", async (int? take, AppDbContext db, CancellationToken ct) =>
                TypedResults.Ok(await db.Notifications
                    .OrderByDescending(n => n.CreatedAtUtc)
                    .Take(Math.Clamp(take ?? 50, 1, 200))
                    .Select(n => new NotificationDto(n.Id, n.BookingId, n.Kind.ToString(), n.Channel, n.Recipient, n.Subject, n.Body,
                        n.Delivered, n.Simulated, n.Error, n.CreatedAtUtc))
                    .ToListAsync(ct)))
            .WithSummary("Messages sent to customers (or logged, in demo mode).");

        owner.MapGet("/time-off", async (AppDbContext db, IClock clock, CancellationToken ct) =>
                TypedResults.Ok(await db.TimeOff
                    .Where(t => t.EndUtc > clock.UtcNow)
                    .OrderBy(t => t.StartUtc)
                    .Select(t => new TimeOffDto(t.Id, t.StaffMemberId, t.StaffMember.Name, t.StartUtc, t.EndUtc, t.Reason))
                    .ToListAsync(ct)))
            .WithSummary("Upcoming time off.");

        owner.MapPost("/time-off", AddTimeOff)
            .Validate<TimeOffRequest>()
            .WithSummary("Block time for a staff member. Fails if it overlaps confirmed bookings.");

        owner.MapDelete("/time-off/{id:guid}", async (Guid id, AppDbContext db, CancellationToken ct) =>
            {
                // FirstOrDefault, not Find: Find can return a tracked row without applying the tenant filter.
                var item = await db.TimeOff.FirstOrDefaultAsync(t => t.Id == id, ct) ?? throw AppException.NotFound("Time off");
                db.TimeOff.Remove(item);
                await db.SaveChangesAsync(ct);
                return TypedResults.NoContent();
            })
            .WithSummary("Remove time off.");
    }

    private static async Task<IResult> GetCalendar(
        DateOnly date, ClaimsPrincipal user, AppDbContext db, ITenantContext tenants, CancellationToken ct)
    {
        var salon = tenants.Current;
        var tz = salon.GetTimeZone();
        var day = AvailabilityCalculator.LocalDayInUtc(date, tz);
        var dayStartLocal = date.ToDateTime(TimeOnly.MinValue);

        var staffQuery = db.Staff.Where(s => s.IsActive);
        if (!user.IsOwner())
        {
            var own = user.StaffId();
            staffQuery = staffQuery.Where(s => s.Id == own);
        }

        var staff = await staffQuery
            .OrderBy(s => s.SortOrder)
            .Select(s => new
            {
                s.Id, s.Name, s.Title, s.Color,
                Hours = s.WorkingHours.Where(w => w.DayOfWeek == date.DayOfWeek).OrderBy(w => w.Start).ToList(),
            })
            .ToListAsync(ct);
        var ids = staff.Select(s => s.Id).ToList();

        var bookings = await db.Bookings
            .Where(b => ids.Contains(b.StaffMemberId) && b.StartUtc >= day.Start && b.StartUtc < day.End)
            .OrderBy(b => b.StartUtc)
            .Select(b => new
            {
                b.Id, b.StaffMemberId, b.Status, b.StartUtc, b.EndUtc, b.Notes, b.Price,
                Service = b.Service.Name,
                Customer = b.Customer.Name,
                b.Customer.Phone,
                b.Customer.Email,
            })
            .ToListAsync(ct);

        var timeOff = await db.TimeOff
            .Where(t => ids.Contains(t.StaffMemberId) && t.StartUtc < day.End && t.EndUtc > day.Start)
            .ToListAsync(ct);

        int MinuteOfDay(DateTime utc) => (int)(AvailabilityCalculator.ToLocal(utc, tz) - dayStartLocal).TotalMinutes;
        string Hm(DateTime utc) => AvailabilityCalculator.ToLocal(utc, tz).ToString("HH:mm");

        var columns = staff.Select(s => new CalendarColumn(
            s.Id, s.Name, s.Title, s.Color,
            s.Hours.Select(h => new CalendarBlock(h.Start.ToString("HH:mm"), h.End.ToString("HH:mm"))).ToList(),
            bookings.Where(b => b.StaffMemberId == s.Id).Select(b => new CalendarBooking(
                b.Id, b.Status.ToString(), b.StartUtc, b.EndUtc, Hm(b.StartUtc), Hm(b.EndUtc),
                MinuteOfDay(b.StartUtc), (int)(b.EndUtc - b.StartUtc).TotalMinutes,
                b.Service, b.Customer, b.Phone, b.Email, b.Notes, b.Price)).ToList(),
            timeOff.Where(t => t.StaffMemberId == s.Id).Select(t =>
            {
                var start = t.StartUtc < day.Start ? day.Start : t.StartUtc;
                var end = t.EndUtc > day.End ? day.End : t.EndUtc;
                return new CalendarTimeOff(t.Id, Hm(start), Hm(end), MinuteOfDay(start), (int)(end - start).TotalMinutes, t.Reason);
            }).ToList())).ToList();

        return TypedResults.Ok(new CalendarResponse(date, salon.TimeZone, salon.Currency, columns));
    }

    private static async Task<IResult> GetNoShowReport(
        DateOnly? from, DateOnly? to, AppDbContext db, ITenantContext tenants, IClock clock, CancellationToken ct)
    {
        var salon = tenants.Current;
        if (!Plans.Get(salon.Subscription!.PlanCode).NoShowReport)
        {
            throw new AppException(StatusCodes.Status403Forbidden, "plan_feature", "The no-show report is on the Studio and Pro plans.");
        }

        var tz = salon.GetTimeZone();
        var today = DateOnly.FromDateTime(AvailabilityCalculator.ToLocal(clock.UtcNow, tz));
        var toDate = to ?? today;
        var fromDate = from ?? toDate.AddDays(-89);
        if (fromDate > toDate) throw AppException.BadRequest("invalid_range", "The start date must be before the end date.");
        if (toDate.DayNumber - fromDate.DayNumber > 366) throw AppException.BadRequest("invalid_range", "Choose a range of at most a year.");

        var startUtc = AvailabilityCalculator.LocalDayInUtc(fromDate, tz).Start;
        var endUtc = AvailabilityCalculator.LocalDayInUtc(toDate, tz).End;
        var now = clock.UtcNow;
        var lateWindow = TimeSpan.FromHours(salon.FreeCancellationHours);

        // Only appointments whose time has come: future bookings can't be no-shows yet.
        var rows = await db.Bookings
            .Where(b => b.StartUtc >= startUtc && b.StartUtc < endUtc && b.StartUtc <= now)
            .Select(b => new
            {
                b.StaffMemberId, Staff = b.StaffMember.Name,
                b.ServiceId, Service = b.Service.Name,
                b.StartUtc, b.Status, b.Price, b.StatusChangedAtUtc,
            })
            .ToListAsync(ct);

        var items = rows.Select(r => new ReportBooking(
                r.StaffMemberId, r.Staff, r.ServiceId, r.Service,
                AvailabilityCalculator.ToLocal(r.StartUtc, tz).DayOfWeek,
                r.Status, r.Price,
                r.Status == BookingStatus.Cancelled && r.StatusChangedAtUtc is { } changed && changed > r.StartUtc - lateWindow))
            .ToList();

        return TypedResults.Ok(NoShowReport.Build(fromDate, toDate, salon.Currency, items));
    }

    private static async Task<IResult> AddTimeOff(TimeOffRequest request, AppDbContext db, CancellationToken ct)
    {
        var staffMember = await db.Staff.FirstOrDefaultAsync(s => s.Id == request.StaffId, ct) ?? throw AppException.NotFound("Staff member");
        var start = request.Start.UtcDateTime;
        var end = request.End.UtcDateTime;

        var clash = await db.Bookings.AnyAsync(b =>
            b.StaffMemberId == request.StaffId
            && b.Status == BookingStatus.Confirmed
            && b.StartUtc < end && b.BlockedUntilUtc > start, ct);
        if (clash)
        {
            throw AppException.Conflict("bookings_in_the_way", "There are confirmed bookings in that time. Move or cancel them first.");
        }

        var item = new TimeOff { StaffMemberId = staffMember.Id, StartUtc = start, EndUtc = end, Reason = request.Reason?.Trim() };
        db.TimeOff.Add(item);
        await db.SaveChangesAsync(ct);
        return TypedResults.Created($"/api/admin/time-off/{item.Id}",
            new TimeOffDto(item.Id, staffMember.Id, staffMember.Name, item.StartUtc, item.EndUtc, item.Reason));
    }
}
