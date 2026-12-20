using System.Reflection;
using Bunit;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.Extensions.DependencyInjection;
using OneADay.Components;
using OneADay.Components.Pages;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>The pages that count (PRD 16), and admin's Site metrics section.</summary>
public class MetricsPageTests : BunitContext
{
    private readonly TestEnvironment _env = new();
    private readonly ManualClock _clock = new();
    private readonly MetricsStore _metrics;
    private static readonly BrainTeaser Teaser = TeaserFactory.On("2026-08-12", answer: "a");

    public MetricsPageTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton(_env.NewStatsStore());
        Services.AddScoped<CurrentTeaserContext>();
        Services.AddDataProtection();
        Services.AddScoped<ProtectedLocalStorage>();
        _metrics = Services.AddMetrics(_env);
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddTwentyFour(_env);
        Services.AddGrading(_env);
        Services.AddStreaks();
    }

    private DayMetrics? Today => _metrics.Read().Days.GetValueOrDefault(MetricsData.Key(AppTime.Today));

    private IRenderedComponent<ChallengeView> Challenge(bool daily) =>
        Render<ChallengeView>(p => p.Add(c => c.Teaser, Teaser).Add(c => c.IsDaily, daily));

    private static void Answer(IRenderedComponent<ChallengeView> cut, string text)
    {
        cut.Find("textarea.cv-input").Input(text);
        cut.Find("button.oad-btn-green").Click();
    }

    [Fact]
    public void The_daily_challenge_counts_a_visitor_who_saw_tried_and_solved()
    {
        var cut = Challenge(daily: true);
        Answer(cut, "wrong");
        Answer(cut, "a");

        var day = Today!;
        Assert.Equal(1, day.Visitors.New);
        var puzzle = day.Puzzles[Teaser.Id];
        Assert.Equal((1, 1, 1), (puzzle.Saw, puzzle.Tried, puzzle.Solved));
        Assert.Equal(new[] { 0, 1, 0, 0, 0 }, puzzle.SolvedIn);
    }

    [Fact]
    public void Only_the_daily_challenge_counts()
    {
        var cut = Challenge(daily: false);
        Answer(cut, "a");

        Assert.Null(Today);
    }

    // ---- Twenty Four ---------------------------------------------------------------

    private IRenderedComponent<TwentyFour> DealtSixes()
    {
        var page = Render<TwentyFour>();
        typeof(TwentyFour).GetField("_hand", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(page.Instance, new[] { 6, 6, 6, 6 });
        page.Render();
        return page;
    }

    private static Task SubmitAnyway(IRenderedComponent<TwentyFour> page, string method = "Submit")
    {
        var handler = typeof(TwentyFour).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException($"'{method}' not found on TwentyFour — was it renamed?");
        return page.InvokeAsync(() => (Task)handler.Invoke(page.Instance, null)!);
    }

    [Fact]
    public void Opening_twenty_four_counts_nothing_until_an_answer_is_submitted()
    {
        var page = DealtSixes();
        Assert.Null(Today);

        page.Find("input.tf-input").Input("6 + 6 + 6 + 6");
        page.Find("button.oad-btn-green").Click();

        Assert.Equal(1, Today!.Visitors.New);
        Assert.Equal((1, 1), (Today!.TwentyFour.Players, Today!.TwentyFour.HandsSolved));
    }

    [Fact]
    public async Task A_solved_hand_cant_be_solved_passed_or_called_again()
    {
        // The buttons are disabled once solved, but only in the browser; these calls are what a
        // client driving the live connection could still send.
        var page = DealtSixes();
        page.Find("input.tf-input").Input("6 + 6 + 6 + 6");
        page.Find("button.oad-btn-green").Click();

        await SubmitAnyway(page);
        await SubmitAnyway(page);
        await SubmitAnyway(page, "Pass");
        await SubmitAnyway(page, "CallImpossible");

        Assert.Equal((1, 0), (Today!.TwentyFour.HandsSolved, Today!.TwentyFour.HandsPassed));
        Assert.Equal((0, 0), (Today!.TwentyFour.ImpossibleRight, Today!.TwentyFour.ImpossibleWrong));
        page.Render();
        Assert.Equal("1", page.Find(".tf-run strong").TextContent);
    }

    [Fact]
    public void An_impossible_call_counts_the_player_and_whether_it_was_right()
    {
        // A player who only ever presses Impossible still played.
        var page = DealtSixes();
        page.Find("button.tf-call").Click();

        Assert.Equal(1, Today!.Visitors.New);
        Assert.Equal((1, 0, 0, 1), (Today!.TwentyFour.Players, Today!.TwentyFour.HandsSolved,
            Today!.TwentyFour.ImpossibleRight, Today!.TwentyFour.ImpossibleWrong));
    }

    [Fact]
    public void Normal_twenty_four_records_hand_timings_fastest_cards_run_and_excludes_afk_hands()
    {
        var page = DealtSixes();
        _clock.Tick(TimeSpan.FromSeconds(12.5));
        page.Find("input.tf-input").Input("6 + 6 + 6 + 6");
        page.Find("button.oad-btn-green").Click();

        // Deal a new hand, wait 20s, wrongly call impossible on solvable 6 6 6 6.
        page.Find("button.tf-next").Click();
        typeof(TwentyFour).GetField("_hand", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(page.Instance, new[] { 6, 6, 6, 6 });
        page.Render();
        _clock.Tick(TimeSpan.FromSeconds(20));
        page.Find("button.tf-call").Click();

        // Deal a new hand, go AFK for 6 minutes, then Pass: counted as passed but excluded from timing.
        page.Find("button.tf-next").Click();
        _clock.Tick(TimeSpan.FromMinutes(6));
        page.Find("button.tf-pass").Click();

        var tf = Today!.TwentyFour;
        Assert.Equal(1, tf.BestRun);
        Assert.Equal(1, tf.Normal.SolvedTimed);
        Assert.Equal(12_500, tf.Normal.SolveTimeMs);
        Assert.Equal(new[] { 6, 6, 6, 6 }, Assert.Single(tf.Normal.FastestSolves).Hand);
        Assert.Equal((1, 20_000L), (tf.Normal.ImpossibleWrongTimed, tf.Normal.ImpossibleWrongTimeMs));
        Assert.Equal(1, tf.HandsPassed);
        Assert.Equal(0, tf.Normal.PassedTimed);
        Assert.Equal(0, tf.Blitz.SolvedTimed);
    }

    [Fact]
    public async Task Blitz_captures_hand_and_elapsed_time_before_dealing_next_hand_and_records_hands_per_game()
    {
        var page = Render<TwentyFour>(p => p.Add(c => c.Blitz, true));
        page.Find("button.tf-go").Click();
        await page.InvokeAsync(() => _clock.Tick(TimeSpan.FromSeconds(3)));

        typeof(TwentyFour).GetField("_hand", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(page.Instance, new[] { 6, 4, 1, 1 });
        page.Render();

        _clock.Tick(TimeSpan.FromSeconds(8.2));
        page.Find("input.tf-input").Input("6 * 4 * 1 * 1");
        page.Find("button.oad-btn-green").Click();

        _clock.Tick(TimeSpan.FromSeconds(5.5));
        page.Find("button.tf-pass").Click();

        page.Find("button.tf-end").Click();

        var tf = Today!.TwentyFour;
        Assert.Equal((1, 1, 2), (tf.BlitzGames, tf.BlitzGamesWithHands, tf.BlitzHands));
        Assert.Equal((0, 1, 0, 0), (tf.BlitzCompleted, tf.BlitzEndedEarly, tf.BlitzAbandoned, tf.BlitzRestarts));
        Assert.Equal(1, tf.Blitz.SolvedTimed);
        Assert.Equal(8_200, tf.Blitz.SolveTimeMs);
        Assert.Equal(new[] { 6, 4, 1, 1 }, Assert.Single(tf.Blitz.FastestSolves).Hand);
        Assert.Equal((0, 1), (tf.Blitz.SolvedByCards, tf.Blitz.SolvedByTyping));
        Assert.Equal((1, 1, 0), (tf.Blitz.SolvedWithAttempts, tf.Blitz.FirstTrySolves, tf.Blitz.WrongAttemptsBeforeSolve));
        Assert.Equal((1, 5_500L), (tf.Blitz.PassedTimed, tf.Blitz.PassTimeMs));
        Assert.Equal(0, tf.Normal.SolvedTimed);
        Assert.Null(tf.BestRun);
    }

    [Fact]
    public void Card_combining_wrong_attempts_and_hard_hands_are_recorded_from_twenty_four()
    {
        // First hand: 1 wrong typed attempt, then solved by typing.
        var page = DealtSixes();
        page.Find("input.tf-input").Input("6 + 6 + 6 - 6");
        page.Find("button.oad-btn-green").Click();
        page.Find("input.tf-input").Input("6 * 6 - 6 - 6");
        page.Find("button.oad-btn-green").Click();
        // Deal fresh hand and solve via card combining on first try.
        page.Find("button.tf-next").Click();
        typeof(TwentyFour).GetField("_hand", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(page.Instance, new[] { 6, 6, 6, 6 });
        page.Render();
        var cards = page.FindAll("button.tf-card");
        cards[0].Click();
        page.FindAll("button.tf-key")[0].Click();   // +
        page.FindAll("button.tf-card")[1].Click();  // 12
        page.FindAll("button.tf-card")[0].Click();
        page.FindAll("button.tf-key")[0].Click();   // +
        page.FindAll("button.tf-card")[1].Click();  // 18
        page.FindAll("button.tf-card")[0].Click();
        page.FindAll("button.tf-key")[0].Click();   // +
        page.FindAll("button.tf-card")[1].Click();  // 24 -> auto-judged!

        // Deal a new hand, pass [8, 3, 8, 3], then wrongly call impossible on [3, 8, 3, 8].
        page.Find("button.tf-next").Click();
        typeof(TwentyFour).GetField("_hand", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(page.Instance, new[] { 8, 3, 8, 3 });
        page.Render();
        page.Find("button.tf-pass").Click();

        typeof(TwentyFour).GetField("_hand", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(page.Instance, new[] { 3, 8, 3, 8 });
        page.Render();
        page.Find("button.tf-call").Click();

        var tf = Today!.TwentyFour;
        Assert.Equal((1, 1), (tf.Normal.SolvedByCards, tf.Normal.SolvedByTyping));
        Assert.Equal((2, 1, 1), (tf.Normal.SolvedWithAttempts, tf.Normal.FirstTrySolves, tf.Normal.WrongAttemptsBeforeSolve));
        Assert.Equal((0, 1), (tf.Normal.ImpossibleRight, tf.Normal.ImpossibleWrong));
        var hard = Assert.Single(tf.HardHands);
        Assert.Equal(new[] { 3, 3, 8, 8 }, hard.Hand);
        Assert.Equal((1, 1), (hard.Passed, hard.ImpossibleWrong));
    }

    [Fact]
    public async Task Blitz_tracks_restarts_time_up_and_abandoned_outcomes_separately()
    {
        var page = Render<TwentyFour>(p => p.Add(c => c.Blitz, true));
        page.Find("button.tf-go").Click();
        await page.InvokeAsync(() => _clock.Tick(TimeSpan.FromSeconds(3)));

        // Restart mid-game: counted as restart, not as a completed game.
        page.Find("button.tf-restart").Click();
        await page.InvokeAsync(() => _clock.Tick(TimeSpan.FromSeconds(3)));

        // Let the 5:00 clock expire: counted as full 5:00 completion.
        await page.InvokeAsync(() => _clock.Tick(TimeSpan.FromMinutes(5)));

        // Start a fresh game and dispose mid-game (tab closed): counted as abandoned.
        page.Find("button.tf-go").Click();
        await page.InvokeAsync(() => _clock.Tick(TimeSpan.FromSeconds(3)));
        await page.Instance.DisposeAsync();

        var tf = Today!.TwentyFour;
        Assert.Equal(2, tf.BlitzGames);
        Assert.Equal((1, 0, 1, 1), (tf.BlitzCompleted, tf.BlitzEndedEarly, tf.BlitzAbandoned, tf.BlitzRestarts));
    }

    [Fact]
    public async Task Blitz_records_impossible_card_combining_wrong_attempts_and_five_minute_boundary_outcomes()
    {
        var page = Render<TwentyFour>(p => p.Add(c => c.Blitz, true));

        // Disposing during the 3-2-1 countdown counts no Blitz game at all.
        page.Find("button.tf-go").Click();
        await page.Instance.DisposeAsync();
        Assert.Null(Today);

        // Fresh page: exercise Blitz right/wrong Impossible, wrong attempt + card-combining solve,
        // and Restart/EndEarly/Dispose arriving after 5:00 (all must classify as TimeUp, once).
        page = Render<TwentyFour>(p => p.Add(c => c.Blitz, true));
        page.Find("button.tf-go").Click();
        await page.InvokeAsync(() => _clock.Tick(TimeSpan.FromSeconds(3)));

        // Wrongly call impossible on solvable [3, 8, 3, 8] after 7s.
        typeof(TwentyFour).GetField("_hand", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(page.Instance, new[] { 3, 8, 3, 8 });
        page.Render();
        _clock.Tick(TimeSpan.FromSeconds(7));
        page.Find("button.tf-call").Click();

        // Rightly call impossible on unsolvable [1, 1, 1, 1] after 11s.
        typeof(TwentyFour).GetField("_hand", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(page.Instance, new[] { 1, 1, 1, 1 });
        page.Render();
        _clock.Tick(TimeSpan.FromSeconds(11));
        page.Find("button.tf-call").Click();

        // Wrong card-combining final card (6+6+6-6 = 12), then Undo/StartOver and solve by combining cards after 9s.
        typeof(TwentyFour).GetField("_hand", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(page.Instance, new[] { 6, 6, 6, 6 });
        page.Render();
        _clock.Tick(TimeSpan.FromSeconds(9));
        page.FindAll("button.tf-card")[0].Click();
        page.FindAll("button.tf-key")[0].Click();   // +
        page.FindAll("button.tf-card")[1].Click();  // 12
        page.FindAll("button.tf-card")[0].Click();
        page.FindAll("button.tf-key")[0].Click();   // +
        page.FindAll("button.tf-card")[1].Click();  // 18
        page.FindAll("button.tf-card")[0].Click();
        page.FindAll("button.tf-key")[1].Click();   // -
        page.FindAll("button.tf-card")[1].Click();  // 12 (wrong!)
        page.Find("button.tf-start-over").Click();
        page.FindAll("button.tf-card")[0].Click();
        page.FindAll("button.tf-key")[0].Click();   // +
        page.FindAll("button.tf-card")[1].Click();  // 12
        page.FindAll("button.tf-card")[0].Click();
        page.FindAll("button.tf-key")[0].Click();   // +
        page.FindAll("button.tf-card")[1].Click();  // 18
        page.FindAll("button.tf-card")[0].Click();
        page.FindAll("button.tf-key")[0].Click();   // +
        page.FindAll("button.tf-card")[1].Click();  // 24 (solved by cards after 1 wrong try!)

        // Advance past 5:00 without firing the timer tick, then invoke DisposeAsync: must count as TimeUp, not Abandoned.
        _clock.Skip(TimeSpan.FromMinutes(5));
        await page.Instance.DisposeAsync();

        // Second game: Restart arriving after 5:00 must record TimeUp (never a Restart).
        var lateRestart = Render<TwentyFour>(p => p.Add(c => c.Blitz, true));
        lateRestart.Find("button.tf-go").Click();
        await lateRestart.InvokeAsync(() => _clock.Tick(TimeSpan.FromSeconds(3)));
        _clock.Skip(TimeSpan.FromMinutes(5));
        lateRestart.Find("button.tf-restart").Click();
        await lateRestart.Instance.DisposeAsync();   // already ended -> no double count

        var tf = Today!.TwentyFour;
        Assert.Equal(2, tf.BlitzGames);
        Assert.Equal((2, 0, 0, 0), (tf.BlitzCompleted, tf.BlitzEndedEarly, tf.BlitzAbandoned, tf.BlitzRestarts));
        Assert.Equal((1, 1), (tf.Blitz.ImpossibleRight, tf.Blitz.ImpossibleWrong));
        Assert.Equal((1, 11_000L, 1, 7_000L), (tf.Blitz.ImpossibleRightTimed, tf.Blitz.ImpossibleRightTimeMs,
            tf.Blitz.ImpossibleWrongTimed, tf.Blitz.ImpossibleWrongTimeMs));
        Assert.Equal((1, 0), (tf.Blitz.SolvedByCards, tf.Blitz.SolvedByTyping));
        Assert.Equal((1, 0, 1), (tf.Blitz.SolvedWithAttempts, tf.Blitz.FirstTrySolves, tf.Blitz.WrongAttemptsBeforeSolve));
        Assert.Equal(9_000, tf.Blitz.SolveTimeMs);
        Assert.Equal(new[] { 6, 6, 6, 6 }, Assert.Single(tf.Blitz.FastestSolves).Hand);
        var hard = Assert.Single(tf.HardHands);
        Assert.Equal(new[] { 3, 3, 8, 8 }, hard.Hand);
        Assert.Equal((0, 1), (hard.Passed, hard.ImpossibleWrong));
    }

    [Fact]
    public void Normal_right_impossible_call_extends_best_run_and_records_timing_and_timed_pass_records_timing()
    {
        var page = Render<TwentyFour>();
        typeof(TwentyFour).GetField("_hand", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(page.Instance, new[] { 1, 1, 1, 1 });
        page.Render();
        _clock.Tick(TimeSpan.FromSeconds(14));
        page.Find("button.tf-call").Click();

        page.Find("button.tf-next").Click();
        _clock.Tick(TimeSpan.FromSeconds(19));
        page.Find("button.tf-pass").Click();

        var tf = Today!.TwentyFour;
        Assert.Equal(1, tf.BestRun);
        Assert.Equal((1, 14_000L), (tf.Normal.ImpossibleRightTimed, tf.Normal.ImpossibleRightTimeMs));
        Assert.Equal((1, 19_000L), (tf.Normal.PassedTimed, tf.Normal.PassTimeMs));
    }

    [Fact]
    public void Yesterday_page_counts_views_once_per_day_only_when_a_previous_teaser_exists()
    {
        // Only today's teaser exists (no prior day in schedule): opening /yesterday must count nothing.
        _env.SeedTeasers(TeaserFactory.On(AppTime.Today.ToString("yyyy-MM-dd"), answer: "a"));
        var store = _env.NewTeaserStore();
        var rotation = _env.NewRotationStore();
        Services.AddSingleton(store);
        Services.AddSingleton(rotation);
        Services.AddSingleton(new DailySchedule(store, rotation));

        Render<Yesterday>();
        Assert.Null(Today);

        // Once a prior teaser exists, live views count once per browser per day without inflating Visitors.
        var yesterdayTeaser = TeaserFactory.On(AppTime.Today.AddDays(-1).ToString("yyyy-MM-dd"), answer: "b");
        _env.SeedTeasers(yesterdayTeaser, Teaser);
        var populatedStore = _env.NewTeaserStore();
        var populatedRotation = _env.NewRotationStore();
        populatedRotation.RecordScheduled(AppTime.Today.AddDays(-1), yesterdayTeaser.Id);

        using var second = new BunitContext();
        second.JSInterop.Mode = JSRuntimeMode.Loose;
        var secondMetrics = second.Services.AddMetrics(_env);
        second.Services.AddSingleton(populatedStore);
        second.Services.AddSingleton(populatedRotation);
        second.Services.AddSingleton(new DailySchedule(populatedStore, populatedRotation));

        second.Render<Yesterday>();
        second.Render<Yesterday>();   // reload same day

        var day = secondMetrics.Read().Days[MetricsData.Key(AppTime.Today)];
        Assert.Equal(1, day.YesterdayViews);
        Assert.Equal(0, day.Visitors.Total);
    }

    // ---- admin's section -----------------------------------------------------------

    [Fact]
    public void The_admin_section_shows_every_percentage_with_its_count()
    {
        _env.SeedTeasers(Teaser);
        var rotation = _env.NewRotationStore();
        rotation.RecordScheduled(AppTime.Today.AddDays(-1), Teaser.Id);
        Services.AddSingleton(_env.NewTeaserStore());
        Services.AddSingleton(rotation);

        var yesterday = AppTime.Today.AddDays(-1);
        for (var i = 0; i < 12; i++)
        {
            _metrics.RecordVisit(yesterday, VisitKind.New);
        }
        for (var i = 0; i < 7; i++)
        {
            _metrics.RecordVisit(AppTime.Today, VisitKind.BackFromYesterday);
        }

        var panel = Render<MetricsPanel>();

        Assert.Contains("58%", panel.Markup);              // 7 of 12 came back the next day
        Assert.Contains("· 7 of 12", panel.Markup);
        // On the figure itself — the explanatory note above the tables says it too.
        Assert.Contains(panel.FindAll(".mx-share .mx-few"), few => few.TextContent == "too few to judge");
        Assert.Contains(Teaser.Question, panel.Markup);    // listed under rotation fairness
    }

    [Fact]
    public void With_no_counts_the_admin_section_says_so()
    {
        _env.SeedTeasers(Teaser);
        Services.AddSingleton(_env.NewTeaserStore());
        Services.AddSingleton(_env.NewRotationStore());

        var panel = Render<MetricsPanel>();

        Assert.Contains("No counts saved yet", panel.Markup);
        Assert.Contains("Nothing counted in this range yet", panel.Markup);
        Assert.Contains("deploy/pull-live-data.sh", panel.Markup);
    }

    [Fact]
    public void The_admin_section_shows_split_normal_and_blitz_twenty_four_timings_and_fastest_hands()
    {
        _env.SeedTeasers(Teaser);
        Services.AddSingleton(_env.NewTeaserStore());
        Services.AddSingleton(_env.NewRotationStore());

        _metrics.RecordYesterdayView(AppTime.Today);
        _metrics.RecordTwentyFourPlayer(AppTime.Today);
        _metrics.RecordTwentyFourHand(AppTime.Today, solved: true, blitz: false, TimeSpan.FromSeconds(14.2), [6, 4, 1, 1], run: 6, byCards: true, wrongAttempts: 1);
        _metrics.RecordImpossibleCall(AppTime.Today, right: true, blitz: false, TimeSpan.FromSeconds(22.5), run: 7);
        _metrics.RecordTwentyFourHand(AppTime.Today, solved: false, blitz: false, TimeSpan.FromSeconds(18.0), [8, 3, 8, 3]);
        _metrics.RecordTwentyFourHand(AppTime.Today, solved: true, blitz: true, TimeSpan.FromSeconds(3.1), [6, 6, 6, 6], byCards: false, wrongAttempts: 0);
        _metrics.RecordBlitzGame(AppTime.Today, score: 8, handsPlayed: 11, outcome: BlitzOutcome.TimeUp);
        _metrics.RecordBlitzRestart(AppTime.Today);

        var panel = Render<MetricsPanel>();

        Assert.Contains("Yesterday's solution views", panel.Markup);
        Assert.Contains("Normal 24", panel.Markup);
        Assert.Contains("24 Blitz", panel.Markup);
        Assert.Contains("Longest normal run", panel.Markup);
        Assert.Contains("Average hands per game", panel.Markup);
        Assert.Contains("Solved by combining cards", panel.Markup);
        Assert.Contains("Solved on first try", panel.Markup);
        Assert.Contains("Impossible accuracy", panel.Markup);
        Assert.Contains("1 full 5:00", panel.Markup);
        Assert.Contains("1 restart", panel.Markup);
        Assert.Contains("Hardest hands", panel.Markup);
        Assert.Contains("3 3 8 8", panel.Markup);
        // No nested .mx-share spans, and avg wrong appears before the too-few-to-judge pill.
        Assert.Empty(panel.FindAll(".mx-share .mx-share"));
        var avgWrongAt = panel.Markup.IndexOf("1.0 avg wrong", StringComparison.Ordinal);
        var pillAfterAvg = panel.Markup.IndexOf("too few to judge", avgWrongAt, StringComparison.Ordinal);
        Assert.True(avgWrongAt > 0 && pillAfterAvg > avgWrongAt);
        Assert.Contains("14.2s", panel.Markup);
        Assert.Contains("22.5s", panel.Markup);
        Assert.Contains("18.0s", panel.Markup);
        Assert.Contains("3.1s", panel.Markup);
        Assert.Contains("6 4 1 1", panel.Markup);
        Assert.Contains("6 6 6 6", panel.Markup);
        Assert.Contains("11", panel.Markup);
    }

    protected override void Dispose(bool disposing)
    {
        _env.Dispose();
        base.Dispose(disposing);
    }
}
