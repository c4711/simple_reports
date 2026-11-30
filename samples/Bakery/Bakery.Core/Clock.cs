namespace Bakery;

/// <summary>The time, passed in so that tests and the sample data generator decide what "today" is.</summary>
public interface IClock
{
    DateTime Now { get; }
}

public static class ClockExtensions
{
    public static DateOnly Today(this IClock clock) => DateOnly.FromDateTime(clock.Now);

    /// <summary>Now without fractions of a second, as the files store it.</summary>
    public static DateTime Timestamp(this IClock clock)
    {
        DateTime now = clock.Now;
        return new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second);
    }
}

public sealed class SystemClock : IClock
{
    public DateTime Now => DateTime.Now;
}

public sealed class FixedClock(DateTime now) : IClock
{
    public DateTime Now { get; set; } = now;
}
