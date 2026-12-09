using Bunit;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// Streaks (PRD 12): days in a row with an answer sent, right or wrong; the best run; days played
/// and solved; the week of marks; and what the page says about them.
/// </summary>
public class StreakTests
{
    private static readonly DateOnly Monday = new(2026, 12, 7);

    private static Streak TriedOn(params DateOnly[] days) =>
        days.Aggregate(new Streak(), (streak, day) => streak.Answer(day, correct: false));

    private static Streak SolvedOn(params DateOnly[] days) =>
        days.Aggregate(new Streak(), (streak, day) => streak.Answer(day, correct: true));

    private static DayMark[] Marks(Streak streak, DateOnly day) => streak.Week(day).Select(d => d.Mark).ToArray();

    private const DayMark F = DayMark.FirstTry, S = DayMark.Solved, T = DayMark.Tried, M = DayMark.Missed;

    // ---- the rules ------------------------------------------------------------------

    [Fact]
    public void A_wrong_answer_plays_the_day()
    {
        // Any answer keeps the streak (author's decision, 2026-12-07): a hard day needn't break it.
        Assert.Equal(new Streak { LastPlayed = Monday, Current = 1, Longest = 1, DaysPlayed = 1, PlayedWeek = 1 }, TriedOn(Monday));
    }

    [Fact]
    public void A_right_first_answer_plays_the_day_and_marks_it_solved_at_the_first_try()
    {
        Assert.Equal(
            new Streak { LastPlayed = Monday, Current = 1, Longest = 1, DaysPlayed = 1, TotalSolved = 1, PlayedWeek = 1, SolvedWeek = 1, FirstTryWeek = 1 },
            SolvedOn(Monday));
        Assert.True(SolvedOn(Monday).SolvedFirstTry(Monday));
    }

    [Fact]
    public void A_right_answer_after_a_wrong_one_that_day_is_solved_but_not_at_the_first_try()
    {
        var streak = TriedOn(Monday).Answer(Monday, correct: true);

        Assert.Equal(
            new Streak { LastPlayed = Monday, Current = 1, Longest = 1, DaysPlayed = 1, TotalSolved = 1, PlayedWeek = 1, SolvedWeek = 1 },
            streak);
        Assert.False(streak.SolvedFirstTry(Monday));
        Assert.False(TriedOn(Monday).SolvedFirstTry(Monday));
    }

    [Fact]
    public void The_first_answer_of_each_new_day_can_be_a_first_try_again()
    {
        // A wrong day, then a right first answer the day after and after a gap.
        var streak = TriedOn(Monday).Answer(Monday.AddDays(1), correct: true).Answer(Monday.AddDays(3), correct: true);

        Assert.Equal([M, M, M, T, F, M, F], Marks(streak, Monday.AddDays(3)));
        Assert.False(streak.SolvedFirstTry(Monday.AddDays(2)));   // no answer that day
    }

    [Fact]
    public void Each_day_in_a_row_adds_one_whether_solved_or_not()
    {
        var streak = TriedOn(Monday).Answer(Monday.AddDays(1), correct: true).Answer(Monday.AddDays(2), correct: false);

        Assert.Equal((3, 3, 3, 1), (streak.Current, streak.Longest, streak.DaysPlayed, streak.TotalSolved));
        Assert.Equal(Monday.AddDays(2), streak.LastPlayed);
    }

    [Fact]
    public void Days_in_a_row_run_on_over_the_new_year()
    {
        var streak = TriedOn(new DateOnly(2026, 12, 31), new DateOnly(2027, 1, 1));

        Assert.Equal(2, streak.Current);
    }

    [Fact]
    public void A_day_with_no_answer_starts_the_run_again_and_keeps_the_best_and_the_totals()
    {
        var streak = SolvedOn(Monday, Monday.AddDays(1), Monday.AddDays(2), Monday.AddDays(4));

        Assert.Equal((1, 3, 4, 4), (streak.Current, streak.Longest, streak.DaysPlayed, streak.TotalSolved));

        streak = streak.Answer(Monday.AddDays(5), correct: false);
        Assert.Equal((2, 3, 5, 4), (streak.Current, streak.Longest, streak.DaysPlayed, streak.TotalSolved));
    }

