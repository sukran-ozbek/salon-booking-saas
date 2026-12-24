using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SalonBooking.Api.Data;
using SalonBooking.Api.Domain;
using SalonBooking.Api.Features.Auth;
using SalonBooking.Api.Infrastructure;
using SalonBooking.Api.Jobs;

namespace SalonBooking.Tests.Integration;

public sealed class FixedClock(DateTime utcNow) : IClock
{
    public DateTime UtcNow { get; set; } = utcNow;
}

public sealed class FakeJobScheduler : IJobScheduler
{
    public List<(Guid BookingId, NotificationKind Kind)> Enqueued { get; } = [];
    public List<(string JobId, Guid BookingId, DateTime RunAtUtc)> Scheduled { get; } = [];
    public List<string> Deleted { get; } = [];

    public void EnqueueNotification(Guid bookingId, NotificationKind kind) => Enqueued.Add((bookingId, kind));

    public string? ScheduleReminder(Guid bookingId, DateTime runAtUtc)
    {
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

        builder.ConfigureServices(services =>
        {
            services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(_database));
            services.RemoveAll<IClock>();
            services.AddSingleton<IClock>(Clock);
            services.AddSingleton<IJobScheduler>(Jobs);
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

    public T WithDb<T>(Func<AppDbContext, T> query)
    {
        using var scope = Services.CreateScope();
        return query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
