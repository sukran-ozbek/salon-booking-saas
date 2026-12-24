namespace SalonSaas.Api.Domain;

/// <summary>Rows that belong to one business. The DbContext filters them by the current tenant and stamps new rows.</summary>
public interface ITenantOwned
{
    Guid TenantId { get; set; }
}

public class Service : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
    public required string Category { get; set; }
    public string? Description { get; set; }
    public int DurationMinutes { get; set; }

    /// <summary>Clean-up time after the appointment. The chair stays blocked but the customer doesn't see it.</summary>
    public int BufferMinutes { get; set; }

    public decimal Price { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }

    public List<StaffService> StaffServices { get; set; } = [];
}

public class StaffMember : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
    public required string Title { get; set; }
    public string Color { get; set; } = "#c026d3";
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }

    public List<StaffService> StaffServices { get; set; } = [];
    public List<WorkingHours> WorkingHours { get; set; } = [];
    public List<TimeOff> TimeOff { get; set; } = [];
}

public class StaffService : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid StaffMemberId { get; set; }
    public StaffMember StaffMember { get; set; } = null!;
    public Guid ServiceId { get; set; }
    public Service Service { get; set; } = null!;
}

/// <summary>One working block in the salon's local time. Two blocks on one day leave a lunch break between them.</summary>
public class WorkingHours : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid StaffMemberId { get; set; }
    public DayOfWeek DayOfWeek { get; set; }
    public TimeOnly Start { get; set; }
    public TimeOnly End { get; set; }
}

public class TimeOff : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid StaffMemberId { get; set; }
    public StaffMember StaffMember { get; set; } = null!;
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    public string? Reason { get; set; }
}

public class Customer : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
    public required string Email { get; set; }
    public string? Phone { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public List<Booking> Bookings { get; set; } = [];
}

public enum BookingStatus
{
    Confirmed = 0,
    Completed = 1,
    NoShow = 2,
    Cancelled = 3,
}

public enum ReminderChannel
{
    Email = 0,
    Sms = 1,
    Both = 2,
}

public class Booking : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ServiceId { get; set; }
    public Service Service { get; set; } = null!;
    public Guid StaffMemberId { get; set; }
    public StaffMember StaffMember { get; set; } = null!;
    public Guid CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;

    public DateTime StartUtc { get; set; }

    /// <summary>When the customer's appointment ends.</summary>
    public DateTime EndUtc { get; set; }

    /// <summary>End plus the service's buffer. Overlap checks use this, so clean-up time is never double booked.</summary>
    public DateTime BlockedUntilUtc { get; set; }

    public BookingStatus Status { get; set; } = BookingStatus.Confirmed;
    public ReminderChannel ReminderChannel { get; set; } = ReminderChannel.Email;

    /// <summary>Price at the time of booking, so later price changes don't rewrite history.</summary>
    public decimal Price { get; set; }

    public string? Notes { get; set; }

    /// <summary>Secret for the customer's "manage my booking" link. Customers don't need an account.</summary>
    public required string ManageToken { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? StatusChangedAtUtc { get; set; }
    public string? ReminderJobId { get; set; }
    public DateTime? ReminderSentAtUtc { get; set; }

    public bool OccupiesChair => Status != BookingStatus.Cancelled;
}

public enum UserRole
{
    Owner = 0,
    Staff = 1,
}

public class AppUser : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Email { get; set; }
    public required string DisplayName { get; set; }
    public string PasswordHash { get; set; } = "";
    public UserRole Role { get; set; }

    /// <summary>Set for staff accounts. Staff only see their own calendar.</summary>
    public Guid? StaffMemberId { get; set; }
}

public enum NotificationKind
{
    Confirmation = 0,
    Reminder = 1,
    Cancellation = 2,
}

/// <summary>Every message the system sends (or would send in demo mode), so the owner can see what customers received.</summary>
public class NotificationLog : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BookingId { get; set; }
    public NotificationKind Kind { get; set; }
    public required string Channel { get; set; }
    public required string Recipient { get; set; }
    public required string Subject { get; set; }
    public required string Body { get; set; }
    public bool Delivered { get; set; }

    /// <summary>True when no email/SMS provider is configured (demo mode): the message is only logged.</summary>
    public bool Simulated { get; set; }
    public string? Error { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