    [Fact]
    public void More_answers_the_same_day_add_no_day_and_a_solve_counts_once()
    {
        // Solving again is intended (PRD 01). It just isn't another day, or another solve.
        var tried = TriedOn(Monday, Monday.AddDays(1));
        Assert.Same(tried, tried.Answer(Monday.AddDays(1), correct: false));

        var solved = tried.Answer(Monday.AddDays(1), correct: true);
        Assert.Equal((2, 2, 1), (solved.Current, solved.DaysPlayed, solved.TotalSolved));
        Assert.Same(solved, solved.Answer(Monday.AddDays(1), correct: true));
        Assert.Same(solved, solved.Answer(Monday.AddDays(1), correct: false));
    }

    [Fact]
    public void A_day_answered_late_counts_for_its_own_day_whatever_order_the_tabs_were_answered_in()
    {
        // Tuesday's page left open overnight, answered after another tab played Wednesday's: it
        // counts as if answered on the day (author's decision, 2026-12-07), filling the gap.
        var (tuesday, wednesday) = (Monday.AddDays(1), Monday.AddDays(2));

        Assert.Equal(TriedOn(Monday, tuesday, wednesday), TriedOn(Monday, wednesday).Answer(tuesday, correct: false));
        Assert.Equal(SolvedOn(Monday, tuesday, wednesday), SolvedOn(Monday, wednesday).Answer(tuesday, correct: true));

        // A gap it doesn't close still makes a run of its own, and the best run counts it.
        var thursday = Monday.AddDays(3);
        var late = TriedOn(Monday, thursday).Answer(tuesday, correct: false);
        Assert.Equal(TriedOn(Monday, tuesday, thursday), late);
        Assert.Equal((1, 2, 3), (late.Current, late.Longest, late.DaysPlayed));
    }

    [Fact]
    public void A_day_answered_late_is_a_first_try_only_if_its_first_answer_was_right()
    {
        var (tuesday, wednesday) = (Monday.AddDays(1), Monday.AddDays(2));

        var streak = TriedOn(wednesday).Answer(tuesday, correct: false).Answer(tuesday, correct: true);

        Assert.Equal([M, M, M, M, M, S, T], Marks(streak, wednesday));
        Assert.True(TriedOn(wednesday).Answer(tuesday, correct: true).SolvedFirstTry(tuesday));
    }

    [Fact]
    public void A_day_already_played_or_older_than_the_week_changes_nothing_when_answered_late()
    {
        var streak = SolvedOn(Monday, Monday.AddDays(1));
        Assert.Same(streak, streak.Answer(Monday, correct: false));
        Assert.Same(streak, streak.Answer(Monday, correct: true));

        // Six days back is the week's first day; seven is gone from it, so there's nowhere to count it.
        var aWeekOn = TriedOn(Monday.AddDays(6));
        Assert.Equal([T, M, M, M, M, M, T], Marks(aWeekOn.Answer(Monday, correct: false), Monday.AddDays(6)));
        var later = TriedOn(Monday.AddDays(7));
        Assert.Same(later, later.Answer(Monday, correct: true));
        Assert.False(later.Answer(Monday, correct: true).Played(Monday));
        var muchLater = TriedOn(Monday.AddDays(32), Monday.AddDays(33));
        Assert.Same(muchLater, muchLater.Answer(Monday, correct: true));
    }

    [Fact]
    public void A_right_answer_on_a_day_already_tried_marks_it_solved_even_after_the_next_day_was_played()
    {
        // Monday tried, Tuesday played in another tab, then Monday's page left open is solved.
        var streak = TriedOn(Monday, Monday.AddDays(1)).Answer(Monday, correct: true);

        Assert.Equal([M, M, M, M, M, S, T], Marks(streak, Monday.AddDays(1)));
        Assert.Equal((2, 2, 1), (streak.Current, streak.DaysPlayed, streak.TotalSolved));
    }

    // ---- the week of marks ------------------------------------------------------------

