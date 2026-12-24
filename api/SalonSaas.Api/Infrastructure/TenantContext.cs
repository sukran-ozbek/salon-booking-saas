using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SalonSaas.Api.Data;
using SalonSaas.Api.Domain;

namespace SalonSaas.Api.Infrastructure;

/// <summary>
/// The business the current request (or background job) works for. Set once per request, from the URL slug on
/// public pages or from the signed-in user's token in the admin panel. The DbContext reads it to filter every query.
/// </summary>
public interface ITenantContext
{
    Guid? TenantId { get; }
    Tenant? Tenant { get; }

    /// <summary>The current business. Throws when nothing set it, which would be a bug, not a user error.</summary>
    Tenant Current { get; }

    void Set(Tenant tenant);
}

public sealed class TenantContext : ITenantContext
{
    public Guid? TenantId => Tenant?.Id;
    public Tenant? Tenant { get; private set; }

    public Tenant Current => Tenant ?? throw new InvalidOperationException("No business is selected for this request.");

    public void Set(Tenant tenant)
    {
        if (Tenant is not null && Tenant.Id != tenant.Id)
        {
            throw new InvalidOperationException("The business for this request is already set and can't change.");
        }
        Tenant = tenant;
    }
}

public static class TenantClaims
{
    public const string TenantIdClaim = "tenant_id";

    public static Guid? TenantId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(TenantIdClaim), out var id) ? id : null;
}

/// <summary>For signed-in users: picks the business from the token's tenant_id claim.</summary>
public sealed class TenantFromTokenMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, ITenantContext tenants, AppDbContext db)
    {
        // Only the admin side works from the token. Public pages take the business from their URL instead,
        // so a signed-in owner looking at another business's booking page never mixes the two.
        var adminPath = context.Request.Path.StartsWithSegments("/api/admin") || context.Request.Path.StartsWithSegments("/api/auth");
        if (adminPath && context.User.Identity?.IsAuthenticated == true && context.User.TenantId() is { } tenantId)
        {
            var tenant = await db.Tenants.Include(t => t.Subscription).FirstOrDefaultAsync(t => t.Id == tenantId, context.RequestAborted);
            if (tenant is null)
            {
                // The business was deleted after the token was issued.
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }
            tenants.Set(tenant);
        }

        await next(context);
    }
}

/// <summary>For public booking pages under /api/t/{slug}: picks the business from the URL.</summary>
public sealed class TenantFromSlugFilter(ITenantContext tenants, AppDbContext db) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var slug = (context.HttpContext.GetRouteValue("slug") as string ?? "").Trim().ToLowerInvariant();
        var tenant = await db.Tenants.Include(t => t.Subscription)
            .FirstOrDefaultAsync(t => t.Slug == slug, context.HttpContext.RequestAborted);
        if (tenant is null)
        {
            return TypedResults.Problem(title: "We couldn't find that business.", statusCode: 404, type: "business_not_found");
        }

        tenants.Set(tenant);
        return await next(context);
    }
}
