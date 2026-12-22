using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using OneADay.Models;

namespace OneADay.Services;

/// <summary>How a 24 Blitz game ended.</summary>
public enum BlitzOutcome
{
    TimeUp,
    EndedEarly,
    Abandoned,
}

/// <summary>One day's totals. Counts only — nothing here says who.</summary>
public sealed class DayMetrics
{
    public VisitorCounts Visitors { get; set; } = new();
    public Dictionary<Guid, PuzzleCounts> Puzzles { get; set; } = [];
    public TwentyFourCounts TwentyFour { get; set; } = new();
    public SubscriberCounts Subscribers { get; set; } = new();

    /// <summary>Browsers that opened Yesterday's solution that day, counted once per browser per day.</summary>
    public int YesterdayViews { get; set; }
}

public sealed class VisitorCounts
{
    public int New { get; set; }
    public int BackFromYesterday { get; set; }
    public int BackWithinWeek { get; set; }
    public int BackAfterLonger { get; set; }

    [JsonIgnore]
    public int Total => New + BackFromYesterday + BackWithinWeek + BackAfterLonger;
}

/// <summary>One puzzle's funnel on one day.</summary>
public sealed class PuzzleCounts
{
    public int Saw { get; set; }
    public int Tried { get; set; }
    public int Solved { get; set; }

    /// <summary>Solves by attempt count: 1, 2, 3, 4, and 5 or more.</summary>
    public int[] SolvedIn { get; set; } = new int[MetricsStore.AttemptBuckets];

    /// <summary>Attempts summed over every solve, so the average is exact despite the 5+ bucket.</summary>
    public int SolveAttempts { get; set; }
}

public sealed class TwentyFourCounts
{
    /// <summary>Browsers that submitted at least one answer, or called a hand impossible, that day.</summary>
    public int Players { get; set; }
    public int HandsSolved { get; set; }
    public int HandsPassed { get; set; }

    /// <summary>Hands called impossible that couldn't be done.</summary>
    public int ImpossibleRight { get; set; }

    /// <summary>Hands called impossible that could.</summary>
    public int ImpossibleWrong { get; set; }

    /// <summary>
    /// 24 Blitz games that ended that day, at 5:00 or when their page went (from 2026-12-05). Their
    /// hands are in the counts above too, with the normal game's.
    /// </summary>
    public int BlitzGames { get; set; }

    /// <summary>Those games' scores added up, for the average. A score can be below zero (PRD 07).</summary>
    public int BlitzPoints { get; set; }

    /// <summary>The day's best Blitz score, or null on a day with no game.</summary>
    public int? BlitzBest { get; set; }

    /// <summary>
    /// Hands completed across ended Blitz games that tracked hand count, and how many games those
    /// hands came from. Kept apart from <see cref="BlitzGames"/> so older days before hand counts
    /// were recorded don't drag down the average.
    /// </summary>
    public int BlitzHands { get; set; }
    public int BlitzGamesWithHands { get; set; }

    /// <summary>How Blitz games ended (full 5:00, End game button, or tab left mid-game) and mid-game restarts.</summary>
    public int BlitzCompleted { get; set; }
    public int BlitzEndedEarly { get; set; }
    public int BlitzAbandoned { get; set; }
    public int BlitzRestarts { get; set; }

    /// <summary>The day's longest normal-24 run, or null when no run was started.</summary>
    public int? BestRun { get; set; }

    /// <summary>Hand timings and fastest solves for normal 24 (excluding hands over 5 minutes).</summary>
    public TwentyFourTiming Normal { get; set; } = new();

    /// <summary>Hand timings and fastest solves for 24 Blitz (excluding hands over 5 minutes).</summary>
    public TwentyFourTiming Blitz { get; set; } = new();

    /// <summary>Canonical sorted 4-card hands passed or wrongly called impossible that day.</summary>
    public List<HardHand> HardHands { get; set; } = [];
}

