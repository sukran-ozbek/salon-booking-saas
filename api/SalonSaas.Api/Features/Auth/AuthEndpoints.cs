using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SalonSaas.Api.Data;
using SalonSaas.Api.Domain;
using SalonSaas.Api.Infrastructure;

namespace SalonSaas.Api.Features.Auth;

public class JwtOptions
{
    public const string Section = "Jwt";
    public string Issuer { get; set; } = "salon-saas";
    public string Audience { get; set; } = "salon-saas-admin";

    /// <summary>At least 32 characters. Set it from an environment variable in production.</summary>
    public string SigningKey { get; set; } = "";

    public int ExpiresMinutes { get; set; } = 480;
}

public static class AppClaims
{
    public const string StaffId = "staff_id";
}

public static class Policies
{
    public const string Owner = "owner";
    public const string AnyStaff = "any_staff";
}

public sealed record LoginRequest(string Email, string Password);

public sealed record LoginResponse(string Token, DateTime ExpiresAtUtc, UserInfo User, BusinessRef Business);

public sealed record BusinessRef(Guid Id, string Slug, string Name);

public sealed record UserInfo(Guid Id, string Email, string DisplayName, string Role, Guid? StaffMemberId);

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(200);
    }
}

/// <summary>Uses the real clock on purpose: token lifetimes are checked against real time by the JWT middleware.</summary>
public sealed class TokenService(IOptions<JwtOptions> options)
{
    public LoginResponse Issue(AppUser user, Tenant tenant)
    {
        if (user.TenantId != tenant.Id) throw new InvalidOperationException("The user doesn't belong to this business.");

        var o = options.Value;
        var now = DateTime.UtcNow;
        var expires = now.AddMinutes(o.ExpiresMinutes);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(ClaimTypes.Name, user.DisplayName),
            new(ClaimTypes.Role, user.Role.ToString()),
            new(TenantClaims.TenantIdClaim, tenant.Id.ToString()),
        };
        if (user.StaffMemberId is { } staffId)
        {
            claims.Add(new Claim(AppClaims.StaffId, staffId.ToString()));
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(o.SigningKey));
        var token = new JwtSecurityToken(
            o.Issuer,
            o.Audience,
            claims,
            notBefore: now,
            expires: expires,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return new LoginResponse(new JwtSecurityTokenHandler().WriteToken(token), expires, ToInfo(user), new BusinessRef(tenant.Id, tenant.Slug, tenant.Name));
    }

    public static UserInfo ToInfo(AppUser u) => new(u.Id, u.Email, u.DisplayName, u.Role.ToString(), u.StaffMemberId);
}

public static class CurrentUser
{
    public static bool IsOwner(this ClaimsPrincipal user) => user.IsInRole(nameof(UserRole.Owner));

    public static string Email(this ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.Email) ?? user.FindFirstValue(JwtRegisteredClaimNames.Email) ?? "";

    /// <summary>The staff member a staff login is tied to. Null for owners.</summary>
    public static Guid? StaffId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(AppClaims.StaffId), out var id) ? id : null;
}

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").WithTags("Auth");

        group.MapPost("/login", Login)
            .Validate<LoginRequest>()
            .RequireRateLimiting("login")
            .WithSummary("Sign in to the admin panel and get a JWT that carries the business id.");

        group.MapGet("/me", Me)
            .RequireAuthorization(Policies.AnyStaff)
            .WithSummary("The signed-in user.");
    }

    private static async Task<IResult> Login(
        LoginRequest request,
        AppDbContext db,
        TokenService tokens,
        IPasswordHasher<AppUser> hasher,
        CancellationToken ct)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        // Sign-in happens before any business is known, so this one query looks across businesses. Emails are unique.
        var user = await db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Email == email, ct);

        // Same message for "no such user" and "wrong password", so the form doesn't reveal which emails exist.
        if (user is null || hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password) == PasswordVerificationResult.Failed)
        {
            return TypedResults.Problem(title: "Email or password is incorrect.", statusCode: 401, type: "invalid_credentials");
        }

        var tenant = await db.Tenants.FirstAsync(t => t.Id == user.TenantId, ct);
        return TypedResults.Ok(tokens.Issue(user, tenant));
    }

    private static async Task<IResult> Me(ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
    {
        var id = Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue(JwtRegisteredClaimNames.Sub)!);
        // The tenant filter applies here: a token can only ever read users of its own business.
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        return user is null ? TypedResults.NotFound() : TypedResults.Ok(TokenService.ToInfo(user));
    }
}
