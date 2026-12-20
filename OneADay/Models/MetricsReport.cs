using System.Globalization;
using OneADay.Services;

namespace OneADay.Models;

public enum MetricsRange
{
    LastWeek,
    LastMonth,
    AllTime,
}

/// <summary>
/// A percentage that always carries its count. Below <see cref="TooFewBelow"/> it's marked too
/// few to judge: at that size one browser moves it by five points (PRD 16, requirement 17).
/// </summary>
public sealed record Share(int Part, int Whole)
{
    public const int TooFewBelow = 20;

    public double? Percent => Whole == 0 ? null : 100.0 * Part / Whole;
    public bool TooFew => Whole < TooFewBelow;
}

/// <summary>One puzzle's place in the rotation over the range.</summary>
public sealed record FairnessRow(
    Guid TeaserId,
    string Question,
    int DaysShown,
    int RecycledDays,
    Share OfDays,
    Share OfViewers,
    DateOnly? LastShown,
    int? DaysSince);

/// <summary>One puzzle's saw → tried → solved over the range.</summary>
public sealed record FunnelRow(
    Guid TeaserId,
    string Question,
    int Saw,
    int Tried,
    int Solved,
    Share SolveRate,
    IReadOnlyList<int> SolvedIn,
    double? AverageAttempts);

/// <summary>One day's visitors.</summary>
/// <param name="NextDayReturn">Of this day's visitors, the share back the next day. Null for today.</param>
/// <param name="WithinWeek">Of this day's visitors, the share who had visited in the previous 7 days.</param>
public sealed record HabitRow(DateOnly Day, VisitorCounts Visitors, Share? NextDayReturn, Share WithinWeek);

/// <summary>One fastest Twenty Four solve in the range: time in ms, the four cards dealt, and the day.</summary>
public sealed record FastestSolveRow(int Ms, IReadOnlyList<int> Hand, DateOnly Day);

/// <summary>One canonical sorted 4-card hand and how often it was passed or wrongly called impossible.</summary>
public sealed record HardHandRow(IReadOnlyList<int> Hand, int Passed, int ImpossibleWrong)
{
    public int Total => Passed + ImpossibleWrong;
}

/// <summary>Timing averages, accuracy, input split, attempts, and top fastest solves for one mode of Twenty Four.</summary>
public sealed record TwentyFourModeReport(
    int SolvedTimed,
    double? AverageSolveSeconds,
    int PassedTimed,
    double? AveragePassSeconds,
    int ImpossibleRightTimed,
    double? AverageImpossibleRightSeconds,
    int ImpossibleWrongTimed,
    double? AverageImpossibleWrongSeconds,
    int ImpossibleTimed,
    double? AverageImpossibleSeconds,
    Share SolvedByCards,
    Share ImpossibleAccuracy,
    Share FirstTrySolves,
    double? AverageWrongAttempts,
    IReadOnlyList<FastestSolveRow> FastestSolves)
{
    public static readonly TwentyFourModeReport Empty = new(
        0, null, 0, null, 0, null, 0, null, 0, null,
        new Share(0, 0), new Share(0, 0), new Share(0, 0), null, []);
}

/// <summary>
/// Admin's Metrics section, worked out from the downloaded totals and the rotation history.
/// Pure: nothing here reads a file or the clock, so every figure is tested directly.
/// </summary>
public sealed class MetricsReport
{
    public required DateOnly From { get; init; }
    public required DateOnly To { get; init; }
    public DateTime? SavedAtUtc { get; init; }

    public required IReadOnlyList<FairnessRow> Fairness { get; init; }
    public required Share RecycledDays { get; init; }

    public required IReadOnlyList<FunnelRow> Funnel { get; init; }

    public required IReadOnlyList<HabitRow> Habit { get; init; }
    public required int VisitorDays { get; init; }
    public required Share NextDayReturn { get; init; }
    public required Share WithinWeek { get; init; }

    /// <summary>Browsers that opened Yesterday's solution, per day, added up across the range.</summary>
    public int YesterdayViews { get; init; }

