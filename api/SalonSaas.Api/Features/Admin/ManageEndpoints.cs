using System.Text.RegularExpressions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SalonSaas.Api.Billing;
using SalonSaas.Api.Data;
using SalonSaas.Api.Domain;
using SalonSaas.Api.Features.Auth;
using SalonSaas.Api.Features.Platform;
using SalonSaas.Api.Infrastructure;

namespace SalonSaas.Api.Features.Admin;

// ── Business settings ──────────────────────────────────────────────────────

public sealed record SetupChecklist(bool HasServices, bool HasStaff, bool HasWorkingHours, bool StaffOfferServices)
{
    public bool Done => HasServices && HasStaff && HasWorkingHours && StaffOfferServices;
}

public sealed record BusinessDto(
    Guid Id, string Slug, string Name, string? Tagline, string? Address, string? Phone, string Currency, string TimeZone,
    int SlotStepMinutes, int MinNoticeMinutes, int MaxDaysAhead, int ReminderHoursBefore, int FreeCancellationHours,
    SetupChecklist Setup);

public sealed record UpdateBusinessRequest(
    string Name, string? Tagline, string? Address, string? Phone, string Currency, string TimeZone,
    int SlotStepMinutes, int MinNoticeMinutes, int MaxDaysAhead, int ReminderHoursBefore, int FreeCancellationHours);

public sealed class UpdateBusinessRequestValidator : AbstractValidator<UpdateBusinessRequest>
{
    public UpdateBusinessRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Tagline).MaximumLength(200);
        RuleFor(x => x.Address).MaximumLength(200);
        RuleFor(x => x.Phone).MaximumLength(32);
        RuleFor(x => x.Currency).Must(c => SlugRules.Currencies.Contains(c)).WithMessage("Choose GBP, EUR, USD or TRY.");
        RuleFor(x => x.TimeZone).Must(SlugRules.IsTimeZone).WithMessage("Choose a time zone from the list.");
        RuleFor(x => x.SlotStepMinutes).Must(m => m is 5 or 10 or 15 or 20 or 30 or 60).WithMessage("Use 5, 10, 15, 20, 30 or 60 minutes.");
        RuleFor(x => x.MinNoticeMinutes).InclusiveBetween(0, 7 * 24 * 60);
        RuleFor(x => x.MaxDaysAhead).InclusiveBetween(1, 180);
        RuleFor(x => x.ReminderHoursBefore).InclusiveBetween(1, 72);
        RuleFor(x => x.FreeCancellationHours).InclusiveBetween(0, 72);
    }
}

// ── Services ───────────────────────────────────────────────────────────────

public sealed record AdminServiceDto(
    Guid Id, string Name, string Category, string? Description, int DurationMinutes, int BufferMinutes, decimal Price, bool IsActive, int SortOrder);

public sealed record ServiceRequest(
    string Name, string Category, string? Description, int DurationMinutes, int BufferMinutes, decimal Price, bool IsActive = true, int SortOrder = 0);

public sealed class ServiceRequestValidator : AbstractValidator<ServiceRequest>
{
    public ServiceRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Category).NotEmpty().MaximumLength(60);
        RuleFor(x => x.Description).MaximumLength(500);
        RuleFor(x => x.DurationMinutes).InclusiveBetween(5, 8 * 60).Must(m => m % 5 == 0).WithMessage("Use steps of 5 minutes.");
        RuleFor(x => x.BufferMinutes).InclusiveBetween(0, 120);
        RuleFor(x => x.Price).InclusiveBetween(0, 100_000);
        RuleFor(x => x.SortOrder).InclusiveBetween(0, 1000);
    }
}

// ── Staff ──────────────────────────────────────────────────────────────────

public sealed record HoursBlock(DayOfWeek DayOfWeek, string Start, string End);

public sealed record AdminStaffDto(
    Guid Id, string Name, string Title, string Color, bool IsActive, int SortOrder, IReadOnlyList<Guid> ServiceIds, IReadOnlyList<HoursBlock> WorkingHours);

