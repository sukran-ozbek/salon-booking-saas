using System.Globalization;
using SalonSaas.Api.Domain;

namespace SalonSaas.Api.Notifications;

public sealed record BookingMessageData(
    string SalonName,
    string SalonPhone,
    string CustomerName,
    string ServiceName,
    string StaffName,
    DateTime LocalStart,
    decimal Price,
    string Currency,
    string ManageUrl,
    int FreeCancellationHours);

public sealed record MessageText(string Subject, string EmailBody, string SmsBody);

/// <summary>Plain-text message templates. Kept short so the SMS version fits in one or two messages.</summary>
public static class NotificationTemplates
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-GB");

    public static MessageText Build(NotificationKind kind, BookingMessageData d) => kind switch
    {
        NotificationKind.Confirmation => Confirmation(d),
        NotificationKind.Reminder => Reminder(d),
        NotificationKind.Cancellation => Cancellation(d),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static string FormatWhen(DateTime local) =>
        local.ToString("dddd d MMMM 'at' HH:mm", Culture);

    public static string FormatPrice(decimal price, string currency)
    {
        var symbol = currency switch
        {
            "GBP" => "£",
            "EUR" => "€",
            "USD" => "$",
            "TRY" => "₺",
            _ => currency + " ",
        };
        return symbol + price.ToString("0.00", CultureInfo.InvariantCulture);
    }

    private static MessageText Confirmation(BookingMessageData d)
    {
        var when = FormatWhen(d.LocalStart);
        var body = $"""
            Hi {FirstName(d.CustomerName)},

            Your booking at {d.SalonName} is confirmed.

            {d.ServiceName} with {d.StaffName}
            {when}
            Price: {FormatPrice(d.Price, d.Currency)}

            Need to change plans? You can cancel free of charge up to {d.FreeCancellationHours} hours before:
            {d.ManageUrl}

            See you soon,
            {d.SalonName}
            """;
        var sms = $"{d.SalonName}: {d.ServiceName} with {d.StaffName} on {when} is confirmed. Manage: {d.ManageUrl}";
        return new MessageText($"Booking confirmed: {d.ServiceName}, {when}", body, sms);
    }

    private static MessageText Reminder(BookingMessageData d)
    {
        var when = FormatWhen(d.LocalStart);
        var body = $"""
            Hi {FirstName(d.CustomerName)},

            A friendly reminder of your appointment at {d.SalonName}:

            {d.ServiceName} with {d.StaffName}
            {when}

            If you can't make it, please cancel so someone else can have the slot:
            {d.ManageUrl}
            {(string.IsNullOrWhiteSpace(d.SalonPhone) ? "" : $"\nQuestions? Call us on {d.SalonPhone}.")}
            """;
        var sms = $"Reminder from {d.SalonName}: {d.ServiceName} {when}. Can't make it? {d.ManageUrl}";
        return new MessageText($"Reminder: {d.ServiceName}, {when}", body, sms);
    }

    private static MessageText Cancellation(BookingMessageData d)
    {
        var when = FormatWhen(d.LocalStart);
        var body = $"""
            Hi {FirstName(d.CustomerName)},

            Your booking for {d.ServiceName} on {when} has been cancelled.

            We'd love to see you another time.
            {d.SalonName}
            """;
        var sms = $"{d.SalonName}: your {d.ServiceName} on {when} is cancelled.";
        return new MessageText($"Booking cancelled: {d.ServiceName}, {when}", body, sms);
    }

    private static string FirstName(string name)
    {
        var trimmed = name.Trim();
        var space = trimmed.IndexOf(' ');
        return space > 0 ? trimmed[..space] : trimmed;
    }
}