    /// <summary>The list's size at the latest day it was recorded, if ever.</summary>
    public (int Confirmed, int Pending, DateOnly Day)? Subscribers { get; init; }
    public required int Confirmations { get; init; }
    public required int Unsubscribes { get; init; }

    public required int TwentyFourPlayers { get; init; }
    public required int HandsSolved { get; init; }
    public required int HandsPassed { get; init; }
    public required int ImpossibleRight { get; init; }
    public required int ImpossibleWrong { get; init; }

    /// <summary>
    /// 24 Blitz games that ended in the range (counted from 2026-12-05), their scores added up,
    /// and the best of them, null with no game.
    /// </summary>
    public int BlitzGames { get; init; }
    public int BlitzPoints { get; init; }
    public int? BlitzBest { get; init; }
    public int BlitzHands { get; init; }
    public int BlitzGamesWithHands { get; init; }
    public int BlitzCompleted { get; init; }
    public int BlitzEndedEarly { get; init; }
    public int BlitzAbandoned { get; init; }
    public int BlitzRestarts { get; init; }

    /// <summary>The longest normal-24 run reached in the range, or null when none was recorded.</summary>
    public int? LongestRun { get; init; }

    public TwentyFourModeReport NormalTwentyFour { get; init; } = TwentyFourModeReport.Empty;
    public TwentyFourModeReport BlitzTwentyFour { get; init; } = TwentyFourModeReport.Empty;

    /// <summary>Top hardest canonical 4-card hands across both modes (most passed or wrongly called impossible).</summary>
    public IReadOnlyList<HardHandRow> HardestHands { get; init; } = [];

    /// <summary>
    /// The range's average Blitz score, to one decimal place; null with no game. Rounded first and
    /// then added to zero, which turns a rounded -0 into 0: -1 point over 30 games read "-0"
    /// (cold review, 2026-12-05).
    /// </summary>
    public string? BlitzAverage => BlitzGames == 0
        ? null
        : (Math.Round((double)BlitzPoints / BlitzGames, 1, MidpointRounding.AwayFromZero) + 0.0)
            .ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>Average hands completed per ended Blitz game (counting only games that recorded hands).</summary>
    public string? BlitzAverageHands => BlitzGamesWithHands == 0
        ? null
        : Math.Round((double)BlitzHands / BlitzGamesWithHands, 1, MidpointRounding.AwayFromZero)
            .ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>Formats a duration in seconds as "12.4s" under a minute or "1m 12s" from a minute up.</summary>
    public static string FormatDuration(double seconds)
    {
        var clamped = Math.Max(0, seconds);
        var tenths = Math.Round(clamped, 1, MidpointRounding.AwayFromZero);
        if (tenths >= 60)
        {
            var whole = (int)Math.Round(clamped, MidpointRounding.AwayFromZero);
            return string.Create(CultureInfo.InvariantCulture, $"{whole / 60}m {whole % 60:00}s");
        }
        return $"{tenths.ToString("0.0", CultureInfo.InvariantCulture)}s";
    }

    public bool IsEmpty => SavedAtUtc is null && Habit.Count == 0;