public sealed record StaffRequest(
    string Name, string Title, string Color, bool IsActive, int SortOrder, IReadOnlyList<Guid> ServiceIds, IReadOnlyList<HoursBlock> WorkingHours);

public sealed partial class StaffRequestValidator : AbstractValidator<StaffRequest>
{
    public StaffRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Title).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Color).Must(c => c is not null && HexColor().IsMatch(c)).WithMessage("Use a colour like #2563eb.");
        RuleFor(x => x.ServiceIds).NotNull();
        RuleFor(x => x.WorkingHours).NotNull().Must(h => h is null || h.Count <= 21).WithMessage("At most 3 blocks a day.");
        RuleForEach(x => x.WorkingHours).ChildRules(block =>
        {
            block.RuleFor(b => b.DayOfWeek).IsInEnum();
            block.RuleFor(b => b.Start).Must(t => Clock24.TryParse(t, out _)).WithMessage("Use a time like 09:00.");
            block.RuleFor(b => b.End).Must(t => Clock24.TryParse(t, out _)).WithMessage("Use a time like 17:30.");
            block.RuleFor(b => b).Must(b => !Clock24.TryParse(b.Start, out var s) || !Clock24.TryParse(b.End, out var e) || e > s)
                .WithName("End").WithMessage("Each block must end after it starts.");
        });
        RuleFor(x => x.WorkingHours).Must(NoOverlaps).WithMessage("Two working blocks on the same day overlap.")
            .When(x => x.WorkingHours is not null);
    }

    private static bool NoOverlaps(IReadOnlyList<HoursBlock> blocks)
    {
        var parsed = blocks
            .Select(b => (b.DayOfWeek, Ok: Clock24.TryParse(b.Start, out var s) & Clock24.TryParse(b.End, out var e), s, e))
            .Where(b => b.Ok)
            .GroupBy(b => b.DayOfWeek);
        foreach (var day in parsed)
        {
            var ordered = day.OrderBy(b => b.s).ToList();
            for (var i = 1; i < ordered.Count; i++)
            {
                if (ordered[i].s < ordered[i - 1].e) return false;
            }
        }
        return true;
    }

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex HexColor();
}

