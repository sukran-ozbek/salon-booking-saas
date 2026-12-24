using System.Text.RegularExpressions;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using SalonSaas.Api.Billing;
using SalonSaas.Api.Data;
using SalonSaas.Api.Domain;
using SalonSaas.Api.Features.Auth;
using SalonSaas.Api.Infrastructure;

namespace SalonSaas.Api.Features.Platform;

public sealed record SignupRequest(
    string BusinessName,
    string Slug,
    string OwnerName,
    string Email,
    string Password,
    string TimeZone = "Europe/London",
    string Currency = "GBP");

public sealed record SlugCheck(string Slug, bool Available, string? Reason);

public static partial class SlugRules
{
    /// <summary>Addresses the web app uses itself, so no business can take them.</summary>
    public static readonly IReadOnlySet<string> Reserved = new HashSet<string>
    {
        "admin", "api", "app", "billing", "book", "dashboard", "demo", "help", "login", "manage", "pricing",
        "s", "settings", "signup", "status", "support", "www",
    };

    public static readonly IReadOnlyList<string> Currencies = ["GBP", "EUR", "USD", "TRY"];

    [GeneratedRegex("^[a-z0-9](?:[a-z0-9-]{1,38}[a-z0-9])$")]
    public static partial Regex Pattern();

    public static string? Problem(string? slug)
    {
        if (string.IsNullOrWhiteSpace(slug)) return "Choose an address for your booking page.";
        if (!Pattern().IsMatch(slug)) return "Use 3 to 40 lowercase letters, numbers or hyphens, starting and ending with a letter or number.";
        if (slug.Contains("--", StringComparison.Ordinal)) return "Use single hyphens only.";
        if (Reserved.Contains(slug)) return "That address is reserved. Try another one.";
        return null;
    }

    /// <summary>"Lumen Hair & Beauty" becomes "lumen-hair-beauty".</summary>
    public static string Suggest(string businessName)
    {
        var lower = businessName.Trim().ToLowerInvariant();
        var dashed = NonSlug().Replace(lower, "-").Trim('-');
        return dashed.Length > 40 ? dashed[..40].Trim('-') : dashed;
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonSlug();

    public static bool IsTimeZone(string? id) => !string.IsNullOrWhiteSpace(id) && TimeZoneInfo.TryFindSystemTimeZoneById(id, out _);
}

public sealed class SignupRequestValidator : AbstractValidator<SignupRequest>
{
    public SignupRequestValidator()
    {
        RuleFor(x => x.BusinessName).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Slug).Must(s => SlugRules.Problem(s) is null).WithMessage(x => SlugRules.Problem(x.Slug)!);
        RuleFor(x => x.OwnerName).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(8).WithMessage("Use at least 8 characters.").MaximumLength(200);
        RuleFor(x => x.TimeZone).Must(SlugRules.IsTimeZone).WithMessage("Choose a time zone from the list.");
        RuleFor(x => x.Currency).Must(c => SlugRules.Currencies.Contains(c)).WithMessage("Choose GBP, EUR, USD or TRY.");
    }
}

/// <summary>A new business signs itself up: business, owner login and a free trial in one step, no card needed.</summary>
public sealed class SignupService(
    AppDbContext db,
    ITenantContext tenants,
    IPasswordHasher<AppUser> hasher,
    TokenService tokens,
    IOptions<BillingOptions> billing,
    IClock clock)
{
    public async Task<LoginResponse> SignUpAsync(SignupRequest request, CancellationToken ct)
    {
        var slug = request.Slug.Trim().ToLowerInvariant();
        var email = request.Email.Trim().ToLowerInvariant();

        if (await db.Tenants.AnyAsync(t => t.Slug == slug, ct))
        {
            throw AppException.Conflict("slug_taken", "That booking page address is taken. Try another one.");
        }
        if (await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == email, ct))
        {
            throw AppException.Conflict("email_taken", "There's already an account with that email. Sign in instead.");
        }

        var now = clock.UtcNow;
        var tenant = new Tenant
        {
            Slug = slug,
            Name = request.BusinessName.Trim(),
            TimeZone = request.TimeZone,
            Currency = request.Currency,
            CreatedAtUtc = now,
        };
        tenant.Subscription = new Subscription
        {
            TenantId = tenant.Id,
            PlanCode = Plans.TrialPlan,
            Status = SubscriptionStatus.Trialing,
            TrialEndsAtUtc = now.AddDays(billing.Value.TrialDays),
            UpdatedAtUtc = now,
        };
        db.Tenants.Add(tenant);
        tenants.Set(tenant);

        var owner = new AppUser { Email = email, DisplayName = request.OwnerName.Trim(), Role = UserRole.Owner };
        owner.PasswordHash = hasher.HashPassword(owner, request.Password);
        db.Users.Add(owner);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Two sign-ups raced for the same address or email; the unique index let one through.
            throw AppException.Conflict("taken", "That address or email was just taken. Try another one.");
        }

        return tokens.Issue(owner, tenant);
    }
}

public static class SignupEndpoints
{
    public static void MapSignupEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/signup").WithTags("Platform");

        group.MapPost("/", async (SignupRequest request, SignupService signup, CancellationToken ct) =>
                TypedResults.Created("/api/admin/business", await signup.SignUpAsync(request, ct)))
            .Validate<SignupRequest>()
            .RequireRateLimiting("signup")
            .WithSummary("Create a business with an owner login and a free trial. Returns a signed-in session.");

        group.MapGet("/slug", async (string slug, AppDbContext db, CancellationToken ct) =>
            {
                var clean = (slug ?? "").Trim().ToLowerInvariant();
                if (SlugRules.Problem(clean) is { } problem) return TypedResults.Ok(new SlugCheck(clean, false, problem));
                var taken = await db.Tenants.AnyAsync(t => t.Slug == clean, ct);
                return TypedResults.Ok(new SlugCheck(clean, !taken, taken ? "That address is taken." : null));
            })
            .RequireRateLimiting("signup-check")
            .WithSummary("Is a booking page address free?");
    }
}
