using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging.Abstractions;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// metrics.json: totals that survive a restart, and nothing in it that says who (PRD 16).
/// </summary>
public class MetricsStoreTests : IDisposable
{
    private static readonly DateOnly Day = new(2026, 10, 6);
    private readonly TestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    [Fact]
    public void Counts_survive_a_restart()
    {
        var puzzle = Guid.NewGuid();
        using (var before = _env.NewMetricsStore())
        {
            before.RecordVisit(Day, VisitKind.New);
            before.RecordAnswer(Day, puzzle, new AnswerCounts(Saw: true, Tried: true, SolvedIn: 2));
        }   // shutting down saves what's left

        var after = _env.NewMetricsStore().Read().Days[MetricsData.Key(Day)];

        Assert.Equal(1, after.Visitors.New);
        Assert.Equal((1, 1, 1), (after.Puzzles[puzzle].Saw, after.Puzzles[puzzle].Tried, after.Puzzles[puzzle].Solved));
        Assert.Equal(new[] { 0, 1, 0, 0, 0 }, after.Puzzles[puzzle].SolvedIn);
    }

    // ---- the author's machine: the file is a download, and only the live site writes it ------

    /// <summary>The live site's file, as the download script would leave it.</summary>
    private (string Text, DateTime SavedAtUtc) DownloadFromLive(int confirmed)
    {
        _env.EnvironmentName = "Production";
        var live = _env.NewMetricsStore();
        live.RecordVisit(Day, VisitKind.New);
        live.SetSubscriberTotals(AppTime.Today, confirmed, pending: 4);
        live.Flush();
        _env.EnvironmentName = "Development";
        return (File.ReadAllText(MetricsFile), live.Read().SavedAtUtc!.Value);
    }

    [Fact]
    public void On_the_authors_machine_nothing_is_counted_or_saved()
    {
        _env.EnvironmentName = "Development";
        var store = _env.NewMetricsStore();

        store.RecordVisit(Day, VisitKind.New);
        store.RecordAnswer(Day, Guid.NewGuid(), new AnswerCounts(true, true, 1));
        store.SetSubscriberTotals(Day, 3, 1);
        store.Flush();
        store.Dispose();

        Assert.False(File.Exists(MetricsFile));
        Assert.Empty(store.Read().Days);
    }

    [Fact]
    public void On_the_authors_machine_admin_shows_the_latest_download_without_a_restart()
    {
        _env.EnvironmentName = "Development";
        var mac = _env.NewMetricsStore();   // started before anything was downloaded
        Assert.Empty(mac.Read().Days);

        var (_, savedOnLive) = DownloadFromLive(confirmed: 120);

        var shown = mac.Read();
        Assert.Equal(1, shown.Days[MetricsData.Key(Day)].Visitors.New);
        Assert.Equal(savedOnLive, shown.SavedAtUtc);
    }

    [Fact]
    public void The_authors_machine_never_saves_over_a_download()
    {
        // The review's case: the Mac started after a download, and its once-a-minute save
        // stamped its own time and its own (empty) subscriber list over the live numbers.
        var (downloaded, _) = DownloadFromLive(confirmed: 120);
        var mac = _env.NewMetricsStore();
        var macSubscribers = new SubscriberStore(_env, mac);

        new MetricsFlusher(mac, macSubscribers, NullLogger<MetricsFlusher>.Instance).SaveNow();
        mac.RecordVisit(Day, VisitKind.New);
        mac.Dispose();

        Assert.Equal(downloaded, File.ReadAllText(MetricsFile));
        Assert.Equal(120, Today(mac).Subscribers.Confirmed);
    }

    [Fact]
    public void Counting_touches_memory_and_only_a_flush_writes_the_file()
    {
        var store = _env.NewMetricsStore();
        store.RecordVisit(Day, VisitKind.New);

        Assert.False(File.Exists(MetricsFile));

        store.Flush();
        Assert.True(File.Exists(MetricsFile));
    }

    [Fact]
    public void Unchanged_list_totals_dont_rewrite_the_file()
    {
        var store = _env.NewMetricsStore();
        store.SetSubscriberTotals(Day, confirmed: 3, pending: 1);
        store.Flush();
        var firstSave = store.Read().SavedAtUtc;
        File.Delete(MetricsFile);

        store.SetSubscriberTotals(Day, confirmed: 3, pending: 1);   // the next minute's check
        store.Flush();

        Assert.False(File.Exists(MetricsFile));
        Assert.Equal(firstSave, store.Read().SavedAtUtc);

        store.SetSubscriberTotals(Day, confirmed: 4, pending: 1);
        store.Flush();
        Assert.True(File.Exists(MetricsFile));
    }

