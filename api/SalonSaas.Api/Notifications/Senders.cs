using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace SalonSaas.Api.Notifications;

public sealed record SendResult(bool Delivered, bool Simulated, string? Error = null);

public interface IEmailSender
{
    /// <param name="fromName">Shown as the sender, usually the business name. The address stays the platform's.</param>
    Task<SendResult> SendAsync(string to, string subject, string body, string? fromName = null, CancellationToken ct = default);
}

public interface ISmsSender
{
    Task<SendResult> SendAsync(string toPhone, string body, CancellationToken ct = default);
}

public class SmtpOptions
{
    public const string Section = "Smtp";
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public string? User { get; set; }
    public string? Password { get; set; }
    public string FromAddress { get; set; } = "bookings@example.com";
    public string FromName { get; set; } = "Salon Booking SaaS";
    public bool UseStartTls { get; set; } = true;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host);
}

/// <summary>Sends real email through any SMTP provider (Brevo, Resend, Mailgun, Gmail with an app password...).</summary>
public sealed class SmtpEmailSender(IOptions<SmtpOptions> options, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task<SendResult> SendAsync(string to, string subject, string body, string? fromName = null, CancellationToken ct = default)
    {
        var o = options.Value;
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(fromName ?? o.FromName, o.FromAddress));
        message.To.Add(MailboxAddress.Parse(to));
        message.Subject = subject;
        message.Body = new TextPart("plain") { Text = body };

        try
        {
            using var client = new SmtpClient();
            await client.ConnectAsync(o.Host!, o.Port, o.UseStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.Auto, ct);
            if (!string.IsNullOrEmpty(o.User))
            {
                await client.AuthenticateAsync(o.User, o.Password ?? "", ct);
            }
            await client.SendAsync(message, ct);
            await client.DisconnectAsync(true, ct);
            return new SendResult(true, false);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Email to {Recipient} failed", to);
            return new SendResult(false, false, ex.Message);
        }
    }
}

/// <summary>Demo mode: nothing leaves the server. The message is logged and shown in the admin "Messages" page.</summary>
public sealed class LogOnlyEmailSender(ILogger<LogOnlyEmailSender> logger) : IEmailSender
{
    public Task<SendResult> SendAsync(string to, string subject, string body, string? fromName = null, CancellationToken ct = default)
    {
        logger.LogInformation("[demo email] to {Recipient}: {Subject}", to, subject);
        return Task.FromResult(new SendResult(false, true));
    }
}

/// <summary>
/// SMS is behind an interface so a provider (Twilio, Vonage, Netgsm...) can be plugged in with one class.
/// The demo only logs the text.
/// </summary>
public sealed class LogOnlySmsSender(ILogger<LogOnlySmsSender> logger) : ISmsSender
{
    public Task<SendResult> SendAsync(string toPhone, string body, CancellationToken ct = default)
    {
        logger.LogInformation("[demo sms] to {Recipient}: {Body}", toPhone, body);
        return Task.FromResult(new SendResult(false, true));
    }
}
