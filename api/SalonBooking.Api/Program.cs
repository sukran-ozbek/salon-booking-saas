using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using FluentValidation;
using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using SalonBooking.Api.Data;
using SalonBooking.Api.Domain;
using SalonBooking.Api.Features.Admin;
using SalonBooking.Api.Features.Auth;
using SalonBooking.Api.Features.Availability;
using SalonBooking.Api.Features.Bookings;
using SalonBooking.Api.Features.Catalog;
using SalonBooking.Api.Infrastructure;
using SalonBooking.Api.Jobs;
using SalonBooking.Api.Notifications;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
var isTesting = builder.Environment.IsEnvironment("Testing");

// ── Options ────────────────────────────────────────────────────────────────
builder.Services.Configure<SalonOptions>(config.GetSection(SalonOptions.Section));
builder.Services.Configure<JwtOptions>(config.GetSection(JwtOptions.Section));
builder.Services.Configure<SmtpOptions>(config.GetSection(SmtpOptions.Section));
builder.Services.Configure<DemoOptions>(config.GetSection(DemoOptions.Section));

var jwt = config.GetSection(JwtOptions.Section).Get<JwtOptions>() ?? new JwtOptions();
if (jwt.SigningKey.Length < 32)
{
    throw new InvalidOperationException("Jwt:SigningKey must be at least 32 characters. Set it with the Jwt__SigningKey environment variable.");
}

// ── Database ───────────────────────────────────────────────────────────────
var connectionString = config.GetConnectionString("Default");
if (!isTesting)
{
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        throw new InvalidOperationException("ConnectionStrings:Default is missing. See the README for the local PostgreSQL setup.");
    }
    builder.Services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connectionString));
}

// ── Background jobs (Hangfire on PostgreSQL) ───────────────────────────────
if (!isTesting)
{
    builder.Services.AddHangfire(h => h
        .UseSimpleAssemblyNameTypeSerializer()
        .UseRecommendedSerializerSettings()
        .UsePostgreSqlStorage(o => o.UseNpgsqlConnection(connectionString)));
    builder.Services.AddHangfireServer();
    builder.Services.AddScoped<IJobScheduler, HangfireJobScheduler>();
}

// ── App services ───────────────────────────────────────────────────────────
builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddScoped<AvailabilityService>();
builder.Services.AddScoped<BookingService>();
builder.Services.AddScoped<BookingNotifier>();
builder.Services.AddScoped<NotificationJob>();
builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<DemoDataSeeder>();
builder.Services.AddScoped<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();
builder.Services.AddValidatorsFromAssemblyContaining<Program>();

var smtpConfigured = config.GetSection(SmtpOptions.Section).Get<SmtpOptions>()?.IsConfigured == true;
if (smtpConfigured)
{
    builder.Services.AddScoped<IEmailSender, SmtpEmailSender>();
}
else
{
    builder.Services.AddScoped<IEmailSender, LogOnlyEmailSender>();
}
builder.Services.AddScoped<ISmsSender, LogOnlySmsSender>();

builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<AppExceptionHandler>();

// ── Auth ───────────────────────────────────────────────────────────────────
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
            ValidateIssuerSigningKey = true,
            ClockSkew = TimeSpan.FromMinutes(1),
        };
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.Owner, p => p.RequireRole(nameof(UserRole.Owner)))
    .AddPolicy(Policies.AnyStaff, p => p.RequireRole(nameof(UserRole.Owner), nameof(UserRole.Staff)));

// ── Rate limits: the booking form and login are public ─────────────────────
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("booking", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = config.GetValue("RateLimits:BookingsPerHour", 20), Window = TimeSpan.FromHours(1) }));
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = config.GetValue("RateLimits:LoginsPerMinute", 10), Window = TimeSpan.FromMinutes(1) }));
});

// ── CORS for the Next.js front end ─────────────────────────────────────────
var allowedOrigins = config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? ["http://localhost:3000"];
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(allowedOrigins)
    .AllowAnyHeader()
    .AllowAnyMethod()));

// ── Swagger ────────────────────────────────────────────────────────────────
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    o.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Salon Booking API",
        Version = "v1",
        Description = "Online booking, staff calendars, reminders and a no-show report for hair and beauty salons.",
    });
    o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Paste the token from POST /api/auth/login.",
    });
    o.AddSecurityRequirement(doc => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", doc)] = [],
    });
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.UseSwagger();
app.UseSwaggerUI(o => o.DocumentTitle = "Salon Booking API");

if (!isTesting && app.Environment.IsDevelopment())
{
    // Local only: Hangfire's dashboard allows local requests by default.
    app.UseHangfireDashboard("/hangfire");
}

app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
app.MapGet("/health", () => TypedResults.Ok(new { status = "ok" })).WithTags("Health");

app.MapCatalogEndpoints();
app.MapAvailabilityEndpoints();
app.MapBookingEndpoints();
app.MapAuthEndpoints();
app.MapAdminEndpoints();

if (!isTesting)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (config.GetValue("Database:MigrateOnStartup", true))
    {
        await db.Database.MigrateAsync();
    }
    if (config.GetValue("Demo:Seed", true))
    {
        await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().SeedAsync();
    }
}

app.Run();

public partial class Program;