    [Fact]
    public void A_confirmation_counts_once_and_a_second_click_doesnt()
    {
        var metrics = _env.NewMetricsStore();
        var subscribers = new SubscriberStore(_env, metrics);
        var token = subscribers.Request("reader@example.com", DateTime.UtcNow).Token;

        Assert.True(subscribers.Confirm(token, DateTime.UtcNow));
        Assert.True(subscribers.Confirm(token, DateTime.UtcNow));   // the link clicked twice
        Assert.False(subscribers.Confirm("not-a-token", DateTime.UtcNow));

        Assert.Equal(1, Today(metrics).Subscribers.Confirmations);
    }

    [Fact]
    public void An_unsubscribe_counts_and_an_unknown_token_doesnt()
    {
        var metrics = _env.NewMetricsStore();
        var subscribers = new SubscriberStore(_env, metrics);
        var token = subscribers.Request("reader@example.com", DateTime.UtcNow).Token;

        Assert.False(subscribers.Unsubscribe("not-a-token"));
        Assert.True(subscribers.Unsubscribe(token));
        Assert.False(subscribers.Unsubscribe(token));   // already gone

        Assert.Equal(1, Today(metrics).Subscribers.Unsubscribes);
    }

    [Fact]
    public void The_list_reaches_the_file_as_totals_and_never_as_addresses()
    {
        var metrics = _env.NewMetricsStore();
        var subscribers = new SubscriberStore(_env, metrics);
        var confirmed = subscribers.Request("confirmed.reader@example.com", DateTime.UtcNow).Token;
        subscribers.Confirm(confirmed, DateTime.UtcNow);
        subscribers.Request("pending.reader@example.com", DateTime.UtcNow);

        new MetricsFlusher(metrics, subscribers, NullLogger<MetricsFlusher>.Instance).SaveNow();

        var day = Today(_env.NewMetricsStore());   // read back from the file
        Assert.Equal((1, 1), (day.Subscribers.Confirmed, day.Subscribers.Pending));
        Assert.DoesNotContain("@", File.ReadAllText(MetricsFile));
    }

