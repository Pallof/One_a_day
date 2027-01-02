namespace OneADay.Services;

/// <summary>
/// The app's clock. Days roll over at midnight Pacific Time, regardless of
/// where the server runs, so the countdown and the teaser schedule agree.
/// </summary>
public static class AppTime
{
    private static readonly TimeZoneInfo Pacific = ResolvePacific();

    private static TimeZoneInfo ResolvePacific()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles");
        }
        catch (TimeZoneNotFoundException)
        {
            // Windows id fallback
            return TimeZoneInfo.FindSystemTimeZoneById("Pacific Standard Time");
        }
    }

    public static DateTime NowPacific => TimeZoneInfo.ConvertTime(DateTime.UtcNow, Pacific);

    /// <summary>A stored UTC instant as Pacific wall-clock time.</summary>
    public static DateTime ToPacific(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Pacific);

    public static DateOnly Today => DateOnly.FromDateTime(NowPacific);

    /// <summary>The Monday (Pacific date) that starts the week containing <paramref name="day"/>.</summary>
    public static DateOnly WeekStart(DateOnly day)
    {
        var offset = ((int)day.DayOfWeek + 6) % 7;   // Monday = 0, Tuesday = 1, ..., Sunday = 6
        return day.AddDays(-offset);
    }

    /// <summary>The Monday (Pacific date) that starts the week containing <paramref name="utc"/>.</summary>
    public static DateOnly PacificWeekStart(DateTime utc) =>
        WeekStart(DateOnly.FromDateTime(ToPacific(utc)));

    /// <summary>Time remaining until the next challenge (midnight Pacific).</summary>
    public static TimeSpan UntilNextChallenge => NowPacific.Date.AddDays(1) - NowPacific;
}
