using System.Globalization;

namespace OneADay.Models;

/// <summary>
/// How many consecutive upcoming days starting tomorrow have a new or pinned teaser waiting
/// before the site falls back to recycling (PRD 13).
/// </summary>
public sealed record QueueStatus(
    int FreshDaysAhead,
    DateOnly? LastFreshDay,
    int LowThreshold = QueueStatus.LowThresholdDays)
{
    /// <summary>Warn in /admin when fewer than this many fresh days remain ahead.</summary>
    public const int LowThresholdDays = 5;

    /// <summary>
    /// Warn in Monday's weekly summary when fewer than this many fresh days remain ahead.
    /// The email only goes out every 7 days: 5 or 6 days run dry before the next email, and
    /// 7 days lasts only through that Monday, when the email arrives with nothing left.
    /// </summary>
    public const int WeeklyEmailLowThresholdDays = 8;

    private static readonly CultureInfo C = CultureInfo.InvariantCulture;

    public bool IsEmptyTomorrow => FreshDaysAhead == 0;

    public bool IsLow => FreshDaysAhead < LowThreshold;

    public string? WarningHeading => !IsLow
        ? null
        : IsEmptyTomorrow ? "Queue empty" : "Queue running low";

    public string? WarningDetail => !IsLow
        ? null
        : IsEmptyTomorrow
            ? "No new teaser is scheduled for tomorrow, so the site will recycle."
            : LastFreshDay is { } last
                ? $"{FreshDaysAhead} new {Wording.Plural(FreshDaysAhead, "day")} left " +
                  $"(last new teaser on {last.ToString("ddd d MMM", C)})."
                : $"{FreshDaysAhead} new {Wording.Plural(FreshDaysAhead, "day")} left.";

    /// <summary>Plain warning when the queue is empty or running low, or null when healthy.</summary>
    public string? WarningMessage => WarningHeading is null ? null : $"{WarningHeading}: {WarningDetail}";

    /// <summary>
    /// Computes the remaining fresh runway from <see cref="Services.DailySchedule.Upcoming"/>,
    /// starting at the day after <paramref name="today"/>. A Diabolical Saturday that reruns
    /// an older Diabolical puzzle does not break the everyday runway while new non-Diabolical
    /// teasers are still waiting after it.
    /// </summary>
    public static QueueStatus From(
        IReadOnlyList<(DateOnly Day, BrainTeaser Teaser)> upcoming,
        DateOnly today,
        int lowThreshold = LowThresholdDays)
    {
        var covered = upcoming.Select(entry => entry.Day).ToHashSet();
        var lastNonDiabolicalDay = upcoming
            .Where(entry => !DiabolicalDays.IsFor(entry.Teaser))
            .Select(entry => (DateOnly?)entry.Day)
            .Max();

        var freshDays = 0;
        DateOnly? lastFreshDay = null;
        var limit = today.AddDays(Services.DailySchedule.UpcomingDays);

        for (var day = today.AddDays(1); day <= limit; day = day.AddDays(1))
        {
            if (covered.Contains(day))
            {
                freshDays++;
                lastFreshDay = day;
                continue;
            }

            if (DiabolicalDays.Includes(day) && lastNonDiabolicalDay is { } ahead && ahead > day)
            {
                continue;
            }

            break;
        }

        return new QueueStatus(freshDays, lastFreshDay, lowThreshold);
    }
}
