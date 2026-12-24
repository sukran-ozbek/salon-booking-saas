using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SalonSaas.Api.Data;
using SalonSaas.Api.Domain;
using SalonSaas.Api.Features.Availability;
using SalonSaas.Api.Infrastructure;

namespace SalonSaas.Api.Notifications;

/// <summary>Builds and sends booking messages, and records every attempt in the notification log.</summary>
public sealed class BookingNotifier(
    AppDbContext db,
    IEmailSender email,
    ISmsSender sms,
    ITenantContext tenants,
    IOptions<PlatformOptions> platform,
    IClock clock)
{
    public async Task SendAsync(Guid bookingId, NotificationKind kind, CancellationToken ct = default)
    {
        var booking = await db.Bookings
            .Include(b => b.Customer)
            .Include(b => b.Service)
            .Include(b => b.StaffMember)
            .FirstOrDefaultAsync(b => b.Id == bookingId, ct);
        if (booking is null) return;

        if (kind == NotificationKind.Reminder)
        {
            // The job may run after the booking changed: stay quiet if it was cancelled, already reminded or already started.
            if (booking.Status != BookingStatus.Confirmed || booking.ReminderSentAtUtc is not null || booking.StartUtc <= clock.UtcNow)
            {
                return;
            }
        }

        var salon = tenants.Current;
        var data = new BookingMessageData(
            salon.Name,
            salon.Phone ?? "",
            booking.Customer.Name,
            booking.Service.Name,
            booking.StaffMember.Name,
            AvailabilityCalculator.ToLocal(booking.StartUtc, salon.GetTimeZone()),
            booking.Price,
            salon.Currency,
            $"{platform.Value.PublicSiteUrl.TrimEnd('/')}/s/{salon.Slug}/manage/{booking.ManageToken}",
            salon.FreeCancellationHours);
        var text = NotificationTemplates.Build(kind, data);

        var sendEmail = booking.ReminderChannel is ReminderChannel.Email or ReminderChannel.Both
                        || kind != NotificationKind.Reminder;
        var sendSms = booking.ReminderChannel is ReminderChannel.Sms or ReminderChannel.Both
                      && !string.IsNullOrWhiteSpace(booking.Customer.Phone);

        if (sendEmail)
        {
            var result = await email.SendAsync(booking.Customer.Email, text.Subject, text.EmailBody, salon.Name, ct);
            Log(booking.Id, kind, "email", booking.Customer.Email, text.Subject, text.EmailBody, result);
        }

        if (sendSms)
        {
            var result = await sms.SendAsync(booking.Customer.Phone!, text.SmsBody, ct);
            Log(booking.Id, kind, "sms", booking.Customer.Phone!, text.Subject, text.SmsBody, result);
        }

        if (kind == NotificationKind.Reminder)
        {
            booking.ReminderSentAtUtc = clock.UtcNow;
        }

        await db.SaveChangesAsync(ct);
    }

    private void Log(Guid bookingId, NotificationKind kind, string channel, string recipient, string subject, string body, SendResult result)
    {
        db.Notifications.Add(new NotificationLog
        {
            BookingId = bookingId,
            Kind = kind,
            Channel = channel,
            Recipient = recipient,
            Subject = subject,
            Body = body,
            Delivered = result.Delivered,
            Simulated = result.Simulated,
            Error = result.Error,
            CreatedAtUtc = clock.UtcNow,
        });
    }
}
