namespace SalonBooking.Api.Infrastructure;

/// <summary>Wraps "now" so tests can freeze time.</summary>
public interface IClock
{
    DateTime UtcNow { get; }
}

public sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}
