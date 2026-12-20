using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>The figures admin's Site metrics section shows, worked out from the totals (PRD 16).</summary>
public class MetricsReportTests
{
    private static readonly DateOnly Today = new(2026, 10, 6);

    private readonly MetricsData _data = new();
    private readonly List<DailyRun> _history = [];
    private readonly List<BrainTeaser> _bank = [];

    private BrainTeaser Teaser(string date, string question)
    {
        var teaser = TeaserFactory.On(date, question);
        _bank.Add(teaser);
        return teaser;
    }

    private DayMetrics On(DateOnly day)
    {
        var key = MetricsData.Key(day);
        if (!_data.Days.TryGetValue(key, out var metrics))
        {
            metrics = new DayMetrics();
            _data.Days[key] = metrics;
        }
        return metrics;
    }

    private void Ran(BrainTeaser teaser, DateOnly day, bool recycled = false, int saw = 0)
    {
        _history.Add(new DailyRun { Date = day, TeaserId = teaser.Id, Recycled = recycled });
        if (saw > 0)
        {
            On(day).Puzzles[teaser.Id] = new PuzzleCounts { Saw = saw };
        }
    }

    private MetricsReport Build(MetricsRange range = MetricsRange.AllTime) =>
        MetricsReport.Build(_data, _history, _bank, Today, range);

    [Fact]
    public void Rotation_shares_follow_the_history_and_add_up_to_everything()
    {
        var a = Teaser("2026-09-01", "A");
        var b = Teaser("2026-09-02", "B");
        var c = Teaser("2026-09-03", "C");
        Ran(a, Today.AddDays(-3), saw: 10);
        Ran(b, Today.AddDays(-2), recycled: true, saw: 30);
        Ran(a, Today.AddDays(-1), recycled: true, saw: 20);
        Ran(c, Today, recycled: true, saw: 40);

        var rows = Build().Fairness.ToDictionary(r => r.TeaserId);

        Assert.Equal(new Share(2, 4), rows[a.Id].OfDays);
        Assert.Equal(new Share(30, 100), rows[a.Id].OfViewers);
        Assert.Equal(1, rows[a.Id].RecycledDays);
        Assert.Equal(new Share(1, 4), rows[b.Id].OfDays);
        Assert.Equal(4, rows.Values.Sum(r => r.OfDays.Part));
        Assert.Equal(100, rows.Values.Sum(r => r.OfViewers.Part));
        Assert.Equal(new Share(3, 4), Build().RecycledDays);
    }

    [Fact]
    public void The_longest_unseen_puzzle_comes_first_and_one_never_shown_tops_the_list()
    {
        var recent = Teaser("2026-09-01", "recent");
        var older = Teaser("2026-09-02", "older");
        var never = Teaser("2026-09-03", "never shown");
        Teaser("2026-12-25", "not due yet");   // can't have been drawn, so not listed
        Ran(older, Today.AddDays(-9));
        Ran(recent, Today.AddDays(-1));

        var rows = Build().Fairness;

        Assert.Equal(new[] { never.Id, older.Id, recent.Id }, rows.Select(r => r.TeaserId));
        Assert.Null(rows[0].LastShown);
        Assert.Equal(9, rows[1].DaysSince);
    }

    [Fact]
    public void A_new_puzzle_that_ran_ahead_of_its_date_is_listed()
    {
        // New puzzles run in date order and close up gaps (PRD 08), so one dated a week ahead can
        // run today. It ran, so it belongs in the table; one dated ahead that hasn't run doesn't.
        var early = Teaser("2026-10-13", "ran early");
        Teaser("2026-10-14", "still waiting");
        Ran(early, Today);

        var rows = Build().Fairness;

        Assert.Equal(new[] { early.Id }, rows.Select(r => r.TeaserId));
        Assert.Equal(1, rows[0].DaysShown);
    }

    [Fact]
    public void The_next_day_return_rate_divides_by_the_day_before()
    {
        On(Today.AddDays(-2)).Visitors.New = 10;
        On(Today.AddDays(-1)).Visitors.BackFromYesterday = 4;
        On(Today.AddDays(-1)).Visitors.New = 6;
        On(Today).Visitors.BackFromYesterday = 5;

        var report = Build();
        var byDay = report.Habit.ToDictionary(r => r.Day);

        Assert.Equal(new Share(4, 10), byDay[Today.AddDays(-2)].NextDayReturn);
        Assert.Equal(new Share(5, 10), byDay[Today.AddDays(-1)].NextDayReturn);
        Assert.Null(byDay[Today].NextDayReturn);   // tomorrow hasn't happened
        Assert.Equal(new Share(9, 20), report.NextDayReturn);
    }