    [Fact]
    public void The_week_shows_each_day_solved_at_the_first_try_solved_tried_or_without_an_answer_oldest_first()
    {
        var streak = new Streak()
            .Answer(Monday, correct: true)
            .Answer(Monday.AddDays(1), correct: false)
            .Answer(Monday.AddDays(3), correct: false)
            .Answer(Monday.AddDays(3), correct: true)
            .Answer(Monday.AddDays(4), correct: false);

        var week = streak.Week(Monday.AddDays(4));

        Assert.Equal(Monday.AddDays(-2), week[0].Day);
        Assert.Equal(Monday.AddDays(4), week[^1].Day);
        Assert.Equal([M, M, F, T, M, S, T], week.Select(d => d.Mark));
    }

    [Fact]
    public void The_week_moves_on_with_the_days_and_forgets_what_falls_out_of_it()
    {
        var streak = SolvedOn(Monday).Answer(Monday.AddDays(6), correct: false);
        Assert.Equal([F, M, M, M, M, M, T], Marks(streak, Monday.AddDays(6)));

        streak = streak.Answer(Monday.AddDays(7), correct: false);   // Monday falls out
        Assert.Equal([M, M, M, M, M, T, T], Marks(streak, Monday.AddDays(7)));
        Assert.Equal((0b11, 0, 0), (streak.PlayedWeek, streak.SolvedWeek, streak.FirstTryWeek));   // and nothing of it is kept

        // A long gap leaves only today. 33 days, past the 32 an int's shift wraps at.
        streak = streak.Answer(Monday.AddDays(40), correct: true);
        Assert.Equal([M, M, M, M, M, M, F], Marks(streak, Monday.AddDays(40)));
        streak = streak.Answer(Monday.AddDays(73), correct: false);
        Assert.Equal([M, M, M, M, M, M, T], Marks(streak, Monday.AddDays(73)));
        streak = SolvedOn(Monday, Monday.AddDays(1)).Answer(Monday.AddDays(34), correct: true);
        Assert.Equal([M, M, M, M, M, M, F], Marks(streak, Monday.AddDays(34)));

        // Exactly 32: an int shifted by 32 is shifted by nothing, so it would keep every old mark.
        streak = SolvedOn(Monday, Monday.AddDays(1)).Answer(Monday.AddDays(33), correct: false);
        Assert.Equal([M, M, M, M, M, M, T], Marks(streak, Monday.AddDays(33)));
        Assert.Equal((1, 0, 0), (streak.PlayedWeek, streak.SolvedWeek, streak.FirstTryWeek));
    }

    [Fact]
    public void The_week_on_a_day_after_the_last_played_shows_those_days_without_answers()
    {
        // The puzzle's day leads the week; days after the last answer have none.
        var streak = SolvedOn(Monday, Monday.AddDays(1));

        Assert.Equal([M, M, M, F, F, M, M], Marks(streak, Monday.AddDays(3)));
        Assert.Equal([M, M, M, M, M, M, M], Marks(new Streak(), Monday));
    }

    public static TheoryData<string, string> Weeks => new()
    {
        { "tried, tried", "Last 7 days: 2 tried." },
        { "tried, solved later", "Last 7 days: 1 solved, 1 tried." },
        { "tried, first try", "Last 7 days: 1 solved first try, 1 tried." },
        { "first try, first try, solved later", "Last 7 days: 2 solved first try, 1 solved." },
    };

    [Theory]
    [MemberData(nameof(Weeks))]
    public void A_screen_reader_hears_the_week_summed_up(string days, string summary)
    {
        var streak = days switch
        {
            "tried, tried" => TriedOn(Monday.AddDays(-3), Monday),
            "tried, solved later" => TriedOn(Monday.AddDays(-3), Monday).Answer(Monday, correct: true),
            "tried, first try" => TriedOn(Monday.AddDays(-3)).Answer(Monday, correct: true),
            _ => SolvedOn(Monday.AddDays(-2), Monday.AddDays(-1)).Answer(Monday, correct: false).Answer(Monday, correct: true),
        };

        Assert.Equal(summary, streak.WeekSummary(Monday));
    }

    // ---- what the page says ---------------------------------------------------------