    public static MetricsReport Build(
        MetricsData data,
        IReadOnlyList<DailyRun> history,
        IReadOnlyList<BrainTeaser> teasers,
        DateOnly today,
        MetricsRange range)
    {
        var days = data.Days
            .Select(d => (Parsed: DateOnly.TryParseExact(d.Key, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                       DateTimeStyles.None, out var day), Day: day, Metrics: d.Value))
            .Where(d => d.Parsed && d.Day <= today)   // a hand-edited key mustn't break admin
            .Select(d => (d.Day, d.Metrics))
            .ToList();

        var from = range switch
        {
            MetricsRange.LastWeek => today.AddDays(-6),
            MetricsRange.LastMonth => today.AddDays(-29),
            _ => days.Select(d => d.Day)
                     .Concat(history.Select(r => r.Date))
                     .DefaultIfEmpty(today)
                     .Min(),
        };

        bool InRange(DateOnly day) => day >= from && day <= today;

        var inRange = days.Where(d => InRange(d.Day)).OrderBy(d => d.Day).ToList();
        var byDay = days.ToDictionary(d => d.Day, d => d.Metrics);
        var runs = history.Where(r => InRange(r.Date)).ToList();
        var known = teasers.ToDictionary(t => t.Id);

        // ---- rotation fairness ------------------------------------------------------
        var sawBy = inRange
            .SelectMany(d => d.Metrics.Puzzles)
            .GroupBy(p => p.Key)
            .ToDictionary(g => g.Key, g => g.Sum(p => p.Value.Saw));
        var totalSaw = sawBy.Values.Sum();

        var lastShown = history
            .Where(r => r.Date <= today)
            .GroupBy(r => r.TeaserId)
            .ToDictionary(g => g.Key, g => g.Max(r => r.Date));

        var fairness = teasers
            // A teaser dated ahead that hasn't run yet isn't listed. One that ran ahead of its
            // date, as a new teaser can when the queue closes a gap (PRD 08), is.
            .Where(t => t.Date <= today || lastShown.ContainsKey(t.Id))
            .Select(t =>
            {
                var shown = runs.Where(r => r.TeaserId == t.Id).ToList();
                DateOnly? last = lastShown.TryGetValue(t.Id, out var l) ? l : null;
                return new FairnessRow(
                    t.Id,
                    t.Question,
                    DaysShown: shown.Count,
                    RecycledDays: shown.Count(r => r.Recycled),
                    OfDays: new Share(shown.Count, runs.Count),
                    OfViewers: new Share(sawBy.GetValueOrDefault(t.Id), totalSaw),
                    LastShown: last,
                    DaysSince: last is { } shownOn ? today.DayNumber - shownOn.DayNumber : null);
            })
            .OrderByDescending(r => r.DaysSince ?? int.MaxValue)   // longest unseen first
            .ToList();

        // ---- the funnel per puzzle --------------------------------------------------
        var funnel = inRange
            .SelectMany(d => d.Metrics.Puzzles.Select(p => (d.Day, Id: p.Key, Counts: p.Value)))
            .GroupBy(p => p.Id)
            .Select(g =>
            {
                var solvedIn = new int[MetricsStore.AttemptBuckets];
                foreach (var (_, _, counts) in g)
                {
                    for (var i = 0; i < solvedIn.Length && i < counts.SolvedIn.Length; i++)
                    {
                        solvedIn[i] += counts.SolvedIn[i];
                    }
                }
                var solved = g.Sum(p => p.Counts.Solved);
                var tried = g.Sum(p => p.Counts.Tried);
                var attempts = g.Sum(p => p.Counts.SolveAttempts);
                return (
                    LastDay: g.Max(p => p.Day),
                    Row: new FunnelRow(
                        g.Key,
                        known.TryGetValue(g.Key, out var t) ? t.Question : "(deleted)",
                        Saw: g.Sum(p => p.Counts.Saw),
                        Tried: tried,
                        Solved: solved,
                        SolveRate: new Share(solved, tried),
                        SolvedIn: solvedIn,
                        AverageAttempts: solved == 0 ? null : (double)attempts / solved));
            })
            .OrderByDescending(x => x.LastDay)
            .Select(x => x.Row)
            .ToList();

        // ---- the habit --------------------------------------------------------------
        Share? NextDay(DateOnly day, int visitors)
        {
            if (day >= today)
            {
                return null;   // tomorrow hasn't happened
            }
            var back = byDay.TryGetValue(day.AddDays(1), out var next) ? next.Visitors.BackFromYesterday : 0;
            return new Share(back, visitors);
        }

        var habit = inRange
            .Select(d => new HabitRow(
                d.Day,
                d.Metrics.Visitors,
                NextDay(d.Day, d.Metrics.Visitors.Total),
                new Share(d.Metrics.Visitors.BackFromYesterday + d.Metrics.Visitors.BackWithinWeek,
                          d.Metrics.Visitors.Total)))
            .OrderByDescending(r => r.Day)
            .ToList();

        var settled = habit.Where(r => r.NextDayReturn is not null).ToList();

        // ---- subscribers ------------------------------------------------------------
        var latestList = days
            .Where(d => d.Metrics.Subscribers.Confirmed is not null)
            .OrderByDescending(d => d.Day)
            .Select(d => ((int Confirmed, int Pending, DateOnly Day)?)
                (d.Metrics.Subscribers.Confirmed!.Value, d.Metrics.Subscribers.Pending ?? 0, d.Day))
            .FirstOrDefault();

        return new MetricsReport
        {
            From = from,
            To = today,
            SavedAtUtc = data.SavedAtUtc,
            Fairness = fairness,
            RecycledDays = new Share(runs.Count(r => r.Recycled), runs.Count),
            Funnel = funnel,
            Habit = habit,
            VisitorDays = habit.Sum(r => r.Visitors.Total),
            NextDayReturn = new Share(settled.Sum(r => r.NextDayReturn!.Part), settled.Sum(r => r.NextDayReturn!.Whole)),
            WithinWeek = new Share(habit.Sum(r => r.WithinWeek.Part), habit.Sum(r => r.WithinWeek.Whole)),
            YesterdayViews = inRange.Sum(d => d.Metrics.YesterdayViews),
            Subscribers = latestList,
            Confirmations = inRange.Sum(d => d.Metrics.Subscribers.Confirmations),
            Unsubscribes = inRange.Sum(d => d.Metrics.Subscribers.Unsubscribes),
            TwentyFourPlayers = inRange.Sum(d => d.Metrics.TwentyFour.Players),
            HandsSolved = inRange.Sum(d => d.Metrics.TwentyFour.HandsSolved),
            HandsPassed = inRange.Sum(d => d.Metrics.TwentyFour.HandsPassed),
            ImpossibleRight = inRange.Sum(d => d.Metrics.TwentyFour.ImpossibleRight),
            ImpossibleWrong = inRange.Sum(d => d.Metrics.TwentyFour.ImpossibleWrong),
            BlitzGames = inRange.Sum(d => d.Metrics.TwentyFour.BlitzGames),
            BlitzPoints = inRange.Sum(d => d.Metrics.TwentyFour.BlitzPoints),
            BlitzBest = inRange.Max(d => d.Metrics.TwentyFour.BlitzBest),
            BlitzHands = inRange.Sum(d => d.Metrics.TwentyFour.BlitzHands),
            BlitzGamesWithHands = inRange.Sum(d => d.Metrics.TwentyFour.BlitzGamesWithHands),
            BlitzCompleted = inRange.Sum(d => d.Metrics.TwentyFour.BlitzCompleted),
            BlitzEndedEarly = inRange.Sum(d => d.Metrics.TwentyFour.BlitzEndedEarly),
            BlitzAbandoned = inRange.Sum(d => d.Metrics.TwentyFour.BlitzAbandoned),
            BlitzRestarts = inRange.Sum(d => d.Metrics.TwentyFour.BlitzRestarts),
            LongestRun = inRange.Max(d => d.Metrics.TwentyFour.BestRun),
            NormalTwentyFour = BuildTwentyFourMode(inRange, d => d.TwentyFour.Normal),
            BlitzTwentyFour = BuildTwentyFourMode(inRange, d => d.TwentyFour.Blitz),
            HardestHands = BuildHardestHands(inRange),
        };
    }