/// <summary>One canonical sorted 4-card hand and how often it stumped players.</summary>
public sealed class HardHand
{
    public int[] Hand { get; set; } = [];
    public int Passed { get; set; }
    public int ImpossibleWrong { get; set; }
}

/// <summary>One fast solve: how long it took in milliseconds and the four cards dealt.</summary>
public sealed class FastestSolve
{
    public int Ms { get; set; }
    public int[] Hand { get; set; } = [];
}

/// <summary>
/// Per-mode counts, hand timing totals, and fastest solves for one Twenty Four mode on one day.
/// Hands past <see cref="MetricsStore.MaxTimedHand"/> are omitted from timings and fastest solves
/// so an idle tab cannot skew averages.
/// </summary>
public sealed class TwentyFourTiming
{
    public int SolvedTimed { get; set; }
    public long SolveTimeMs { get; set; }

    public int PassedTimed { get; set; }
    public long PassTimeMs { get; set; }

    public int ImpossibleRightTimed { get; set; }
    public long ImpossibleRightTimeMs { get; set; }

    public int ImpossibleWrongTimed { get; set; }
    public long ImpossibleWrongTimeMs { get; set; }

    /// <summary>Solves completed by combining cards vs typing/keypad (all solves, including >5m).</summary>
    public int SolvedByCards { get; set; }
    public int SolvedByTyping { get; set; }

    /// <summary>Impossible calls for this mode (all calls, including >5m), for per-mode accuracy.</summary>
    public int ImpossibleRight { get; set; }
    public int ImpossibleWrong { get; set; }

    /// <summary>Wrong-attempt tracking on solved hands (all solves, including >5m).</summary>
    public int SolvedWithAttempts { get; set; }
    public int FirstTrySolves { get; set; }
    public int WrongAttemptsBeforeSolve { get; set; }

    /// <summary>Up to <see cref="MetricsStore.FastestHandsCount"/> fastest solves that day, fastest first.</summary>
    public List<FastestSolve> FastestSolves { get; set; } = [];
}

public sealed class SubscriberCounts
{
    /// <summary>The list's size at the last save that day; null on a day nobody saved one.</summary>
    public int? Confirmed { get; set; }
    public int? Pending { get; set; }

    public int Confirmations { get; set; }
    public int Unsubscribes { get; set; }
}

/// <summary>Everything in metrics.json.</summary>
public sealed class MetricsData
{
    /// <summary>When the live site last saved — how fresh a downloaded copy is.</summary>
    public DateTime? SavedAtUtc { get; set; }

    /// <summary>Keyed by Pacific day, "yyyy-MM-dd".</summary>
    public SortedDictionary<string, DayMetrics> Days { get; set; } = new(StringComparer.Ordinal);

