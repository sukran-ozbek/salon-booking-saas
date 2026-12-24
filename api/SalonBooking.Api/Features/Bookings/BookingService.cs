using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using SalonBooking.Api.Data;
using SalonBooking.Api.Domain;
using SalonBooking.Api.Features.Availability;
using SalonBooking.Api.Infrastructure;
using SalonBooking.Api.Jobs;
using SalonBooking.Api.Notifications;

namespace SalonBooking.Api.Features.Bookings;

public sealed class BookingService(
    AppDbContext db,
    AvailabilityService availability,
    IJobScheduler jobs,
    IOptions<SalonOptions> options,
    IClock clock,
    ILogger<BookingService> logger)
{
    private SalonOptions Salon => options.Value;

    public async Task<CreateBookingResponse> CreateAsync(CreateBookingRequest request, CancellationToken ct)
    {
        var tz = Salon.GetTimeZone();
        var startUtc = request.Start.UtcDateTime;
        var localDate = DateOnly.FromDateTime(AvailabilityCalculator.ToLocal(startUtc, tz));

        // Recalculate on the server: the client can only book a start time that is free right now.
        var (service, slots) = await availability.GetSlotsAsync(request.ServiceId, localDate, request.StaffId, ct);
        var slot = slots.FirstOrDefault(s => s.StartUtc == startUtc)
                   ?? throw AppException.Conflict("slot_unavailable", "Sorry, that time is no longer available. Please pick another one.");

        var staffId = request.StaffId ?? slot.StaffIds[0];

        var email = request.Customer.Email.Trim().ToLowerInvariant();
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Email == email, ct);
        if (customer is null)
        {
            customer = new Customer { Name = request.Customer.Name.Trim(), Email = email, CreatedAtUtc = clock.UtcNow };
            db.Customers.Add(customer);
        }
        customer.Name = request.Customer.Name.Trim();
        if (!string.IsNullOrWhiteSpace(request.Customer.Phone))
        {
            customer.Phone = request.Customer.Phone.Trim();
        }

        var booking = new Booking
        {
            ServiceId = service.Id,
            Service = service,
            StaffMemberId = staffId,
            Customer = customer,
            StartUtc = startUtc,
            EndUtc = startUtc.AddMinutes(service.DurationMinutes),
            BlockedUntilUtc = startUtc.AddMinutes(service.DurationMinutes + service.BufferMinutes),
            Price = service.Price,
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            ReminderChannel = request.ReminderChannel,
            ManageToken = NewToken(),
            CreatedAtUtc = clock.UtcNow,
        };
        db.Bookings.Add(booking);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ExclusionViolation })
        {
            // Two people pressed "Book" for the same chair at the same moment. The database constraint let only one through.
            logger.LogInformation("Double booking prevented for staff {StaffId} at {Start}", staffId, startUtc);
            throw AppException.Conflict("slot_unavailable", "Sorry, someone just booked that time. Please pick another one.");
        }

        jobs.EnqueueNotification(booking.Id, NotificationKind.Confirmation);
        var reminderAt = ReminderPlanner.GetReminderTimeUtc(booking.StartUtc, clock.UtcNow, Salon.ReminderHoursBefore);
        if (reminderAt is { } at)
        {
            booking.ReminderJobId = jobs.ScheduleReminder(booking.Id, at);
            await db.SaveChangesAsync(ct);
        }

        var saved = await LoadAsync(b => b.Id == booking.Id, ct);
        return new CreateBookingResponse(ToDto(saved!), booking.ManageToken);
    }

    public async Task<BookingDto> GetByTokenAsync(string token, CancellationToken ct)
    {
        var booking = await LoadAsync(b => b.ManageToken == token, ct) ?? throw AppException.NotFound("Booking");
        return ToDto(booking);
    }

    /// <summary>Customer cancels from the link in their email. Free until the deadline; after that they call the salon.</summary>
    public async Task<BookingDto> CancelByCustomerAsync(string token, CancellationToken ct)
    {
        var booking = await LoadAsync(b => b.ManageToken == token, ct) ?? throw AppException.NotFound("Booking");
        if (booking.Status == BookingStatus.Cancelled) return ToDto(booking);

        if (!CanCustomerCancel(booking))
        {
            throw AppException.Conflict(
                "too_late_to_cancel",
                $"Online cancellation closes {Salon.FreeCancellationHours} hours before the appointment. Please call us on {Salon.Phone}.");
        }

        await SetStatusAsync(booking, BookingStatus.Cancelled, ct);
        return ToDto(booking);
    }

    /// <summary>Staff mark a booking as completed, no-show or cancelled. Staff accounts can only change their own bookings.</summary>
    public async Task<BookingDto> ChangeStatusByStaffAsync(Guid id, BookingStatus status, Guid? onlyStaffId, CancellationToken ct)
    {
        var booking = await LoadAsync(b => b.Id == id, ct) ?? throw AppException.NotFound("Booking");
        if (onlyStaffId is { } sid && booking.StaffMemberId != sid)
        {
            throw new AppException(StatusCodes.Status403Forbidden, "forbidden", "You can only change your own bookings.");
        }

        if (status is BookingStatus.Completed or BookingStatus.NoShow && booking.StartUtc > clock.UtcNow)
        {
            throw AppException.BadRequest("not_started", "A booking can be marked as completed or no-show only after it has started.");
        }

        if (booking.Status == BookingStatus.Cancelled && status != BookingStatus.Cancelled)
        {
            throw AppException.Conflict("already_cancelled", "This booking was cancelled and its time may have been rebooked.");
        }

        await SetStatusAsync(booking, status, ct);
        return ToDto(booking);
    }

    private async Task SetStatusAsync(Booking booking, BookingStatus status, CancellationToken ct)
    {
        if (booking.Status == status) return;

        booking.Status = status;
        booking.StatusChangedAtUtc = clock.UtcNow;

        if (status != BookingStatus.Confirmed && booking.ReminderJobId is { } jobId)
        {
            jobs.Delete(jobId);
            booking.ReminderJobId = null;
        }

        await db.SaveChangesAsync(ct);

        if (status == BookingStatus.Cancelled && booking.StartUtc > clock.UtcNow)
        {
            jobs.EnqueueNotification(booking.Id, NotificationKind.Cancellation);
        }
    }

    private bool CanCustomerCancel(Booking b) =>
        b.Status == BookingStatus.Confirmed && clock.UtcNow <= CancelDeadline(b);

    private DateTime CancelDeadline(Booking b) => b.StartUtc.AddHours(-Salon.FreeCancellationHours);

    private Task<Booking?> LoadAsync(System.Linq.Expressions.Expression<Func<Booking, bool>> predicate, CancellationToken ct) =>
        db.Bookings
            .Include(b => b.Service)
            .Include(b => b.StaffMember)
            .Include(b => b.Customer)
            .FirstOrDefaultAsync(predicate, ct);

    public BookingDto ToDto(Booking b)
    {
        var tz = Salon.GetTimeZone();
        var local = AvailabilityCalculator.ToLocal(b.StartUtc, tz);
        return new BookingDto(
            b.Id,
            b.Status.ToString(),
            b.StartUtc,
            b.EndUtc,
            local.ToString("yyyy-MM-dd"),
            local.ToString("HH:mm"),
            Salon.TimeZone,
            b.ServiceId,
            b.Service.Name,
            (int)(b.EndUtc - b.StartUtc).TotalMinutes,
            b.StaffMemberId,
            b.StaffMember.Name,
            b.Customer.Name,
            b.Price,
            Salon.Currency,
            CanCustomerCancel(b),
            CancelDeadline(b));
    }

    /// <summary>32 random bytes, URL safe. Long enough that links can't be guessed.</summary>
    public static string NewToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