    private static TwentyFourModeReport BuildTwentyFourMode(
        IReadOnlyList<(DateOnly Day, DayMetrics Metrics)> inRange,
        Func<DayMetrics, TwentyFourTiming?> select)
    {
        int solvedTimed = 0, passedTimed = 0, impRightTimed = 0, impWrongTimed = 0;
        int byCards = 0, byTyping = 0, impRight = 0, impWrong = 0;
        int solvedWithAttempts = 0, firstTrySolves = 0, wrongAttemptsBeforeSolve = 0;
        long solveMs = 0, passMs = 0, impRightMs = 0, impWrongMs = 0;
        var fastest = new List<FastestSolveRow>();

        foreach (var (day, metrics) in inRange)
        {
            if (select(metrics) is not { } timing)
            {
                continue;
            }
            solvedTimed += timing.SolvedTimed;
            solveMs += timing.SolveTimeMs;
            passedTimed += timing.PassedTimed;
            passMs += timing.PassTimeMs;
            impRightTimed += timing.ImpossibleRightTimed;
            impRightMs += timing.ImpossibleRightTimeMs;
            impWrongTimed += timing.ImpossibleWrongTimed;
            impWrongMs += timing.ImpossibleWrongTimeMs;
            byCards += timing.SolvedByCards;
            byTyping += timing.SolvedByTyping;
            impRight += timing.ImpossibleRight;
            impWrong += timing.ImpossibleWrong;
            solvedWithAttempts += timing.SolvedWithAttempts;
            firstTrySolves += timing.FirstTrySolves;
            wrongAttemptsBeforeSolve += timing.WrongAttemptsBeforeSolve;

            if (timing.FastestSolves is not null)
            {
                foreach (var entry in timing.FastestSolves)
                {
                    if (entry.Ms > 0 && entry.Hand is { Length: TwentyFourGame.HandSize })
                    {
                        fastest.Add(new FastestSolveRow(entry.Ms, entry.Hand, day));
                    }
                }
            }
        }

        static double? AverageSeconds(long totalMs, int count) => count == 0 ? null : totalMs / 1000.0 / count;

        var impTimed = impRightTimed + impWrongTimed;
        var impMs = impRightMs + impWrongMs;
        var topFastest = fastest
            .OrderBy(f => f.Ms)
            .ThenBy(f => f.Day)
            .Take(MetricsStore.FastestHandsCount)
            .ToList();

        return new TwentyFourModeReport(
            SolvedTimed: solvedTimed,
            AverageSolveSeconds: AverageSeconds(solveMs, solvedTimed),
            PassedTimed: passedTimed,
            AveragePassSeconds: AverageSeconds(passMs, passedTimed),
            ImpossibleRightTimed: impRightTimed,
            AverageImpossibleRightSeconds: AverageSeconds(impRightMs, impRightTimed),
            ImpossibleWrongTimed: impWrongTimed,
            AverageImpossibleWrongSeconds: AverageSeconds(impWrongMs, impWrongTimed),
            ImpossibleTimed: impTimed,
            AverageImpossibleSeconds: AverageSeconds(impMs, impTimed),
            SolvedByCards: new Share(byCards, byCards + byTyping),
            ImpossibleAccuracy: new Share(impRight, impRight + impWrong),
            FirstTrySolves: new Share(firstTrySolves, solvedWithAttempts),
            AverageWrongAttempts: solvedWithAttempts == 0 ? null : (double)wrongAttemptsBeforeSolve / solvedWithAttempts,
            FastestSolves: topFastest);
    }