    public static string Key(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

/// <summary>
/// Daily site totals for admin's Metrics section (PRD 16), in App_Data/metrics.json.
/// </summary>
/// <remarks>
/// <para><b>Totals only.</b> Each browser keeps its own note of what it has done
/// (<see cref="BrowserNote"/>) and this store only adds one when the note says something is
/// new. No visitor id, address or answer text is ever stored, so the file grows with days,
/// not visitors — the problem that ended the old people-count in stats.json (PRD 06).</para>
///
/// <para><b>Saved in batches.</b> Counting happens on visitors' clicks, so it only touches
/// memory; <see cref="MetricsFlusher"/> saves about once a minute, and disposing saves
/// whatever is left, so a restart loses at most the last minute.</para>
///
/// <para><b>Only the live site writes the file.</b> On the author's machine — wherever admin
/// exists (<see cref="AdminAccess.IsAvailable"/>) — the file is a download of the live
/// site's, so nothing is counted and nothing saved there, and every read comes fresh from
/// disk. Before this, the Mac's own copy of the site stamped its save time and its test
/// subscriber totals over the downloaded numbers on every start (code review, 2026-10-07).</para>
/// </remarks>
public sealed class MetricsStore : IDisposable
{
    public const int AttemptBuckets = 5;
    public const int FastestHandsCount = 5;
    public const int MaxHardHandsPerDay = 25;
    public static readonly TimeSpan MaxTimedHand = TimeSpan.FromMinutes(5);

    private readonly string _filePath;
    private readonly bool _authorsMachine;
    private readonly object _lock = new();
    private readonly MetricsData _data;
    private bool _dirty;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public MetricsStore(IWebHostEnvironment env)
    {
        var dataDir = Path.Combine(env.ContentRootPath, "App_Data");
        Directory.CreateDirectory(dataDir);
        _filePath = Path.Combine(dataDir, "metrics.json");
        _authorsMachine = AdminAccess.IsAvailable(env);
        _data = Load();
    }

    private MetricsData Load()
    {
        var data = File.Exists(_filePath)
            ? JsonSerializer.Deserialize<MetricsData>(File.ReadAllText(_filePath), JsonOptions) ?? new()
            : new MetricsData();
        data.Days = new SortedDictionary<string, DayMetrics>(data.Days, StringComparer.Ordinal);
        return data;
    }

    public void RecordVisit(DateOnly day, VisitKind kind) => Change(day, d =>
    {
        switch (kind)
        {
            case VisitKind.New: d.Visitors.New++; break;
            case VisitKind.BackFromYesterday: d.Visitors.BackFromYesterday++; break;
            case VisitKind.BackWithinWeek: d.Visitors.BackWithinWeek++; break;
            default: d.Visitors.BackAfterLonger++; break;
        }
    });

    public void RecordPuzzleSeen(DateOnly day, Guid puzzle) => Change(day, d => PuzzleIn(d, puzzle).Saw++);

    public void RecordAnswer(DateOnly day, Guid puzzle, AnswerCounts counted)
    {
        if (counted == AnswerCounts.Nothing)
        {
            return;
        }
        Change(day, d =>
        {
            var p = PuzzleIn(d, puzzle);
            if (counted.Saw) { p.Saw++; }
            if (counted.Tried) { p.Tried++; }
            if (counted.SolvedIn is { } attempts)
            {
                p.Solved++;
                p.SolvedIn[Math.Min(attempts, AttemptBuckets) - 1]++;
                p.SolveAttempts += attempts;
            }
        });
    }

    public void RecordYesterdayView(DateOnly day) => Change(day, d => d.YesterdayViews++);

    public void RecordTwentyFourPlayer(DateOnly day) => Change(day, d => d.TwentyFour.Players++);

    public void RecordTwentyFourHand(
        DateOnly day,
        bool solved,
        bool blitz = false,
        TimeSpan? elapsed = null,
        int[]? hand = null,
        int? run = null,
        bool? byCards = null,
        int? wrongAttempts = null,
        bool recordFastest = true) => Change(day, d =>
    {
        if (solved) { d.TwentyFour.HandsSolved++; } else { d.TwentyFour.HandsPassed++; }
        if (solved && !blitz && run is > 0)
        {
            d.TwentyFour.BestRun = Math.Max(d.TwentyFour.BestRun ?? run.Value, run.Value);
        }

        var mode = ModeTiming(d.TwentyFour, blitz);
        if (solved)
        {
            if (byCards is true) { mode.SolvedByCards++; }
            else if (byCards is false) { mode.SolvedByTyping++; }

            if (wrongAttempts is >= 0)
            {
                mode.SolvedWithAttempts++;
                mode.WrongAttemptsBeforeSolve += wrongAttempts.Value;
                if (wrongAttempts == 0)
                {
                    mode.FirstTrySolves++;
                }
            }
        }
        else if (hand is { Length: TwentyFourGame.HandSize })
        {
            RecordHardHand(d.TwentyFour.HardHands ??= [], hand, passed: true);
        }

        if (!TryValidTimingMs(elapsed, out var ms))
        {
            return;
        }
        if (solved)
        {
            mode.SolvedTimed++;
            mode.SolveTimeMs += ms;
            if (recordFastest && hand is { Length: TwentyFourGame.HandSize })
            {
                AddFastestSolve(mode.FastestSolves ??= [], ms, hand);
            }
        }
        else
        {
            mode.PassedTimed++;
            mode.PassTimeMs += ms;
        }
    });

    /// <summary>
    /// Adds buffered Blitz fastest-solve candidates once a game ends without a honeypot trigger
    /// so bot runs never pollute fastest-solve metrics (OAD-33).
    /// </summary>
    public void RecordTwentyFourFastestSolves(DateOnly day, bool blitz, IReadOnlyList<(TimeSpan Elapsed, int[] Hand)> solves)
    {
        if (solves.Count == 0)
        {
            return;
        }
        Change(day, d =>
        {
            var mode = ModeTiming(d.TwentyFour, blitz);
            var list = mode.FastestSolves ??= [];
            foreach (var (elapsed, hand) in solves)
            {
                if (hand is { Length: TwentyFourGame.HandSize } && TryValidTimingMs(elapsed, out var ms))
                {
                    AddFastestSolve(list, ms, hand);
                }
            }
        });
    }

    public void RecordImpossibleCall(
        DateOnly day,
        bool right,
        bool blitz = false,
        TimeSpan? elapsed = null,
        int? run = null,
        int[]? hand = null) => Change(day, d =>
    {
        if (right) { d.TwentyFour.ImpossibleRight++; } else { d.TwentyFour.ImpossibleWrong++; }
        if (right && !blitz && run is > 0)
        {
            d.TwentyFour.BestRun = Math.Max(d.TwentyFour.BestRun ?? run.Value, run.Value);
        }

        var mode = ModeTiming(d.TwentyFour, blitz);
        if (right)
        {
            mode.ImpossibleRight++;
        }
        else
        {
            mode.ImpossibleWrong++;
            if (hand is { Length: TwentyFourGame.HandSize })
            {
                RecordHardHand(d.TwentyFour.HardHands ??= [], hand, passed: false);
            }
        }

        if (!TryValidTimingMs(elapsed, out var ms))
        {
            return;
        }
        if (right)
        {
            mode.ImpossibleRightTimed++;
            mode.ImpossibleRightTimeMs += ms;
        }
        else
        {
            mode.ImpossibleWrongTimed++;
            mode.ImpossibleWrongTimeMs += ms;
        }
    });

    public void RecordBlitzGame(DateOnly day, int score, int? handsPlayed = null, BlitzOutcome? outcome = null) => Change(day, d =>
    {
        d.TwentyFour.BlitzGames++;
        d.TwentyFour.BlitzPoints += score;
        d.TwentyFour.BlitzBest = Math.Max(d.TwentyFour.BlitzBest ?? score, score);
        if (handsPlayed is >= 0)
        {
            d.TwentyFour.BlitzGamesWithHands++;
            d.TwentyFour.BlitzHands += handsPlayed.Value;
        }
        switch (outcome)
        {
            case BlitzOutcome.TimeUp: d.TwentyFour.BlitzCompleted++; break;
            case BlitzOutcome.EndedEarly: d.TwentyFour.BlitzEndedEarly++; break;
            case BlitzOutcome.Abandoned: d.TwentyFour.BlitzAbandoned++; break;
        }
    });

    public void RecordBlitzRestart(DateOnly day) => Change(day, d => d.TwentyFour.BlitzRestarts++);

    public void RecordConfirmation(DateOnly day) => Change(day, d => d.Subscribers.Confirmations++);

    public void RecordUnsubscribe(DateOnly day) => Change(day, d => d.Subscribers.Unsubscribes++);

    /// <summary>
    /// The list's size, as totals. Addresses never come near this file. Taken every minute, so
    /// it only counts as a change when a number moved — otherwise a quiet site would rewrite
    /// the file every minute for nothing.
    /// </summary>
    public void SetSubscriberTotals(DateOnly day, int confirmed, int pending)
    {
        lock (_lock)
        {
            if (_data.Days.TryGetValue(MetricsData.Key(day), out var existing)
                && existing.Subscribers.Confirmed == confirmed
                && existing.Subscribers.Pending == pending)
            {
                return;
            }
            Change(day, d =>
            {
                d.Subscribers.Confirmed = confirmed;
                d.Subscribers.Pending = pending;
            });
        }
    }

    /// <summary>
    /// A copy of everything, for admin. Safe to read while visitors are being counted. On the
    /// author's machine it's the file as it is now — the latest download, however long the
    /// site has been running.
    /// </summary>
    public MetricsData Read()
    {
        lock (_lock)
        {
            return _authorsMachine
                ? Load()
                : JsonSerializer.Deserialize<MetricsData>(JsonSerializer.Serialize(_data, JsonOptions), JsonOptions)!;
        }
    }

    /// <summary>Saves if anything changed since the last save.</summary>
    public void Flush()
    {
        lock (_lock)
        {
            if (!_dirty)
            {
                return;
            }
            _data.SavedAtUtc = DateTime.UtcNow;
            AtomicFile.WriteAllText(_filePath, JsonSerializer.Serialize(_data, JsonOptions));
            _dirty = false;
        }
    }

    public void Dispose() => Flush();

    private void Change(DateOnly day, Action<DayMetrics> change)
    {
        if (_authorsMachine)
        {
            return;   // only the live site counts; see the remarks
        }
        lock (_lock)
        {
            var key = MetricsData.Key(day);
            if (!_data.Days.TryGetValue(key, out var metrics))
            {
                metrics = new DayMetrics();
                _data.Days[key] = metrics;
            }
            change(metrics);
            _dirty = true;
        }
    }

    private static TwentyFourTiming ModeTiming(TwentyFourCounts counts, bool blitz)
    {
        if (blitz)
        {
            return counts.Blitz ??= new();
        }
        return counts.Normal ??= new();
    }

    private static bool TryValidTimingMs(TimeSpan? elapsed, out int ms)
    {
        if (elapsed is { } span && span > TimeSpan.Zero && span <= MaxTimedHand)
        {
            var rounded = (int)Math.Round(span.TotalMilliseconds, MidpointRounding.AwayFromZero);
            if (rounded is >= 1 and <= 300_000)
            {
                ms = rounded;
                return true;
            }
        }
        ms = 0;
        return false;
    }

    private static void AddFastestSolve(List<FastestSolve> list, int ms, int[] hand)
    {
        var index = list.FindIndex(entry => entry.Ms > ms);
        if (index < 0)
        {
            if (list.Count >= FastestHandsCount)
            {
                return;
            }
            list.Add(new FastestSolve { Ms = ms, Hand = [.. hand] });
        }
        else
        {
            list.Insert(index, new FastestSolve { Ms = ms, Hand = [.. hand] });
            if (list.Count > FastestHandsCount)
            {
                list.RemoveRange(FastestHandsCount, list.Count - FastestHandsCount);
            }
        }
    }

    private static void RecordHardHand(List<HardHand> list, int[] hand, bool passed)
    {
        var canonical = (int[])hand.Clone();
        Array.Sort(canonical);
        var existing = list.FirstOrDefault(h =>
            h.Hand is { Length: TwentyFourGame.HandSize } && h.Hand.SequenceEqual(canonical));
        if (existing is null)
        {
            existing = new HardHand { Hand = canonical };
            list.Add(existing);
        }
        if (passed)
        {
            existing.Passed++;
        }
        else
        {
            existing.ImpossibleWrong++;
        }
        if (list.Count > MaxHardHandsPerDay)
        {
            var keep = list
                .OrderByDescending(h => h.Passed + h.ImpossibleWrong)
                .ThenByDescending(h => h.ImpossibleWrong)
                .Take(MaxHardHandsPerDay)
                .ToList();
            list.Clear();
            list.AddRange(keep);
        }
    }

    private static PuzzleCounts PuzzleIn(DayMetrics day, Guid puzzle)
    {
        if (!day.Puzzles.TryGetValue(puzzle, out var counts))
        {
            counts = new PuzzleCounts();
            day.Puzzles[puzzle] = counts;
        }
        return counts;
    }
}