    [Theory]
    [InlineData(1, 1, 1, "Your first one solved! Come back tomorrow and that's a streak.")]
    [InlineData(6, 9, 20, "6 days in a row. Your best is 9.")]
    [InlineData(9, 9, 20, "9 days in a row, your best yet!")]
    [InlineData(2, 2, 2, "2 days in a row, your best yet!")]
    [InlineData(1, 9, 23, "Welcome back! That's 23 days played. Your best run is 9 days in a row.")]
    [InlineData(1, 1, 2, "Welcome back! That's 2 days played. Come back tomorrow and that's a streak.")]
    [InlineData(1234, 1234, 1500, "1,234 days in a row, your best yet!")]
    public void The_line_after_a_solve(int current, int longest, int played, string line)
    {
        var streak = new Streak { LastPlayed = Monday, Current = current, Longest = longest, DaysPlayed = played };

        Assert.Equal(line, streak.SolvedLine());
    }

    [Theory]
    [InlineData(1, 1, 1, "That's day one. Come back tomorrow and that's a streak.")]
    [InlineData(6, 9, 20, "Streak kept: 6 days in a row.")]
    [InlineData(1, 9, 23, "Welcome back! That's 23 days played.")]
    [InlineData(1500, 1500, 1500, "Streak kept: 1,500 days in a row.")]
    public void The_line_under_the_box_before_a_solve(int current, int longest, int played, string line)
    {
        var streak = new Streak { LastPlayed = Monday, Current = current, Longest = longest, DaysPlayed = played };

        Assert.Equal(line, streak.KeptLine());
    }

    // ---- keeping it -----------------------------------------------------------------

    /// <summary>Real time to wait for what should be over at once, so a broken limit fails rather than hangs.</summary>
    private static readonly TimeSpan NoLongerThan = TimeSpan.FromSeconds(10);

    private static StreakKeeper Keeper(InMemoryStreakStorage storage, ManualClock? clock = null) =>
        new(storage, clock ?? new ManualClock(), NullLogger<StreakKeeper>.Instance);

    [Fact]
    public async Task An_answer_is_saved_and_the_saved_streak_returned()
    {
        var storage = new InMemoryStreakStorage { Streak = SolvedOn(Monday) };
        var clock = new ManualClock();

        var counted = await Keeper(storage, clock).AnsweredAsync(Monday.AddDays(1), correct: false);

        Assert.Equal(2, counted?.Streak.Current);
        Assert.Equal(counted?.Streak, storage.Streak);
        Assert.Empty(clock.Running);   // its time limit stops with it
    }

    [Fact]
    public async Task Nothing_stored_is_a_first_day()
    {
        var storage = new InMemoryStreakStorage();

        var counted = await Keeper(storage).AnsweredAsync(Monday, correct: true);

        Assert.Equal(SolvedOn(Monday), counted?.Streak);
        Assert.Equal(1, storage.Writes);
    }

    [Fact]
    public async Task An_answer_that_changes_nothing_saves_nothing()
    {
        var storage = new InMemoryStreakStorage { Streak = SolvedOn(Monday) };

        var counted = await Keeper(storage).AnsweredAsync(Monday, correct: false);

        Assert.Equal(SolvedOn(Monday), counted?.Streak);
        Assert.Equal(0, storage.Writes);
    }

    [Fact]
    public async Task Only_the_answer_that_wins_the_days_star_is_told_so()
    {
        var storage = new InMemoryStreakStorage();
        var keeper = Keeper(storage);

        Assert.True((await keeper.AnsweredAsync(Monday, correct: true))?.WonFirstTry);
        Assert.False((await keeper.AnsweredAsync(Monday, correct: true))?.WonFirstTry);   // solving again: the star was already there
        Assert.False((await keeper.AnsweredAsync(Monday.AddDays(1), correct: false))?.WonFirstTry);
        Assert.False((await keeper.AnsweredAsync(Monday.AddDays(1), correct: true))?.WonFirstTry);   // after a wrong answer
        Assert.True((await keeper.AnsweredAsync(Monday.AddDays(2), correct: true))?.WonFirstTry);
    }

    [Fact]
    public async Task A_page_older_than_the_week_shows_no_streak_and_saves_nothing()
    {
        // Any line would be wrong: "That's day one" to someone who played yesterday.
        var storage = new InMemoryStreakStorage { Streak = TriedOn(Monday.AddDays(7)) };

        Assert.Null(await Keeper(storage).AnsweredAsync(Monday, correct: true));
        Assert.Equal(0, storage.Writes);
    }