    private static List<HardHandRow> BuildHardestHands(IReadOnlyList<(DateOnly Day, DayMetrics Metrics)> inRange)
    {
        var totals = new Dictionary<(int, int, int, int), (int Passed, int Wrong)>();
        foreach (var (_, metrics) in inRange)
        {
            if (metrics.TwentyFour.HardHands is null)
            {
                continue;
            }
            foreach (var entry in metrics.TwentyFour.HardHands)
            {
                if (entry.Hand is not { Length: TwentyFourGame.HandSize } || (entry.Passed <= 0 && entry.ImpossibleWrong <= 0))
                {
                    continue;
                }
                var sorted = (int[])entry.Hand.Clone();
                Array.Sort(sorted);
                var key = (sorted[0], sorted[1], sorted[2], sorted[3]);
                var current = totals.GetValueOrDefault(key);
                totals[key] = (current.Passed + Math.Max(0, entry.Passed),
                               current.Wrong + Math.Max(0, entry.ImpossibleWrong));
            }
        }

        return totals
            .Select(kv => new HardHandRow([kv.Key.Item1, kv.Key.Item2, kv.Key.Item3, kv.Key.Item4], kv.Value.Passed, kv.Value.Wrong))
            .OrderByDescending(h => h.Total)
            .ThenByDescending(h => h.ImpossibleWrong)
            .ThenBy(h => h.Hand[0]).ThenBy(h => h.Hand[1]).ThenBy(h => h.Hand[2]).ThenBy(h => h.Hand[3])
            .Take(MetricsStore.FastestHandsCount)
            .ToList();
    }
}