    [Fact]
    public void The_file_holds_counts_and_nothing_that_says_who()
    {
        // Every way of counting, then a scan of what was written: every property must be one of
        // the known counters, and every value a number, a date or a puzzle id. A field that
        // smuggled in an address, an IP or an answer would fail here.
        var puzzle = Guid.NewGuid();
        var store = _env.NewMetricsStore();
        store.RecordVisit(Day, VisitKind.New);
        store.RecordVisit(Day, VisitKind.BackWithinWeek);
        store.RecordPuzzleSeen(Day, puzzle);
        store.RecordAnswer(Day, puzzle, new AnswerCounts(true, true, 4));
        store.RecordYesterdayView(Day);
        store.RecordTwentyFourPlayer(Day);
        store.RecordTwentyFourHand(Day, solved: true, blitz: false, elapsed: TimeSpan.FromSeconds(4.2), hand: [6, 4, 1, 1], run: 3, byCards: true, wrongAttempts: 1);
        store.RecordTwentyFourHand(Day, solved: false, blitz: true, elapsed: TimeSpan.FromSeconds(12), hand: [8, 3, 8, 3]);
        store.RecordImpossibleCall(Day, right: true, blitz: false, elapsed: TimeSpan.FromSeconds(18), run: 4, hand: [1, 1, 1, 1]);
        store.RecordImpossibleCall(Day, right: false, blitz: true, elapsed: TimeSpan.FromSeconds(9), hand: [3, 8, 3, 8]);
        store.RecordBlitzGame(Day, 4, handsPlayed: 7, outcome: BlitzOutcome.TimeUp);
        store.RecordBlitzRestart(Day);
        store.RecordConfirmation(Day);
        store.RecordUnsubscribe(Day);
        store.SetSubscriberTotals(Day, 5, 2);
        store.Flush();

        var known = new HashSet<string>
        {
            "SavedAtUtc", "Days", "Visitors", "New", "BackFromYesterday", "BackWithinWeek",
            "BackAfterLonger", "YesterdayViews", "Puzzles", "Saw", "Tried", "Solved", "SolvedIn", "SolveAttempts",
            "TwentyFour", "Players", "HandsSolved", "HandsPassed", "ImpossibleRight", "ImpossibleWrong",
            "BlitzGames", "BlitzPoints", "BlitzBest", "BlitzHands", "BlitzGamesWithHands",
            "BlitzCompleted", "BlitzEndedEarly", "BlitzAbandoned", "BlitzRestarts", "BestRun",
            "Normal", "Blitz", "SolvedTimed", "SolveTimeMs", "PassedTimed", "PassTimeMs",
            "ImpossibleRightTimed", "ImpossibleRightTimeMs", "ImpossibleWrongTimed", "ImpossibleWrongTimeMs",
            "SolvedByCards", "SolvedByTyping", "SolvedWithAttempts", "FirstTrySolves", "WrongAttemptsBeforeSolve",
            "FastestSolves", "Ms", "Hand", "HardHands", "Passed",
            "Subscribers", "Confirmed",
            "Pending", "Confirmations", "Unsubscribes",
        };
        var dayKey = new Regex(@"^\d{4}-\d{2}-\d{2}$");

        void Check(JsonElement element)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.Object:
                    foreach (var property in element.EnumerateObject())
                    {
                        Assert.True(
                            known.Contains(property.Name) || dayKey.IsMatch(property.Name)
                                || property.Name == puzzle.ToString(),
                            $"Unexpected field in metrics.json: {property.Name}");
                        Check(property.Value);
                    }
                    break;
                case JsonValueKind.Array:
                    foreach (var item in element.EnumerateArray())
                    {
                        Check(item);
                    }
                    break;
                case JsonValueKind.String:
                    Assert.True(DateTime.TryParse(element.GetString(), out _),
                        $"Unexpected text in metrics.json: {element.GetString()}");
                    break;
            }
        }

        using var json = JsonDocument.Parse(File.ReadAllText(MetricsFile));
        Check(json.RootElement);
    }

    [Fact]
    public void Twenty_four_timings_split_modes_keep_top_five_fastest_and_ignore_afk_outliers()
    {
        using (var store = _env.NewMetricsStore())
        {
            var hand = new[] { 6, 4, 1, 1 };
            store.RecordTwentyFourHand(Day, solved: true, blitz: false, TimeSpan.FromSeconds(12), hand, run: 2);
            hand[0] = 9;   // mutating caller's array must not alter the saved fastest hand
            store.RecordTwentyFourHand(Day, solved: true, blitz: false, TimeSpan.FromSeconds(2.5), [3, 3, 8, 8], run: 3);
            store.RecordTwentyFourHand(Day, solved: true, blitz: false, TimeSpan.FromSeconds(8), [4, 6, 1, 1], run: 4);
            store.RecordTwentyFourHand(Day, solved: true, blitz: false, TimeSpan.FromSeconds(5), [2, 3, 4, 1], run: 5);
            store.RecordTwentyFourHand(Day, solved: true, blitz: false, TimeSpan.FromSeconds(19), [8, 3, 1, 1], run: 6);
            store.RecordTwentyFourHand(Day, solved: true, blitz: false, TimeSpan.FromMinutes(5), [1, 2, 3, 4], run: 7);   // exact 5m boundary counts
            store.RecordTwentyFourHand(Day, solved: true, blitz: false, TimeSpan.FromMinutes(5).Add(TimeSpan.FromMilliseconds(1)), [5, 5, 5, 1], run: 8);   // AFK excluded from timing
            store.RecordTwentyFourHand(Day, solved: true, blitz: false, TimeSpan.Zero, [6, 6, 6, 6], run: 1);   // zero elapsed excluded from timing

            store.RecordTwentyFourHand(Day, solved: true, blitz: true, TimeSpan.FromSeconds(1.8), [6, 6, 6, 6], run: 99);   // blitz must not change BestRun
            store.RecordTwentyFourHand(Day, solved: false, blitz: false, TimeSpan.FromSeconds(25));
            store.RecordTwentyFourHand(Day, solved: false, blitz: false, TimeSpan.FromMinutes(8));   // AFK pass excluded
            store.RecordImpossibleCall(Day, right: true, blitz: false, TimeSpan.FromSeconds(20), run: 9);
            store.RecordImpossibleCall(Day, right: false, blitz: true, TimeSpan.FromSeconds(7));
            store.RecordBlitzGame(Day, score: 5, handsPlayed: 9);
        }

        var tf = _env.NewMetricsStore().Read().Days[MetricsData.Key(Day)].TwentyFour;

        Assert.Equal(9, tf.HandsSolved);
        Assert.Equal(2, tf.HandsPassed);
        Assert.Equal(9, tf.BestRun);   // right impossible call extended normal run; blitz run 99 ignored
        Assert.Equal((1, 1, 9), (tf.BlitzGames, tf.BlitzGamesWithHands, tf.BlitzHands));

        Assert.Equal(6, tf.Normal.SolvedTimed);
        Assert.Equal(12_000 + 2_500 + 8_000 + 5_000 + 19_000 + 300_000, tf.Normal.SolveTimeMs);
        Assert.Equal(1, tf.Normal.PassedTimed);
        Assert.Equal(25_000, tf.Normal.PassTimeMs);
        Assert.Equal((1, 20_000L, 0, 0L), (tf.Normal.ImpossibleRightTimed, tf.Normal.ImpossibleRightTimeMs,
            tf.Normal.ImpossibleWrongTimed, tf.Normal.ImpossibleWrongTimeMs));

        Assert.Equal(new[] { 2_500, 5_000, 8_000, 12_000, 19_000 }, tf.Normal.FastestSolves.Select(f => f.Ms));
        Assert.Equal(new[] { 6, 4, 1, 1 }, tf.Normal.FastestSolves[3].Hand);

        Assert.Equal(1, tf.Blitz.SolvedTimed);
        Assert.Equal(1_800, tf.Blitz.SolveTimeMs);
        Assert.Equal(new[] { 1_800 }, tf.Blitz.FastestSolves.Select(f => f.Ms));
        Assert.Equal((0, 0L, 1, 7_000L), (tf.Blitz.ImpossibleRightTimed, tf.Blitz.ImpossibleRightTimeMs,
            tf.Blitz.ImpossibleWrongTimed, tf.Blitz.ImpossibleWrongTimeMs));
    }

    [Fact]
    public void Legacy_metrics_json_without_twenty_four_timings_loads_cleanly()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(MetricsFile)!);
        File.WriteAllText(MetricsFile, """
            {
              "Days": {
                "2026-12-10": {
                  "TwentyFour": {
                    "Players": 3,
                    "HandsSolved": 12,
                    "HandsPassed": 2,
                    "ImpossibleRight": 1,
                    "ImpossibleWrong": 1,
                    "BlitzGames": 2,
                    "BlitzPoints": 9,
                    "BlitzBest": 6
                  }
                }
              }
            }
            """);

        var tf = _env.NewMetricsStore().Read().Days["2026-12-10"].TwentyFour;

        Assert.Equal((2, 9, (int?)6, 0, 0), (tf.BlitzGames, tf.BlitzPoints, tf.BlitzBest, tf.BlitzHands, tf.BlitzGamesWithHands));
        Assert.Null(tf.BestRun);
        Assert.NotNull(tf.Normal);
        Assert.NotNull(tf.Blitz);
        Assert.Empty(tf.Normal.FastestSolves);
    }

    [Fact]
    public void Hard_hands_canonicalize_card_order_and_non_timing_details_still_count_on_afk_solves()
    {
        using (var store = _env.NewMetricsStore())
        {
            // Permutations of the same hand merge into one canonical sorted entry.
            store.RecordTwentyFourHand(Day, solved: false, blitz: false, TimeSpan.FromSeconds(20), [8, 3, 8, 3]);
            store.RecordImpossibleCall(Day, right: false, blitz: true, TimeSpan.FromSeconds(9), hand: [3, 8, 3, 8]);
            store.RecordImpossibleCall(Day, right: true, blitz: false, TimeSpan.FromSeconds(15), hand: [1, 1, 1, 1]);

            // AFK solve (>5m) still records card-combining and attempt counts, just not timing/fastest.
            store.RecordTwentyFourHand(Day, solved: true, blitz: false, TimeSpan.FromMinutes(10), [6, 4, 1, 1],
                byCards: true, wrongAttempts: 2);
            store.RecordTwentyFourHand(Day, solved: true, blitz: false, TimeSpan.FromSeconds(4), [6, 6, 6, 6],
                byCards: false, wrongAttempts: 0);

            // Blitz outcomes and restarts stay cleanly separated.
            store.RecordBlitzGame(Day, score: 6, handsPlayed: 8, outcome: BlitzOutcome.TimeUp);
            store.RecordBlitzGame(Day, score: 3, handsPlayed: 4, outcome: BlitzOutcome.EndedEarly);
            store.RecordBlitzGame(Day, score: 1, handsPlayed: 2, outcome: BlitzOutcome.Abandoned);
            store.RecordBlitzRestart(Day);
            store.RecordBlitzRestart(Day);
        }

        var tf = _env.NewMetricsStore().Read().Days[MetricsData.Key(Day)].TwentyFour;

        var hard = Assert.Single(tf.HardHands);
        Assert.Equal(new[] { 3, 3, 8, 8 }, hard.Hand);
        Assert.Equal((1, 1), (hard.Passed, hard.ImpossibleWrong));

        Assert.Equal((1, 1), (tf.Normal.SolvedByCards, tf.Normal.SolvedByTyping));
        Assert.Equal((2, 1, 2), (tf.Normal.SolvedWithAttempts, tf.Normal.FirstTrySolves, tf.Normal.WrongAttemptsBeforeSolve));
        Assert.Equal(1, tf.Normal.SolvedTimed);   // AFK solve excluded from timing only
        Assert.Equal((1, 0), (tf.Normal.ImpossibleRight, tf.Normal.ImpossibleWrong));
        Assert.Equal((0, 1), (tf.Blitz.ImpossibleRight, tf.Blitz.ImpossibleWrong));

        Assert.Equal((3, 1, 1, 1, 2), (tf.BlitzGames, tf.BlitzCompleted, tf.BlitzEndedEarly, tf.BlitzAbandoned, tf.BlitzRestarts));
    }

    [Fact]
    public void Hard_hands_are_capped_per_day_and_fastest_ties_keep_earlier_solves()
    {
        var store = _env.NewMetricsStore();

        // Repeatedly pass one genuinely hard hand, then pass 30 other distinct hands once each.
        for (var i = 0; i < 3; i++)
        {
            store.RecordTwentyFourHand(Day, solved: false, blitz: false, TimeSpan.FromSeconds(10), [8, 3, 8, 3]);
        }
        var added = 0;
        for (var a = 1; a <= 10 && added < 30; a++)
        {
            for (var b = a; b <= 10 && added < 30; b++)
            {
                if (a == 3 && b == 8) continue;
                store.RecordTwentyFourHand(Day, solved: false, blitz: false, TimeSpan.FromSeconds(10), [a, b, 1, 1]);
                added++;
            }
        }

        // Six solves with identical 2s time: deterministic tie-breaking keeps the first five.
        for (var c = 1; c <= 6; c++)
        {
            store.RecordTwentyFourHand(Day, solved: true, blitz: false, TimeSpan.FromSeconds(2), [c, 6, 6, 6]);
        }

        var tf = store.Read().Days[MetricsData.Key(Day)].TwentyFour;
        Assert.Equal(MetricsStore.MaxHardHandsPerDay, tf.HardHands.Count);
        Assert.Equal(new[] { 3, 3, 8, 8 }, tf.HardHands[0].Hand);
        Assert.Equal(3, tf.HardHands[0].Passed);
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, tf.Normal.FastestSolves.Select(f => f.Hand[0]));
    }

    [Fact]
    public void Explicit_null_nested_twenty_four_fields_in_json_are_handled_safely()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(MetricsFile)!);
        File.WriteAllText(MetricsFile, """
            {
              "Days": {
                "2026-10-06": {
                  "TwentyFour": {
                    "Normal": null,
                    "Blitz": { "FastestSolves": null },
                    "HardHands": [{ "Hand": null, "Passed": 1 }]
                  }
                }
              }
            }
            """);

        var store = _env.NewMetricsStore();
        store.RecordTwentyFourHand(Day, solved: true, blitz: false, TimeSpan.FromSeconds(5), [6, 6, 6, 6], byCards: true, wrongAttempts: 0);
        store.RecordTwentyFourHand(Day, solved: true, blitz: true, TimeSpan.FromSeconds(4), [6, 4, 1, 1], byCards: false, wrongAttempts: 0);
        store.RecordTwentyFourHand(Day, solved: false, blitz: false, TimeSpan.FromSeconds(9), [8, 3, 8, 3]);

        var tf = store.Read().Days[MetricsData.Key(Day)].TwentyFour;
        Assert.Equal(1, tf.Normal.SolvedTimed);
        Assert.Equal(1, tf.Blitz.SolvedTimed);
        Assert.Contains(tf.HardHands, h => h.Hand is [3, 3, 8, 8] && h.Passed == 1);
    }

    private string MetricsFile => Path.Combine(_env.ContentRootPath, "App_Data", "metrics.json");

    private static DayMetrics Today(MetricsStore store) =>
        store.Read().Days[MetricsData.Key(AppTime.Today)];
}