    [Fact]
    public void A_browser_is_given_five_seconds_to_reply()
    {
        // "Checking" shows meanwhile, so it mustn't be long (PRD 12).
        Assert.Equal(TimeSpan.FromSeconds(5), StreakKeeper.Patience);
    }

    [Fact]
    public async Task A_browser_that_never_replies_to_the_reading_is_given_up_on_and_nothing_is_saved()
    {
        var hold = new TaskCompletionSource();
        var storage = new InMemoryStreakStorage { Streak = SolvedOn(Monday), HoldReads = hold };
        var clock = new ManualClock();

        var answering = Keeper(storage, clock).AnsweredAsync(Monday.AddDays(1), correct: false);
        Assert.False(answering.IsCompleted);
        Assert.Equal(StreakKeeper.Patience, clock.Running.Single().DueTime);

        clock.Tick(StreakKeeper.Patience);
        Assert.Null(await answering.WaitAsync(NoLongerThan));

        hold.SetResult();   // the reply comes after all: too late to save anything from
        await Task.Yield();
        Assert.Equal(0, storage.Writes);
    }

    [Fact]
    public async Task A_browser_that_never_finishes_saving_is_given_up_on()
    {
        var storage = new InMemoryStreakStorage { Streak = SolvedOn(Monday), HoldWrites = new TaskCompletionSource() };
        var clock = new ManualClock();

        var answering = Keeper(storage, clock).AnsweredAsync(Monday.AddDays(1), correct: false);
        Assert.False(answering.IsCompleted);

        clock.Tick(StreakKeeper.Patience);
        Assert.Null(await answering.WaitAsync(NoLongerThan));
    }

    public static TheoryData<Exception> Failures => new()
    {
        new JSDisconnectedException("gone"),
        new JSException("storage blocked"),
        new InvalidOperationException("no live connection"),
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task A_streak_that_cant_be_read_is_none_and_nothing_is_saved(Exception failure)
    {
        var storage = new InMemoryStreakStorage { FailWith = failure };

        Assert.Null(await Keeper(storage).AnsweredAsync(Monday, correct: true));
        Assert.Equal(0, storage.Writes);
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task A_streak_that_cant_be_saved_isnt_shown(Exception failure)
    {
        // Shown, it would promise a count that won't be there tomorrow.
        var storage = new InMemoryStreakStorage { Streak = SolvedOn(Monday), FailWritesWith = failure };

        Assert.Null(await Keeper(storage).AnsweredAsync(Monday.AddDays(1), correct: false));
    }
}

/// <summary>The streak in the browser's real, encrypted storage (PRD 12).</summary>
public class StreakStorageTests : BunitContext
{
    private ProtectedStreakStorage Storage()
    {
        Services.AddDataProtection();
        JSInterop.Mode = JSRuntimeMode.Loose;
        return new ProtectedStreakStorage(new ProtectedLocalStorage(
            Services.GetRequiredService<IJSRuntime>(),
            Services.GetRequiredService<IDataProtectionProvider>()));
    }

    [Fact]
    public async Task A_saved_streak_reads_back_whole_under_its_own_key()
    {
        var storage = Storage();
        var streak = new Streak { LastPlayed = new DateOnly(2026, 12, 7), Current = 6, Longest = 9, DaysPlayed = 20, TotalSolved = 12, PlayedWeek = 0b1110111, SolvedWeek = 0b0100101, FirstTryWeek = 0b0000101 };

        await storage.WriteAsync(streak);

        var saved = Assert.Single(JSInterop.Invocations["localStorage.setItem"]);
        Assert.Equal("oad-streak", saved.Arguments[0]);
        Assert.DoesNotContain("Longest", (string)saved.Arguments[1]!);   // encrypted, so nobody can write themselves a longer one
        JSInterop.Setup<string>("localStorage.getItem", _ => true).SetResult((string)saved.Arguments[1]!);
        Assert.Equal(streak, await storage.ReadAsync());
    }

    [Fact]
    public async Task A_streak_this_server_cant_read_is_none()
    {
        // After the key ring is rotated, restored or moved: a new solver, not a broken page.
        var storage = Storage();
        JSInterop.Setup<string>("localStorage.getItem", _ => true).SetResult("this is not a protected value");

        Assert.Null(await storage.ReadAsync());
    }
}