    [Fact]
    public void Back_within_a_week_counts_yesterday_and_the_days_before_it_but_not_longer()
    {
        var visitors = On(Today).Visitors;
        visitors.New = 5;
        visitors.BackFromYesterday = 3;
        visitors.BackWithinWeek = 2;
        visitors.BackAfterLonger = 10;

        Assert.Equal(new Share(5, 20), Build().WithinWeek);
    }

    [Fact]
    public void The_range_leaves_out_older_days()
    {
        On(Today.AddDays(-7)).Visitors.New = 100;   // eight days ago counting today
        On(Today.AddDays(-6)).Visitors.New = 3;

        Assert.Equal(3, Build(MetricsRange.LastWeek).VisitorDays);
        Assert.Equal(103, Build(MetricsRange.LastMonth).VisitorDays);
    }

    [Fact]
    public void A_recycled_puzzle_adds_up_across_its_runs()
    {
        var puzzle = Teaser("2026-09-01", "twice");
        On(Today.AddDays(-20)).Puzzles[puzzle.Id] = new PuzzleCounts
        {
            Saw = 10, Tried = 8, Solved = 4, SolvedIn = [2, 1, 0, 0, 1], SolveAttempts = 2 + 2 + 9,
        };
        On(Today).Puzzles[puzzle.Id] = new PuzzleCounts
        {
            Saw = 5, Tried = 4, Solved = 2, SolvedIn = [0, 2, 0, 0, 0], SolveAttempts = 4,
        };

        var row = Assert.Single(Build().Funnel);

        Assert.Equal((15, 12, 6), (row.Saw, row.Tried, row.Solved));
        Assert.Equal(new Share(6, 12), row.SolveRate);
        Assert.Equal(new[] { 2, 3, 0, 0, 1 }, row.SolvedIn);
        Assert.Equal(17.0 / 6, row.AverageAttempts);
    }

    [Theory]
    [InlineData(7, 12, true)]
    [InlineData(19, 19, true)]
    [InlineData(10, 20, false)]
    public void Fewer_than_twenty_browsers_is_too_few_to_judge(int part, int whole, bool tooFew)
    {
        Assert.Equal(tooFew, new Share(part, whole).TooFew);
    }

    [Fact]
    public void The_list_size_is_the_latest_recorded_and_the_changes_add_up()
    {
        On(Today.AddDays(-3)).Subscribers = new SubscriberCounts { Confirmed = 8, Pending = 2, Confirmations = 1 };
        On(Today.AddDays(-1)).Subscribers = new SubscriberCounts { Confirmed = 9, Pending = 0, Confirmations = 2, Unsubscribes = 1 };
        On(Today).Visitors.New = 1;   // today has no list total yet

        var report = Build();

        Assert.Equal((9, 0, Today.AddDays(-1)), report.Subscribers);
        Assert.Equal((3, 1), (report.Confirmations, report.Unsubscribes));
    }

    [Fact]
    public void Impossible_calls_add_up_with_right_and_wrong_kept_apart()
    {
        On(Today.AddDays(-2)).TwentyFour = new TwentyFourCounts { ImpossibleRight = 2, ImpossibleWrong = 5 };
        On(Today).TwentyFour = new TwentyFourCounts { ImpossibleRight = 1, ImpossibleWrong = 3 };

        var report = Build();

        Assert.Equal((3, 8), (report.ImpossibleRight, report.ImpossibleWrong));
    }

    /// <summary>
    /// 24 Blitz over the range: games and points add up, and the best is the best of any day's. A
    /// day with no game has no best, so it can't lift a week of scores below zero to nothing.
    /// </summary>
    [Fact]
    public void Blitz_games_add_up_and_the_best_is_the_best_days()
    {
        On(Today.AddDays(-3)).TwentyFour = new TwentyFourCounts { BlitzGames = 2, BlitzPoints = -3, BlitzBest = -1 };
        On(Today.AddDays(-1)).TwentyFour = new TwentyFourCounts { HandsSolved = 4 };   // no game
        On(Today).TwentyFour = new TwentyFourCounts { BlitzGames = 1, BlitzPoints = -2, BlitzBest = -2 };

        var report = Build();

        Assert.Equal((3, -5, (int?)-1, "-1.7"),
            (report.BlitzGames, report.BlitzPoints, report.BlitzBest, report.BlitzAverage));
    }

    /// <summary>An average that rounds to nothing reads "0", never "-0" (cold review, 2026-12-05).</summary>
    [Fact]
    public void A_Blitz_average_just_below_zero_reads_0()
    {
        On(Today).TwentyFour = new TwentyFourCounts { BlitzGames = 30, BlitzPoints = -1, BlitzBest = 2 };

        Assert.Equal("0", Build().BlitzAverage);
    }

