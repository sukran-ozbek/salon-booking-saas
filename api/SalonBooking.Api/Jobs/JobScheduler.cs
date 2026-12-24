using Hangfire;
using SalonBooking.Api.Domain;
using SalonBooking.Api.Notifications;

namespace SalonBooking.Api.Jobs;

/// <summary>Background work the booking flow needs. Hangfire in the app, a fake in tests.</summary>
public interface IJobScheduler
{
    void EnqueueNotification(Guid bookingId, NotificationKind kind);
    string? ScheduleReminder(Guid bookingId, DateTime runAtUtc);
    void Delete(string jobId);
}

public sealed class HangfireJobScheduler(IBackgroundJobClient client) : IJobScheduler
{
    public void EnqueueNotification(Guid bookingId, NotificationKind kind) =>
        client.Enqueue<NotificationJob>(j => j.RunAsync(bookingId, kind, CancellationToken.None));

    public string? ScheduleReminder(Guid bookingId, DateTime runAtUtc) =>
        client.Schedule<NotificationJob>(
            j => j.RunAsync(bookingId, NotificationKind.Reminder, CancellationToken.None),
            new DateTimeOffset(DateTime.SpecifyKind(runAtUtc, DateTimeKind.Utc)));

    public void Delete(string jobId) => client.Delete(jobId);
}

/// <summary>The Hangfire job. Retries automatically if sending throws.</summary>
public sealed class NotificationJob(BookingNotifier notifier)
{
    [AutomaticRetry(Attempts = 3)]
    public Task RunAsync(Guid bookingId, NotificationKind kind, CancellationToken ct) =>
        notifier.SendAsync(bookingId, kind, ct);
}