/// <summary>Times in working hours are always "HH:mm", 24-hour, whatever the server's culture.</summary>
public static class Clock24
{
    public static bool TryParse(string? value, out TimeOnly time) =>
        TimeOnly.TryParseExact(value, "HH:mm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out time);

    public static TimeOnly Parse(string value) =>
        TryParse(value, out var time) ? time : throw new FormatException($"'{value}' is not a time like 09:00.");
}

/// <summary>Owner screens to set up the business: settings, services, staff and their weekly hours.</summary>
public static class ManageEndpoints
{
    public static void MapManageEndpoints(this IEndpointRouteBuilder app)
    {
        var owner = app.MapGroup("/api/admin").WithTags("Setup (owner)").RequireAuthorization(Policies.Owner);

        owner.MapGet("/business", async (ITenantContext tenants, AppDbContext db, CancellationToken ct) =>
                TypedResults.Ok(await ToBusinessDtoAsync(tenants.Current, db, ct)))
            .WithSummary("Business settings and what's left to set up.");

        owner.MapPut("/business", UpdateBusiness).Validate<UpdateBusinessRequest>().WithSummary("Change business settings and booking rules.");

        owner.MapGet("/services", async (AppDbContext db, CancellationToken ct) =>
                TypedResults.Ok(await db.Services.OrderBy(s => s.SortOrder).ThenBy(s => s.Name).Select(s => ToDto(s)).ToListAsync(ct)))
            .WithSummary("All services, including hidden ones.");

        owner.MapPost("/services", async (ServiceRequest request, AppDbContext db, CancellationToken ct) =>
            {
                var service = new Service { Name = "", Category = "" };
                Apply(service, request);
                db.Services.Add(service);
                await db.SaveChangesAsync(ct);
                return TypedResults.Created($"/api/admin/services/{service.Id}", ToDto(service));
            })
            .Validate<ServiceRequest>()
            .WithSummary("Add a service.");

        owner.MapPut("/services/{id:guid}", async (Guid id, ServiceRequest request, AppDbContext db, CancellationToken ct) =>
            {
                var service = await db.Services.FirstOrDefaultAsync(s => s.Id == id, ct) ?? throw AppException.NotFound("Service");
                Apply(service, request);
                await db.SaveChangesAsync(ct);
                return TypedResults.Ok(ToDto(service));
            })
            .Validate<ServiceRequest>()
            .WithSummary("Change a service. Hide it with isActive false; past bookings keep their price.");

        owner.MapGet("/staff", async (AppDbContext db, CancellationToken ct) => TypedResults.Ok(await LoadStaffAsync(db, ct)))
            .WithSummary("All staff with their services and weekly hours.");

        owner.MapPost("/staff", async (StaffRequest request, AppDbContext db, ITenantContext tenants, CancellationToken ct) =>
            {
                if (request.IsActive) await EnsureStaffLimitAsync(db, tenants.Current, ct);
                var member = new StaffMember { Name = "", Title = "" };
                db.Staff.Add(member);
                await ApplyAsync(member, request, db, ct);
                await db.SaveChangesAsync(ct);
                return TypedResults.Created($"/api/admin/staff/{member.Id}", (await LoadStaffAsync(db, ct)).Single(s => s.Id == member.Id));
            })
            .Validate<StaffRequest>()
            .WithSummary("Add a staff member. Counts against the plan's staff limit.");

        owner.MapPut("/staff/{id:guid}", async (Guid id, StaffRequest request, AppDbContext db, ITenantContext tenants, CancellationToken ct) =>
            {
                var member = await db.Staff.Include(s => s.StaffServices).Include(s => s.WorkingHours).FirstOrDefaultAsync(s => s.Id == id, ct)
                             ?? throw AppException.NotFound("Staff member");
                if (request.IsActive && !member.IsActive) await EnsureStaffLimitAsync(db, tenants.Current, ct);
                await ApplyAsync(member, request, db, ct);
                await db.SaveChangesAsync(ct);
                return TypedResults.Ok((await LoadStaffAsync(db, ct)).Single(s => s.Id == member.Id));
            })
            .Validate<StaffRequest>()
            .WithSummary("Change a staff member, their services and weekly hours. Existing bookings stay as they are.");
    }

    private static async Task<IResult> UpdateBusiness(UpdateBusinessRequest r, ITenantContext tenants, AppDbContext db, CancellationToken ct)
    {
        // The tenant in the context came from another query; load it tracked to save changes.
        var tenant = await db.Tenants.FirstAsync(t => t.Id == tenants.Current.Id, ct);
        tenant.Name = r.Name.Trim();
        tenant.Tagline = Clean(r.Tagline);
        tenant.Address = Clean(r.Address);
        tenant.Phone = Clean(r.Phone);
        tenant.Currency = r.Currency;
        tenant.TimeZone = r.TimeZone;
        tenant.SlotStepMinutes = r.SlotStepMinutes;
        tenant.MinNoticeMinutes = r.MinNoticeMinutes;
        tenant.MaxDaysAhead = r.MaxDaysAhead;
        tenant.ReminderHoursBefore = r.ReminderHoursBefore;
        tenant.FreeCancellationHours = r.FreeCancellationHours;
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(await ToBusinessDtoAsync(tenant, db, ct));
    }

