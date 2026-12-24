using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SalonSaas.Api.Billing;
using SalonSaas.Api.Data;
using SalonSaas.Api.Domain;
using SalonSaas.Api.Features.Auth;
using SalonSaas.Api.Infrastructure;
using SalonSaas.Api.Jobs;

namespace SalonSaas.Tests.Integration;

public sealed class FixedClock(DateTime utcNow) : IClock
{
    public DateTime UtcNow { get; set; } = utcNow;
}

public sealed class FakeJobScheduler : IJobScheduler
{
    public List<(Guid BookingId, NotificationKind Kind)> Enqueued { get; } = [];
    public List<(string JobId, Guid BookingId, DateTime RunAtUtc)> Scheduled { get; } = [];
    public List<Guid> TenantIds { get; } = [];
    public List<string> Deleted { get; } = [];

    public void EnqueueNotification(Guid tenantId, Guid bookingId, NotificationKind kind)
    {
        TenantIds.Add(tenantId);
        Enqueued.Add((bookingId, kind));
    }

    public string? ScheduleReminder(Guid tenantId, Guid bookingId, DateTime runAtUtc)
    {
        TenantIds.Add(tenantId);
        var id = $"job-{Scheduled.Count + 1}";
        Scheduled.Add((id, bookingId, runAtUtc));
        return id;
    }

    public void Delete(string jobId) => Deleted.Add(jobId);
}

/// <summary>Runs the real API in memory with an in-memory database, a frozen clock and fake background jobs.</summary>
public sealed class SalonApiFactory : WebApplicationFactory<Program>
{
    /// <summary>Monday 1 March 2027, 09:00 in London (UTC in winter).</summary>
    public static readonly DateTime Now = new(2027, 3, 1, 9, 0, 0, DateTimeKind.Utc);

    private readonly string _database = Guid.NewGuid().ToString();

    public const string WebhookSecretValue = "whsec_test_secret_for_integration_tests";

    public FixedClock Clock { get; } = new(Now);
    public FakeJobScheduler Jobs { get; } = new();

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Jwt:SigningKey", "test-signing-key-that-is-long-enough-0123456789");
        builder.UseSetting("RateLimits:BookingsPerHour", "1000");
        builder.UseSetting("RateLimits:LoginsPerMinute", "1000");
        builder.UseSetting("RateLimits:SignupsPerHour", "1000");
        builder.UseSetting("RateLimits:SlugChecksPerMinute", "1000");

        builder.ConfigureServices(services =>
        {
            services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(_database));
            services.RemoveAll<IClock>();
            services.AddSingleton<IClock>(Clock);
            services.AddSingleton<IJobScheduler>(Jobs);
            services.AddSingleton(new WebhookSecret(WebhookSecretValue));
        });
    }

    public static async Task<SalonApiFactory> CreateSeededAsync()
    {
        var factory = new SalonApiFactory();
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().SeedAsync();
        return factory;
    }

    public async Task<HttpClient> SignedInClientAsync(string email)
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password = "demo1234" });
        response.EnsureSuccessStatusCode();
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>(Json);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        return client;
    }

    /// <summary>Runs a query as one business, the way a request for that business would.</summary>
    public T WithDb<T>(Func<AppDbContext, T> query, string slug = "lumen")
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenant = db.Tenants.Include(t => t.Subscription).Single(t => t.Slug == slug);
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(tenant);
        return query(db);
    }

    /// <summary>Changes a business's subscription directly, to put it into a state a test needs.</summary>
    public void UpdateSubscription(string slug, Action<Subscription> change)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var subscription = db.Subscriptions.Single(s => s.Tenant.Slug == slug);
        change(subscription);
        db.SaveChanges();
    }

    public async Task<HttpClient> SignedInClientAsync(string email, string password)
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>(Json);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        return client;
    }
}
