using System.Reflection;
using System.Text.RegularExpressions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using OneADay.Components;
using OneADay.Components.Pages;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// The streak on the challenge page (PRD 12): counted when the daily challenge is solved, and
/// shown in the solve dialog and in the block that stays once it's closed.
/// </summary>
public class StreakPageTests : BunitContext
{
    /// <summary>Noon on 13 November 2026, Pacific Time.</summary>
    private static readonly DateOnly Today = new(2026, 11, 13);

    private static readonly BrainTeaser Teaser = TeaserFactory.On("2026-08-12", answer: "a");

    private readonly TestEnvironment _env = new();
    private readonly ManualClock _clock = new();
    private readonly InMemoryStreakStorage _storage;
    private readonly InMemoryNoteStorage _note = new();

    public StreakPageTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;   // confetti and the nudge's storage
        Services.AddSingleton<TimeProvider>(_clock);   // before AddGrading, which adds the system clock only if there's none
        Services.AddSingleton(_env.NewStatsStore());
        Services.AddScoped<CurrentTeaserContext>();
        Services.AddDataProtection();
        Services.AddScoped<ProtectedLocalStorage>();
        Services.AddMetrics(_env, _note);
        Services.AddGrading(_env);
        _storage = Services.AddStreaks();
    }

    private IRenderedComponent<ChallengeView> Challenge(bool daily = true) =>
        Render<ChallengeView>(p => p.Add(c => c.Teaser, Teaser).Add(c => c.IsDaily, daily));

    private static void Answer(IRenderedComponent<ChallengeView> cut, string text)
    {
        cut.Find("textarea.cv-input").Input(text);
        cut.Find("button.oad-btn-green").Click();
    }

    private static string? DialogLine(IRenderedComponent<ChallengeView> cut) =>
        cut.FindAll(".cv-solved .cv-solved-streak").SingleOrDefault()?.TextContent.Trim();

    private static string? StayingLine(IRenderedComponent<ChallengeView> cut) =>
        cut.FindAll(".cv-next .cv-next-streak").SingleOrDefault()?.TextContent.Trim();

    private static string? BoxLine(IRenderedComponent<ChallengeView> cut) =>
        cut.FindAll(".cv-answer .cv-kept .cv-kept-line").SingleOrDefault()?.TextContent.Trim();

    /// <summary>The marks of the week inside <paramref name="where"/>, oldest first, by their class.</summary>
    private static string[] Week(IRenderedComponent<ChallengeView> cut, string where) =>
        cut.Find($"{where} .sw").QuerySelectorAll(".sw-mark")
            .Select(m => m.ClassList.Single(c => c != "sw-mark").Replace("sw-", "")).ToArray();

    [Fact]
    public void A_first_solve_is_welcomed_and_kept()
    {
        var cut = Challenge();
        Answer(cut, "a");

        Assert.Equal("Your first one solved! Come back tomorrow and that's a streak.", DialogLine(cut));
        Assert.Equal(new Streak { LastPlayed = Today, Current = 1, Longest = 1, DaysPlayed = 1, TotalSolved = 1, PlayedWeek = 1, SolvedWeek = 1, FirstTryWeek = 1 }, _storage.Streak);
    }

    [Fact]
    public void Solving_the_day_after_adds_one_and_the_line_stays_once_the_dialog_closes()
    {
        _storage.Streak = new Streak { LastPlayed = Today.AddDays(-1), Current = 5, Longest = 9, DaysPlayed = 20, PlayedWeek = 0b11, SolvedWeek = 0b10 };
        var cut = Challenge();

        Answer(cut, "a");
        Assert.Equal("6 days in a row. Your best is 9.", DialogLine(cut));
        Assert.Equal(["missed", "missed", "missed", "missed", "solved", "tried", "firsttry"], Week(cut, ".cv-solved"));

        cut.Find(".cv-solved-close").Click();
        Assert.Empty(cut.FindAll(".cv-solved"));
        Assert.Equal("6 days in a row. Your best is 9.", StayingLine(cut));
        Assert.Equal(["missed", "missed", "missed", "missed", "solved", "tried", "firsttry"], Week(cut, ".cv-next"));
        Assert.Equal(6, _storage.Streak!.Current);
    }

    [Fact]
    public void Coming_back_to_solve_again_shows_the_streak_but_counts_no_more()
    {
        Answer(Challenge(), "a");
        var again = Challenge();   // a fresh page: the answer box is open again, as intended

        Answer(again, "a");

        Assert.Equal("Your first one solved! Come back tomorrow and that's a streak.", DialogLine(again));
        Assert.Equal((1, 1), (_storage.Streak!.TotalSolved, _storage.Writes));
    }

    [Fact]
    public void A_wrong_answer_keeps_the_streak_and_says_so_under_the_box_until_a_solve_moves_it()
    {
        // Any answer keeps the streak (author's decision, 2026-12-07).
        _storage.Streak = new Streak { LastPlayed = Today.AddDays(-1), Current = 5, Longest = 9, DaysPlayed = 20, PlayedWeek = 1, SolvedWeek = 1 };
        var cut = Challenge();

        Answer(cut, "wrong");
        Assert.Equal("Streak kept: 6 days in a row.", BoxLine(cut));
        Assert.Equal(["missed", "missed", "missed", "missed", "missed", "solved", "tried"], Week(cut, ".cv-kept"));
        Assert.Equal((6, 21, 0), (_storage.Streak!.Current, _storage.Streak.DaysPlayed, _storage.Streak.TotalSolved));

        Answer(cut, "a");
        Assert.Null(BoxLine(cut));
        Assert.Equal("6 days in a row. Your best is 9.", DialogLine(cut));
        Assert.Equal(["missed", "missed", "missed", "missed", "missed", "solved", "solved"], Week(cut, ".cv-solved"));
        Assert.Equal((6, 21, 1), (_storage.Streak!.Current, _storage.Streak.DaysPlayed, _storage.Streak.TotalSolved));
    }

    private static string? Badge(IRenderedComponent<ChallengeView> cut, string where) =>
        cut.FindAll($"{where} .cv-firsttry").SingleOrDefault()?.TextContent.Trim();

    [Fact]
    public void A_solve_at_the_first_try_gets_a_gold_star_and_a_badge_that_stay_once_the_dialog_closes()
    {
        // A bit more bling for a first-try solve (author's request, 2026-12-07).
        var cut = Challenge();
        Answer(cut, "a");

        Assert.Equal("First try!", Badge(cut, ".cv-solved"));
        Assert.Equal("firsttry", Week(cut, ".cv-solved")[^1]);
        Assert.Equal("true", cut.Find(".cv-solved .cv-firsttry-star").GetAttribute("aria-hidden"));   // drawn, so not read out
        Assert.Contains("First try!", cut.Find("#cv-solved-result").TextContent);   // what the dialog is described by
        Assert.Contains("sw-today", Assert.Single(cut.FindAll(".cv-solved .sw-fresh")).ClassList);   // today's star pops in, in the dialog
        Assert.Empty(cut.FindAll(".cv-next .sw-fresh"));   // and not again in the block behind it

        cut.Find(".cv-solved-close").Click();
        Assert.Equal("First try!", Badge(cut, ".cv-next"));
        Assert.Equal("firsttry", Week(cut, ".cv-next")[^1]);
    }

    [Fact]
    public void A_solve_after_a_wrong_answer_gets_the_check_and_no_badge()
    {
        var cut = Challenge();
        Answer(cut, "wrong");
        Answer(cut, "a");

        Assert.Null(Badge(cut, ".cv-solved"));
        Assert.Null(Badge(cut, ".cv-next"));
        Assert.Equal("solved", Week(cut, ".cv-solved")[^1]);
        Assert.Equal(0, _storage.Streak!.FirstTryWeek);
    }

    [Fact]
    public void Solving_again_in_more_tries_keeps_the_days_star_but_gets_no_badge()
    {
        // The star is the day's; the badge is this solve's, so it must agree with "Solved in 2 attempts".
        Answer(Challenge(), "a");
        var again = Challenge();

        Answer(again, "wrong");
        Answer(again, "a");

        Assert.Null(Badge(again, ".cv-solved"));
        Assert.Equal("firsttry", Week(again, ".cv-solved")[^1]);
    }

    [Fact]
    public void A_fresh_page_after_a_wrong_answer_earns_no_badge_by_solving_at_once()
    {
        // The page counts one attempt; this browser's record knows the day's first answer was wrong.
        var cut = Challenge();
        Answer(cut, "wrong");
        var reloaded = Challenge();

        Answer(reloaded, "a");

        Assert.Contains("Solved in 1 attempt.", reloaded.Find(".cv-solved-sub").TextContent);
        Assert.Null(Badge(reloaded, ".cv-solved"));
        Assert.Equal("solved", Week(reloaded, ".cv-solved")[^1]);
    }

    [Fact]
    public void Solving_again_later_the_same_day_gets_no_badge_and_the_star_doesnt_pop_again()
    {
        // A first-try solve in the morning; in the evening a reload, a wrong answer, and another
        // reload solved at once. The badge and the pop belong to the answer that won the star.
        Answer(Challenge(), "a");
        var evening = Challenge();
        Answer(evening, "wrong");

        Assert.Equal("firsttry", Week(evening, ".cv-kept")[^1]);
        Assert.Empty(evening.FindAll(".sw-fresh"));   // under "Not quite", the star sits still

        var again = Challenge();
        Answer(again, "a");

        Assert.Contains("Solved in 1 attempt.", again.Find(".cv-solved-sub").TextContent);
        Assert.Null(Badge(again, ".cv-solved"));
        Assert.Null(Badge(again, ".cv-next"));
        Assert.Equal("firsttry", Week(again, ".cv-solved")[^1]);
        Assert.Empty(again.FindAll(".sw-fresh"));
    }

    [Fact]
    public void A_star_won_on_the_pages_second_attempt_gets_no_badge_beside_it()
    {
        // The first answer couldn't be kept, so the record takes the second for the day's first.
        // The badge would sit beside "Solved in 2 attempts", so it's left out, and the pop with it.
        _storage.FailWith = new JSException("storage blocked");
        var cut = Challenge();
        Answer(cut, "wrong");
        _storage.FailWith = null;

        Answer(cut, "a");

        Assert.Contains("Solved in 2 attempts.", cut.Find(".cv-solved-sub").TextContent);
        Assert.Null(Badge(cut, ".cv-solved"));
        Assert.Empty(cut.FindAll(".sw-fresh"));
    }

    [Fact]
    public void A_page_left_open_counts_for_its_own_day_after_the_next_days_was_played()
    {
        // Yesterday and tomorrow played in other tabs; today's page, left open, is answered last.
        _storage.Streak = new Streak().Answer(Today.AddDays(-1), correct: false).Answer(Today.AddDays(1), correct: false);
        var cut = Challenge();

        Answer(cut, "wrong");

        Assert.Equal("Streak kept: 3 days in a row.", BoxLine(cut));
        Assert.Equal(["missed", "missed", "missed", "missed", "missed", "tried", "tried"], Week(cut, ".cv-kept"));
    }

    [Fact]
    public void A_page_older_than_the_week_shows_no_streak_rather_than_a_wrong_one()
    {
        _storage.Streak = new Streak().Answer(Today.AddDays(7), correct: false);
        var cut = Challenge();

        Answer(cut, "a");

        Assert.Contains("Correct!", cut.Find(".cv-feedback").TextContent);
        Assert.Null(DialogLine(cut));
        Assert.Empty(cut.FindAll(".sw, .cv-firsttry"));
        Assert.Equal(0, _storage.Writes);
    }

    [Fact]
    public void A_first_wrong_answer_is_day_one()
    {
        var cut = Challenge();

        Answer(cut, "wrong");
        Answer(cut, "also wrong");

        Assert.Equal("That's day one. Come back tomorrow and that's a streak.", BoxLine(cut));
        Assert.Equal(new Streak { LastPlayed = Today, Current = 1, Longest = 1, DaysPlayed = 1, PlayedWeek = 1 }, _storage.Streak);
        Assert.Equal(1, _storage.Writes);
    }

    [Fact]
    public void The_week_is_one_picture_to_a_screen_reader()
    {
        var cut = Challenge();
        Answer(cut, "wrong");

        var week = cut.Find(".cv-kept .sw");
        Assert.Equal("img", week.GetAttribute("role"));
        Assert.Equal("Last 7 days: 1 tried.", week.GetAttribute("aria-label"));
        Assert.All(week.Children, day => Assert.Equal("true", day.GetAttribute("aria-hidden")));   // the summary, not the day names
        Assert.Equal(["Sat", "Sun", "Mon", "Tue", "Wed", "Thu", "Fri"], week.QuerySelectorAll(".sw-name").Select(n => n.TextContent));
        Assert.Equal("Fri", week.QuerySelector(".sw-today .sw-name")!.TextContent);   // 13 November 2026
    }

    [Fact]
    public void A_new_puzzle_on_the_page_starts_without_the_last_ones_streak()
    {
        var cut = Challenge();
        Answer(cut, "wrong");
        Assert.NotNull(BoxLine(cut));

        cut.Render(p => p.Add(c => c.Teaser, TeaserFactory.On("2026-08-13", answer: "b")));

        Assert.Empty(cut.FindAll(".cv-kept"));
    }

    [Fact]
    public void Only_the_daily_challenge_counts()
    {
        // Only the home page shows this page, as the daily challenge; anything else that shows it
        // later, without IsDaily, mustn't count.
        var cut = Challenge(daily: false);

        Answer(cut, "wrong");
        Answer(cut, "a");

        Assert.Contains("Correct!", cut.Find(".cv-feedback").TextContent);
        Assert.Null(_storage.Streak);
        Assert.Empty(cut.FindAll(".cv-solved-streak, .cv-next-streak, .cv-kept, .sw"));
    }

    [Fact]
    public void Solved_just_past_midnight_the_puzzle_counts_for_its_own_day()
    {
        _clock.Now = new DateTimeOffset(2026, 11, 14, 7, 59, 0, TimeSpan.Zero);   // 11:59pm on the 13th, Pacific
        var cut = Challenge();

        _clock.Skip(TimeSpan.FromMinutes(2));
        Answer(cut, "a");

        Assert.Equal(Today, _storage.Streak!.LastPlayed);
    }

    private static FieldInfo Field(string name) =>
        typeof(ChallengeView).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)
        ?? throw new InvalidOperationException($"'{name}' not found on ChallengeView: was it renamed?");

    private string[] Focused() =>
        JSInterop.Invocations.Where(i => i.Identifier == "Blazor._internal.domWrapper.focus")
            .Select(i => ((ElementReference)i.Arguments[0]!).Id).ToArray();

    /// <summary>
    /// The solve waits on the browser for the streak, and the page redraws meanwhile, before the
    /// dialog. The browser's word on that redraw can come in after the solve has asked for the
    /// dialog; focusing it then, before it's drawn, threw and took the page down (found by hand,
    /// 2026-12-06). bUnit confirms each render at once, so the late word is called here directly.
    /// </summary>
    [Fact]
    public async Task A_render_confirmed_before_the_dialog_is_drawn_doesnt_focus_it_too_soon()
    {
        var cut = Challenge();
        Field("_showSolved").SetValue(cut.Instance, true);         // the solve has asked for the dialog...
        Field("_focusSolvedDialog").SetValue(cut.Instance, true);
        var afterRender = typeof(ChallengeView).GetMethod("OnAfterRenderAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;

        await cut.InvokeAsync(() => (Task)afterRender.Invoke(cut.Instance, [false])!);   // ...and word of an earlier render comes in

        Assert.Empty(Focused());
        cut.Render();   // the dialog is drawn
        var dialog = (ElementReference)Field("_solvedDialog").GetValue(cut.Instance)!;
        Assert.Equal([dialog.Id], Focused());
    }

    [Fact]
    public async Task A_new_puzzles_dialog_is_focused_once_drawn_not_the_last_ones()
    {
        // The last dialog's element is gone once a new puzzle comes, and focusing it would throw.
        var cut = Challenge();
        Answer(cut, "a");
        var first = (ElementReference)Field("_solvedDialog").GetValue(cut.Instance)!;
        Assert.Equal([first.Id], Focused());
        cut.Render(p => p.Add(c => c.Teaser, TeaserFactory.On("2026-08-13", answer: "b")));
        Field("_showSolved").SetValue(cut.Instance, true);
        Field("_focusSolvedDialog").SetValue(cut.Instance, true);
        var afterRender = typeof(ChallengeView).GetMethod("OnAfterRenderAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;

        await cut.InvokeAsync(() => (Task)afterRender.Invoke(cut.Instance, [false])!);

        Assert.Equal([first.Id], Focused());
        cut.Render();
        var second = (ElementReference)Field("_solvedDialog").GetValue(cut.Instance)!;
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal([first.Id, second.Id], Focused());
    }

    [Fact]
    public void The_puzzle_counts_for_the_day_the_page_that_chose_it_says()
    {
        // Home picks the puzzle by its day and passes the day on, so the two can't straddle midnight.
        var christmas = new DateOnly(2026, 12, 25);
        var cut = Render<ChallengeView>(p => p.Add(c => c.Teaser, Teaser).Add(c => c.IsDaily, true).Add(c => c.Day, christmas));

        Answer(cut, "a");

        Assert.Equal(christmas, _storage.Streak!.LastPlayed);
        Assert.Equal("Friday, December 25", cut.Find(".cv-day").TextContent);
    }

    [Fact]
    public void The_home_page_passes_on_the_day_it_chose_the_puzzle_for()
    {
        // The clock here says 13 November; Home goes by AppTime, and its day is the one that counts.
        _env.SeedTeasers(TeaserFactory.On(AppTime.Today.ToString("yyyy-MM-dd"), answer: "a"));
        Services.AddSingleton(_env.NewTeaserStore());
        Services.AddSingleton(_env.NewRotationStore());
        Services.AddSingleton<DailySchedule>();
        var home = Render<Home>();

        home.Find("textarea.cv-input").Input("a");
        home.Find("button.oad-btn-green").Click();

        Assert.NotEqual(Today, AppTime.Today);
        Assert.Equal(AppTime.Today, _storage.Streak!.LastPlayed);
    }

    [Fact]
    public void The_dialog_is_described_by_the_attempts_and_the_streak()
    {
        // So a screen reader landing on the dialog hears more than "Correct!".
        var cut = Challenge();
        Answer(cut, "a");

        var described = cut.Find(".cv-solved").GetAttribute("aria-describedby");
        var result = cut.Find($"#{described}").TextContent;
        Assert.Contains("Solved in 1 attempt.", result);
        Assert.Contains("Your first one solved!", result);
    }

    // ---- while the browser is asked for the streak ------------------------------------

    private static Task SubmitAnyway(IRenderedComponent<ChallengeView> cut)
    {
        var handler = typeof(ChallengeView).GetMethod("CheckAnswer", BindingFlags.NonPublic | BindingFlags.Instance)!;
        return cut.InvokeAsync(() => (Task)handler.Invoke(cut.Instance, null)!);
    }

    private Task Send(IRenderedComponent<ChallengeView> cut, string text)
    {
        cut.Find("textarea.cv-input").Input(text);
        return cut.Find("button.oad-btn-green").ClickAsync(new());
    }

    [Fact]
    public async Task While_the_streak_is_read_the_answer_is_still_checking_and_a_second_send_counts_nothing()
    {
        var hold = _storage.HoldReads = new TaskCompletionSource();
        var cut = Challenge();

        var sending = Send(cut, "a");
        Assert.Equal("Checking…", cut.Find("button.oad-btn-green").TextContent.Trim());
        Assert.Empty(cut.FindAll(".cv-solved, .cv-next"));   // nothing drawn yet that the line would pop into
        await SubmitAnyway(cut);
        await cut.InvokeAsync(hold.SetResult);
        await sending;

        Assert.Equal("Your first one solved! Come back tomorrow and that's a streak.", DialogLine(cut));
        Assert.Equal(new StatsSnapshot(1, 1), Services.GetRequiredService<StatsStore>().Get(Teaser.Id));
        Assert.Equal(1, _storage.Writes);
    }

    [Fact]
    public async Task A_browser_that_stops_replying_holds_the_answer_up_five_seconds_at_most()
    {
        // A connection dropped mid-read may never bring the reply.
        _storage.HoldReads = new TaskCompletionSource();
        var cut = Challenge();

        var sending = Send(cut, "wrong");
        Assert.Equal("Checking…", cut.Find("button.oad-btn-green").TextContent.Trim());
        await cut.InvokeAsync(() => _clock.Tick(StreakKeeper.Patience));
        await sending.WaitAsync(TimeSpan.FromSeconds(10));   // a broken limit fails rather than hangs

        Assert.Equal("Submit answer", cut.Find("button.oad-btn-green").TextContent.Trim());
        Assert.Contains("Not quite", cut.Find(".cv-feedback").TextContent);
        Assert.Null(BoxLine(cut));
    }

    [Fact]
    public async Task The_dialog_is_drawn_before_the_confetti_and_the_counting_finish()
    {
        var hold = _storage.HoldReads = new TaskCompletionSource();
        var confetti = JSInterop.SetupVoid("oadCelebrate");   // waits until it's told to finish
        var cut = Challenge();

        var sending = Send(cut, "a");
        await cut.InvokeAsync(hold.SetResult);

        Assert.Equal("Your first one solved! Come back tomorrow and that's a streak.", DialogLine(cut));
        Assert.False(sending.IsCompleted);
        await cut.InvokeAsync(() => confetti.SetVoidResult());
        await sending;
    }

    [Fact]
    public async Task Leaving_while_the_streak_is_read_starts_no_timer_and_no_confetti()
    {
        // A countdown started after the page went would reload whatever page is open at midnight.
        var hold = _storage.HoldReads = new TaskCompletionSource();
        var cut = Challenge();
        var page = cut.Instance;

        var sending = Send(cut, "a");
        await DisposeComponentsAsync();
        await Renderer.Dispatcher.InvokeAsync(hold.SetResult);
        await sending;

        Assert.Null(Field("_countdownTimer").GetValue(page));
        Assert.DoesNotContain(JSInterop.Invocations, i => i.Identifier == "oadCelebrate");
        Assert.Equal(new StatsSnapshot(1, 1), Services.GetRequiredService<StatsStore>().Get(Teaser.Id));   // the answer still counts
    }

    [Fact]
    public async Task Leaving_while_the_solve_is_counted_brings_no_confetti_to_the_next_page()
    {
        var cut = Challenge();
        var hold = _note.HoldWrites = new TaskCompletionSource();   // the metrics note, saved after the dialog opens

        var sending = Send(cut, "a");
        Assert.Single(cut.FindAll(".cv-solved"));
        await DisposeComponentsAsync();
        await Renderer.Dispatcher.InvokeAsync(hold.SetResult);
        await sending;

        Assert.DoesNotContain(JSInterop.Invocations, i => i.Identifier == "oadCelebrate");
    }

    [Fact]
    public async Task A_new_puzzle_arriving_while_an_answer_is_checked_isnt_solved_by_it()
    {
        var hold = _storage.HoldReads = new TaskCompletionSource();
        var cut = Challenge();
        var next = TeaserFactory.On("2026-08-13", answer: "b");

        var sending = Send(cut, "a");
        cut.Render(p => p.Add(c => c.Teaser, next));
        await cut.InvokeAsync(hold.SetResult);
        await sending;

        Assert.Empty(cut.FindAll(".cv-solved, .cv-next, .cv-feedback, .cv-kept"));
        Assert.Null(cut.Find("textarea.cv-input").GetAttribute("disabled"));
        Assert.Equal(new StatsSnapshot(1, 1), Services.GetRequiredService<StatsStore>().Get(Teaser.Id));
        Assert.Equal(new StatsSnapshot(0, 0), Services.GetRequiredService<StatsStore>().Get(next.Id));
    }

    // ---- the stylesheet ------------------------------------------------------------------

    private static string WeekCss() =>
        File.ReadAllText(Path.Combine(RepoFiles.Root, "OneADay", "Components", "StreakWeek.razor.css"));

    private static string Rule(string css, string selector) =>
        Regex.Match(css, @"(?m)^" + Regex.Escape(selector) + @"\s*\{([^}]*)\}").Groups[1].Value;

    [Fact]
    public void The_week_narrows_to_fit_a_small_phone_rather_than_running_past_the_box()
    {
        // Seven days at full width need about 261px; under the box on a 320px phone there are 219.
        var day = Rule(WeekCss(), ".sw-day");

        Assert.Contains("flex: 0 1 1.9rem;", day);
        Assert.Contains("min-width: 0;", day);
    }

    [Fact]
    public void Only_a_star_just_won_moves()
    {
        var css = WeekCss();

        Assert.Matches(@"animation:\s*sw-pop\b", Rule(css, ".sw-fresh .sw-firsttry"));
        Assert.Matches(@"animation:\s*sw-glint\b", Rule(css, ".sw-fresh .sw-firsttry::after"));
        Assert.Equal(2, Regex.Matches(css, @"animation:\s*sw-").Count);   // nothing else sets them going
    }

    [Fact]
    public void A_streak_that_cant_be_kept_leaves_it_out_and_the_solve_goes_on()
    {
        _storage.FailWith = new JSException("storage blocked");
        var cut = Challenge();

        Answer(cut, "a");

        Assert.Single(cut.FindAll(".cv-solved"));
        Assert.Single(cut.FindAll(".cv-solved .cv-next-timer"));
        Assert.Null(DialogLine(cut));
        Assert.Null(StayingLine(cut));
    }
}