    [Fact]
    public void A_range_with_no_Blitz_game_has_no_best_or_average()
    {
        On(Today).TwentyFour = new TwentyFourCounts { HandsSolved = 3 };

        var report = Build();

        Assert.Equal((0, (int?)null, (string?)null), (report.BlitzGames, report.BlitzBest, report.BlitzAverage));
    }

    [Fact]
    public void Twenty_four_timings_aggregate_per_mode_and_keep_top_five_fastest_across_days()
    {
        On(Today.AddDays(-2)).TwentyFour = new TwentyFourCounts
        {
            BestRun = 7,
            Normal = new TwentyFourTiming
            {
                SolvedTimed = 2, SolveTimeMs = 20_000,
                PassedTimed = 1, PassTimeMs = 30_000,
                ImpossibleRightTimed = 1, ImpossibleRightTimeMs = 40_000,
                ImpossibleWrongTimed = 1, ImpossibleWrongTimeMs = 10_000,
                FastestSolves =
                [
                    new FastestSolve { Ms = 2_100, Hand = [6, 4, 1, 1] },
                    new FastestSolve { Ms = 4_500, Hand = [8, 3, 1, 1] },
                    new FastestSolve { Ms = 6_000, Hand = [2, 3, 4, 1] },
                ],
            },
            Blitz = new TwentyFourTiming
            {
                SolvedTimed = 3, SolveTimeMs = 15_000,
                FastestSolves = [new FastestSolve { Ms = 1_500, Hand = [6, 6, 6, 6] }],
            },
        };
        On(Today).TwentyFour = new TwentyFourCounts
        {
            BestRun = 11,
            Normal = new TwentyFourTiming
            {
                SolvedTimed = 2, SolveTimeMs = 40_000,
                PassedTimed = 1, PassTimeMs = 10_000,
                ImpossibleRightTimed = 1, ImpossibleRightTimeMs = 20_000,
                FastestSolves =
                [
                    new FastestSolve { Ms = 1_900, Hand = [3, 3, 8, 8] },
                    new FastestSolve { Ms = 3_000, Hand = [4, 6, 1, 1] },
                    new FastestSolve { Ms = 5_000, Hand = [1, 2, 3, 4] },
                ],
            },
            Blitz = new TwentyFourTiming
            {
                SolvedTimed = 1, SolveTimeMs = 9_000,
                ImpossibleWrongTimed = 2, ImpossibleWrongTimeMs = 14_000,
                FastestSolves = [new FastestSolve { Ms = 2_400, Hand = [2, 2, 6, 1] }],
            },
        };

        var report = Build();

        Assert.Equal(11, report.LongestRun);
        Assert.Equal(4, report.NormalTwentyFour.SolvedTimed);
        Assert.Equal(15.0, report.NormalTwentyFour.AverageSolveSeconds);
        Assert.Equal(20.0, report.NormalTwentyFour.AveragePassSeconds);
        Assert.Equal(30.0, report.NormalTwentyFour.AverageImpossibleRightSeconds);
        Assert.Equal(10.0, report.NormalTwentyFour.AverageImpossibleWrongSeconds);
        Assert.Equal((3, 70.0 / 3), (report.NormalTwentyFour.ImpossibleTimed, report.NormalTwentyFour.AverageImpossibleSeconds));
        Assert.Equal(new[] { 1_900, 2_100, 3_000, 4_500, 5_000 }, report.NormalTwentyFour.FastestSolves.Select(f => f.Ms));
        Assert.Equal(Today, report.NormalTwentyFour.FastestSolves[0].Day);
        Assert.Equal(Today.AddDays(-2), report.NormalTwentyFour.FastestSolves[1].Day);

        Assert.Equal(4, report.BlitzTwentyFour.SolvedTimed);
        Assert.Equal(6.0, report.BlitzTwentyFour.AverageSolveSeconds);
        Assert.Equal(7.0, report.BlitzTwentyFour.AverageImpossibleWrongSeconds);
        Assert.Equal(7.0, report.BlitzTwentyFour.AverageImpossibleSeconds);
        Assert.Null(report.BlitzTwentyFour.AverageImpossibleRightSeconds);
        Assert.Equal(new[] { 1_500, 2_400 }, report.BlitzTwentyFour.FastestSolves.Select(f => f.Ms));
    }

    [Fact]
    public void Blitz_average_hands_ignores_legacy_games_without_hand_counts_and_keeps_zero_hand_games()
    {
        On(Today.AddDays(-5)).TwentyFour = new TwentyFourCounts { BlitzGames = 4, BlitzPoints = 12, BlitzBest = 5 };
        On(Today).TwentyFour = new TwentyFourCounts
        {
            BlitzGames = 2, BlitzPoints = 6, BlitzBest = 6,
            BlitzGamesWithHands = 2, BlitzHands = 10,   // e.g. one 10-hand game and one 0-hand game
        };

        var report = Build();

        Assert.Equal(6, report.BlitzGames);
        Assert.Equal("5", report.BlitzAverageHands);
    }

