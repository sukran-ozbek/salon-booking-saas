using SalonSaas.Api.Infrastructure;

namespace SalonSaas.Api.Features.Bookings;

public static class BookingEndpoints
{
    public static void MapBookingEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/t/{slug}/bookings").WithTags("Booking page").AddEndpointFilter<TenantFromSlugFilter>();

        group.MapPost("/", async (CreateBookingRequest request, BookingService bookings, CancellationToken ct) =>
            {
                var result = await bookings.CreateAsync(request, ct);
                return TypedResults.Created($"bookings/manage/{result.ManageToken}", result);
            })
            .Validate<CreateBookingRequest>()
            .RequireRateLimiting("booking")
            .WithSummary("Book a free slot. Returns a secret token for the customer's manage link.");

        group.MapGet("/manage/{token}", async (string token, BookingService bookings, CancellationToken ct) =>
                TypedResults.Ok(await bookings.GetByTokenAsync(token, ct)))
            .WithSummary("Booking details for the customer's manage page.");

        group.MapPost("/manage/{token}/cancel", async (string token, BookingService bookings, CancellationToken ct) =>
                TypedResults.Ok(await bookings.CancelByCustomerAsync(token, ct)))
            .RequireRateLimiting("booking")
            .WithSummary("Customer cancels their own booking, if it's not too late.");
    }
}
