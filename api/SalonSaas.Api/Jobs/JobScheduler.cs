using Hangfire;
using Microsoft.EntityFrameworkCore;
using SalonSaas.Api.Data;
using SalonSaas.Api.Infrastructure;
using SalonSaas.Api.Domain;
using SalonSaas.Api.Notifications;

namespace SalonSaas.Api.Jobs;

/// <summary>Background work the booking flow needs. Hangfire in the app, a fake in tests.</summary>
public interface IJobScheduler
{
    void EnqueueNotification(Guid tenantId, Guid bookingId, NotificationKind kind);
    string? ScheduleReminder(Guid tenantId, Guid bookingId, DateTime runAtUtc);
    void Delete(string jobId);
}

public sealed class HangfireJobScheduler(IBackgroundJobClient client) : IJobScheduler
{
    public void EnqueueNotification(Guid tenantId, Guid bookingId, NotificationKind kind) =>
        client.Enqueue<NotificationJob>(j => j.RunAsync(tenantId, bookingId, kind, CancellationToken.None));

    public string? ScheduleReminder(Guid tenantId, Guid bookingId, DateTime runAtUtc) =>
        client.Schedule<NotificationJob>(
            j => j.RunAsync(tenantId, bookingId, NotificationKind.Reminder, CancellationToken.None),
            new DateTimeOffset(DateTime.SpecifyKind(runAtUtc, DateTimeKind.Utc)));

    public void Delete(string jobId) => client.Delete(jobId);
}

/// <summary>
/// The Hangfire job. A job runs outside any web request, so it carries the business id and selects that business
/// before touching data; the same tenant filter then applies as in the API. Retries automatically if sending throws.
/// </summary>
public sealed class NotificationJob(BookingNotifier notifier, ITenantContext tenants, AppDbContext db)
{
    [AutomaticRetry(Attempts = 3)]
    public async Task RunAsync(Guid tenantId, Guid bookingId, NotificationKind kind, CancellationToken ct)
    {
        var tenant = await db.Tenants.Include(t => t.Subscription).FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        if (tenant is null) return; // The business was deleted after the job was queued.
        tenants.Set(tenant);
        await notifier.SendAsync(bookingId, kind, ct);
    }
}