    [Theory]
    [InlineData(1.85, "1.9s")]
    [InlineData(14.24, "14.2s")]
    [InlineData(59.94, "59.9s")]
    [InlineData(59.96, "1m 00s")]
    [InlineData(72.4, "1m 12s")]
    [InlineData(300.0, "5m 00s")]
    public void Durations_format_cleanly_in_seconds_and_minutes(double seconds, string expected)
    {
        Assert.Equal(expected, MetricsReport.FormatDuration(seconds));
    }

    [Fact]
    public void New_twenty_four_and_yesterday_metrics_aggregate_across_days()
    {
        var day1 = On(Today.AddDays(-2));
        day1.YesterdayViews = 4;
        day1.TwentyFour = new TwentyFourCounts
        {
            BlitzCompleted = 2, BlitzEndedEarly = 1, BlitzAbandoned = 1, BlitzRestarts = 3,
            Normal = new TwentyFourTiming
            {
                SolvedByCards = 3, SolvedByTyping = 1,
                ImpossibleRight = 4, ImpossibleWrong = 1,
                SolvedWithAttempts = 4, FirstTrySolves = 3, WrongAttemptsBeforeSolve = 2,
            },
            Blitz = new TwentyFourTiming
            {
                SolvedByCards = 2, SolvedByTyping = 3,
                ImpossibleRight = 1, ImpossibleWrong = 3,
                SolvedWithAttempts = 5, FirstTrySolves = 2, WrongAttemptsBeforeSolve = 5,
            },
            HardHands =
            [
                new HardHand { Hand = [8, 3, 8, 3], Passed = 2, ImpossibleWrong = 1 },
                new HardHand { Hand = [1, 3, 4, 6], Passed = 1, ImpossibleWrong = 0 },
                new HardHand { Hand = [1, 2, 7, 7], Passed = 1, ImpossibleWrong = 0 },
                new HardHand { Hand = [2, 2, 2, 9], Passed = 1, ImpossibleWrong = 0 },
                new HardHand { Hand = [1, 1, 5, 8], Passed = 1, ImpossibleWrong = 0 },
                new HardHand { Hand = [4, 4, 7, 7], Passed = 1, ImpossibleWrong = 0 },
            ],
        };

        var day2 = On(Today);
        day2.YesterdayViews = 6;
        day2.TwentyFour = new TwentyFourCounts
        {
            BlitzCompleted = 1, BlitzRestarts = 2,
            Normal = new TwentyFourTiming
            {
                SolvedByCards = 1, SolvedByTyping = 1,
                ImpossibleRight = 1, ImpossibleWrong = 0,
                SolvedWithAttempts = 2, FirstTrySolves = 1, WrongAttemptsBeforeSolve = 1,
            },
            HardHands =
            [
                new HardHand { Hand = [3, 3, 8, 8], Passed = 1, ImpossibleWrong = 2 },
                new HardHand { Hand = [1, 3, 4, 6], Passed = 0, ImpossibleWrong = 3 },
            ],
        };

        var report = Build();

        Assert.Equal(10, report.YesterdayViews);
        Assert.Equal((3, 1, 1, 5), (report.BlitzCompleted, report.BlitzEndedEarly, report.BlitzAbandoned, report.BlitzRestarts));

        Assert.Equal(new Share(4, 6), report.NormalTwentyFour.SolvedByCards);
        Assert.Equal(new Share(5, 6), report.NormalTwentyFour.ImpossibleAccuracy);
        Assert.Equal(new Share(4, 6), report.NormalTwentyFour.FirstTrySolves);
        Assert.Equal(0.5, report.NormalTwentyFour.AverageWrongAttempts);

        Assert.Equal(new Share(2, 5), report.BlitzTwentyFour.SolvedByCards);
        Assert.Equal(new Share(1, 4), report.BlitzTwentyFour.ImpossibleAccuracy);
        Assert.Equal(new Share(2, 5), report.BlitzTwentyFour.FirstTrySolves);
        Assert.Equal(1.0, report.BlitzTwentyFour.AverageWrongAttempts);

        Assert.Equal(5, report.HardestHands.Count);
        Assert.Equal(new[] { 3, 3, 8, 8 }, report.HardestHands[0].Hand);
        Assert.Equal((3, 3), (report.HardestHands[0].Passed, report.HardestHands[0].ImpossibleWrong));
        Assert.Equal(new[] { 1, 3, 4, 6 }, report.HardestHands[1].Hand);
        Assert.Equal((1, 3), (report.HardestHands[1].Passed, report.HardestHands[1].ImpossibleWrong));
    }
}
