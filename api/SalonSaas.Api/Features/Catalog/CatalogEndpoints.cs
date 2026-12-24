using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SalonSaas.Api.Data;
using SalonSaas.Api.Billing;
using SalonSaas.Api.Domain;
using SalonSaas.Api.Infrastructure;

namespace SalonSaas.Api.Features.Catalog;

public sealed record SalonInfo(
    string Slug,
    string Name,
    string? Tagline,
    string? Address,
    string? Phone,
    string Currency,
    string TimeZone,
    int MaxDaysAhead,
    int FreeCancellationHours,
    bool AcceptingBookings,
    bool SmsReminders);

public sealed record ServiceDto(Guid Id, string Name, string Category, string? Description, int DurationMinutes, decimal Price);

public sealed record StaffDto(Guid Id, string Name, string Title, string Color, IReadOnlyList<Guid> ServiceIds);

public static class CatalogEndpoints
{
    public static void MapCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        // Public booking pages: the business comes from the address, for example /api/t/lumen/services.
        var group = app.MapGroup("/api/t/{slug}").WithTags("Booking page").AddEndpointFilter<TenantFromSlugFilter>();

        group.MapGet("/", (ITenantContext tenants, IClock clock, IOptions<BillingOptions> billing) =>
        {
            var s = tenants.Current;
            var subscription = s.Subscription!;
            var access = SubscriptionPolicy.Evaluate(subscription, clock.UtcNow, billing.Value.PastDueGraceDays);
            return TypedResults.Ok(new SalonInfo(
                s.Slug, s.Name, s.Tagline, s.Address, s.Phone, s.Currency, s.TimeZone, s.MaxDaysAhead, s.FreeCancellationHours,
                access.CanTakeBookings, Plans.Get(subscription.PlanCode).SmsReminders));
        }).WithSummary("Business name, contact details, booking rules, and whether online booking is open.");

        group.MapGet("/services", async (AppDbContext db, CancellationToken ct) =>
            TypedResults.Ok(await db.Services
                .Where(s => s.IsActive)
                .OrderBy(s => s.SortOrder).ThenBy(s => s.Name)
                .Select(s => new ServiceDto(s.Id, s.Name, s.Category, s.Description, s.DurationMinutes, s.Price))
                .ToListAsync(ct)))
            .WithSummary("Bookable services.");

        group.MapGet("/staff", async (Guid? serviceId, AppDbContext db, CancellationToken ct) =>
        {
            var query = db.Staff.Where(s => s.IsActive);
            if (serviceId is { } id)
            {
                query = query.Where(s => s.StaffServices.Any(ss => ss.ServiceId == id));
            }

            var staff = await query
                .OrderBy(s => s.SortOrder).ThenBy(s => s.Name)
                .Select(s => new StaffDto(s.Id, s.Name, s.Title, s.Color, s.StaffServices.Select(ss => ss.ServiceId).ToList()))
                .ToListAsync(ct);
            return TypedResults.Ok(staff);
        }).WithSummary("Staff, optionally only those who offer a service.");
    }
}
