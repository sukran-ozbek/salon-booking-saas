using System.Text.RegularExpressions;
using FluentValidation;
using SalonBooking.Api.Domain;

namespace SalonBooking.Api.Features.Bookings;

public sealed record CustomerInput(string Name, string Email, string? Phone);

public sealed record CreateBookingRequest(
    Guid ServiceId,
    Guid? StaffId,
    DateTimeOffset Start,
    CustomerInput Customer,
    ReminderChannel ReminderChannel = ReminderChannel.Email,
    string? Notes = null);

public sealed record BookingDto(
    Guid Id,
    string Status,
    DateTime StartUtc,
    DateTime EndUtc,
    string LocalDate,
    string LocalTime,
    string TimeZone,
    Guid ServiceId,
    string ServiceName,
    int DurationMinutes,
    Guid StaffId,
    string StaffName,
    string CustomerName,
    decimal Price,
    string Currency,
    bool CanCancel,
    DateTime CancelDeadlineUtc);

public sealed record CreateBookingResponse(BookingDto Booking, string ManageToken);

public sealed class CreateBookingRequestValidator : AbstractValidator<CreateBookingRequest>
{
    // Loose on purpose: international numbers come in many shapes. A provider would verify it properly.
    private static readonly Regex PhonePattern = new(@"^\+?[0-9 ()\-]{7,20}$", RegexOptions.Compiled);

    public CreateBookingRequestValidator()
    {
        RuleFor(x => x.ServiceId).NotEmpty();
        RuleFor(x => x.Start).NotEmpty();
        RuleFor(x => x.Customer).NotNull();
        RuleFor(x => x.Customer.Name).NotEmpty().WithName("Name").MaximumLength(120).When(x => x.Customer is not null);
        RuleFor(x => x.Customer.Email).NotEmpty().WithName("Email").EmailAddress().MaximumLength(254).When(x => x.Customer is not null);
        RuleFor(x => x.Customer.Phone)
            .Must(p => p is null || PhonePattern.IsMatch(p.Trim()))
            .WithMessage("Enter a valid phone number, for example +44 7700 900123.")
            .When(x => x.Customer is not null);
        RuleFor(x => x.Customer.Phone)
            .NotEmpty()
            .WithMessage("A phone number is needed for SMS reminders.")
            .When(x => x.Customer is not null && x.ReminderChannel is ReminderChannel.Sms or ReminderChannel.Both);
        RuleFor(x => x.ReminderChannel).IsInEnum();
        RuleFor(x => x.Notes).MaximumLength(500);
    }
}