    private static async Task<BusinessDto> ToBusinessDtoAsync(Tenant t, AppDbContext db, CancellationToken ct)
    {
        var setup = new SetupChecklist(
            await db.Services.AnyAsync(s => s.IsActive, ct),
            await db.Staff.AnyAsync(s => s.IsActive, ct),
            await db.WorkingHours.AnyAsync(ct),
            await db.StaffServices.AnyAsync(ct));
        return new BusinessDto(t.Id, t.Slug, t.Name, t.Tagline, t.Address, t.Phone, t.Currency, t.TimeZone,
            t.SlotStepMinutes, t.MinNoticeMinutes, t.MaxDaysAhead, t.ReminderHoursBefore, t.FreeCancellationHours, setup);
    }

    private static async Task EnsureStaffLimitAsync(AppDbContext db, Tenant tenant, CancellationToken ct)
    {
        var plan = Plans.Get(tenant.Subscription!.PlanCode);
        var active = await db.Staff.CountAsync(s => s.IsActive, ct);
        if (!SubscriptionPolicy.CanAddStaff(plan, active))
        {
            throw new AppException(StatusCodes.Status402PaymentRequired, "plan_limit",
                $"The {plan.Name} plan includes {plan.MaxStaff} staff calendar{(plan.MaxStaff == 1 ? "" : "s")}. Upgrade to add more.");
        }
    }

    private static async Task ApplyAsync(StaffMember member, StaffRequest r, AppDbContext db, CancellationToken ct)
    {
        member.Name = r.Name.Trim();
        member.Title = r.Title.Trim();
        member.Color = r.Color.ToLowerInvariant();
        member.IsActive = r.IsActive;
        member.SortOrder = r.SortOrder;

        // Only services of this business can be linked: the tenant filter hides everyone else's.
        var wanted = r.ServiceIds.Distinct().ToList();
        var known = await db.Services.Where(s => wanted.Contains(s.Id)).Select(s => s.Id).ToListAsync(ct);
        if (known.Count != wanted.Count) throw AppException.BadRequest("unknown_service", "One of the chosen services doesn't exist.");

        member.StaffServices.RemoveAll(ss => !known.Contains(ss.ServiceId));
        foreach (var serviceId in known.Where(id => member.StaffServices.All(ss => ss.ServiceId != id)))
        {
            member.StaffServices.Add(new StaffService { StaffMemberId = member.Id, ServiceId = serviceId });
        }

        db.WorkingHours.RemoveRange(member.WorkingHours);
        member.WorkingHours.Clear();
        foreach (var block in r.WorkingHours.OrderBy(b => b.DayOfWeek).ThenBy(b => b.Start, StringComparer.Ordinal))
        {
            member.WorkingHours.Add(new WorkingHours
            {
                StaffMemberId = member.Id,
                DayOfWeek = block.DayOfWeek,
                Start = Clock24.Parse(block.Start),
                End = Clock24.Parse(block.End),
            });
        }
    }

    private static Task<List<AdminStaffDto>> LoadStaffAsync(AppDbContext db, CancellationToken ct) =>
        db.Staff
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Name)
            .Select(s => new AdminStaffDto(
                s.Id, s.Name, s.Title, s.Color, s.IsActive, s.SortOrder,
                s.StaffServices.Select(ss => ss.ServiceId).ToList(),
                s.WorkingHours.OrderBy(w => w.DayOfWeek).ThenBy(w => w.Start)
                    .Select(w => new HoursBlock(w.DayOfWeek, w.Start.ToString("HH:mm"), w.End.ToString("HH:mm"))).ToList()))
            .ToListAsync(ct);

    private static void Apply(Service s, ServiceRequest r)
    {
        s.Name = r.Name.Trim();
        s.Category = r.Category.Trim();
        s.Description = Clean(r.Description);
        s.DurationMinutes = r.DurationMinutes;
        s.BufferMinutes = r.BufferMinutes;
        s.Price = r.Price;
        s.IsActive = r.IsActive;
        s.SortOrder = r.SortOrder;
    }

    private static AdminServiceDto ToDto(Service s) =>
        new(s.Id, s.Name, s.Category, s.Description, s.DurationMinutes, s.BufferMinutes, s.Price, s.IsActive, s.SortOrder);

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
