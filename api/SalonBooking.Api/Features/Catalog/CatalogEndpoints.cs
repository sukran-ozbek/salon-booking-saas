using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SalonBooking.Api.Data;
using SalonBooking.Api.Domain;

namespace SalonBooking.Api.Features.Catalog;

public sealed record SalonInfo(
    string Name,
    string Tagline,
    string Address,
    string Phone,
    string Currency,
    string TimeZone,
    int MaxDaysAhead,
    int FreeCancellationHours);

public sealed record ServiceDto(Guid Id, string Name, string Category, string? Description, int DurationMinutes, decimal Price);

public sealed record StaffDto(Guid Id, string Name, string Title, string Color, IReadOnlyList<Guid> ServiceIds);

public static class CatalogEndpoints
{
    public static void MapCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api").WithTags("Salon");

        group.MapGet("/salon", (IOptions<SalonOptions> o) =>
        {
            var s = o.Value;
            return TypedResults.Ok(new SalonInfo(s.Name, s.Tagline, s.Address, s.Phone, s.Currency, s.TimeZone, s.MaxDaysAhead, s.FreeCancellationHours));
        }).WithSummary("Salon name, contact details and booking rules.");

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
