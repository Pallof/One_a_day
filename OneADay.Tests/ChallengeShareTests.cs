using Bunit;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.Extensions.DependencyInjection;
using OneADay.Components;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// "Challenge a friend" on the Challenge of the day (OAD-42, PRD 12): "Phone a friend" under the box
/// once a guess is wrong, and "Challenge a friend" in the Correct dialog and the block that stays.
/// Fixed words and the home page only, never the question, the answer or a guess (author's
/// decisions, 2026-12-09).
/// </summary>
public class ChallengeShareTests : BunitContext
{
    private const string Question = "Which zebrafinch question is this?";
    private const string RightAnswer = "marmalade";
    private const string Solution = "Because quokkas say so.";
    private const string WrongGuess = "pumpernickel";

    private static readonly DateOnly Today = new(2026, 11, 13);

    private static readonly BrainTeaser Teaser =
        TeaserFactory.On("2026-08-12", question: Question, answer: RightAnswer, hint: "Think of toast.", solution: Solution);

    private readonly TestEnvironment _env = new();
    private readonly ManualClock _clock = new();
    private readonly InMemoryStreakStorage _streak;

    public ChallengeShareTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddSingleton(_env.NewStatsStore());
        Services.AddScoped<CurrentTeaserContext>();
        Services.AddDataProtection();
        Services.AddScoped<ProtectedLocalStorage>();
        Services.AddMetrics(_env, new InMemoryNoteStorage());
        Services.AddGrading(_env);
        _streak = Services.AddStreaks();
    }

    private IRenderedComponent<ChallengeView> Challenge(bool daily = true) =>
        Render<ChallengeView>(p => p.Add(c => c.Teaser, Teaser).Add(c => c.IsDaily, daily).Add(c => c.Day, Today));

    private static void Answer(IRenderedComponent<ChallengeView> cut, string text)
    {
        cut.Find("textarea.cv-input").Input(text);
        cut.Find("button.oad-btn-green").Click();
    }

    /// <summary>Each share button on the page, or inside <paramref name="where"/>: what it says, sends and links to.</summary>
    private static (string Label, string? Text, string? Url)[] Shares(IRenderedComponent<ChallengeView> cut, string? where = null) =>
        cut.FindAll(where is null ? ".sh button" : $"{where} .sh button")
            .Select(b => (b.TextContent.Trim(), b.GetAttribute("data-share-text"), b.GetAttribute("data-share-url")))
            .ToArray();

    /// <summary>Everything every share button on the page would send.</summary>
    private static string Sent(IRenderedComponent<ChallengeView> cut) =>
        string.Join("\n", cut.FindAll(".sh button").Select(b => b.GetAttribute("data-share-text") + " " + b.GetAttribute("data-share-url")));

    [Fact]
    public void Nothing_to_share_before_an_answer()
    {
        var cut = Challenge();

        Assert.Empty(cut.FindAll(".sh"));
    }

    [Fact]
    public void A_wrong_answer_brings_Phone_a_friend_under_the_box()
    {
        var cut = Challenge();

        Answer(cut, WrongGuess);

        Assert.Equal([("Phone a friend", "Today's Stumpty challenge has me stumped. Can you solve it?", "http://localhost/")],
            Shares(cut, ".cv-answer"));
        Assert.Single(cut.FindAll(".sh"));   // and nothing else yet
    }

    [Fact]
    public async Task Phone_a_friend_waits_for_the_answer_to_be_judged_wrong()
    {
        // The check can take seconds (the browser's streak, or Jev); "stumped" mustn't show over a
        // first answer that turns out right.
        var hold = _streak.HoldReads = new TaskCompletionSource();
        var cut = Challenge();

        cut.Find("textarea.cv-input").Input(RightAnswer);
        var sending = cut.Find("button.oad-btn-green").ClickAsync(new());
        Assert.Equal("Checking…", cut.Find("button.oad-btn-green").TextContent.Trim());
        Assert.Empty(cut.FindAll(".sh"));
        await cut.InvokeAsync(hold.SetResult);
        await sending;
        Assert.Empty(Shares(cut, ".cv-answer"));
        Assert.Equal(2, Shares(cut).Length);   // solved: the dialog's and the block's
    }

    [Fact]
    public async Task Once_a_wrong_answer_is_judged_Phone_a_friend_stays_while_the_next_is_checked()
    {
        var cut = Challenge();
        Answer(cut, WrongGuess);
        var hold = _streak.HoldReads = new TaskCompletionSource();

        cut.Find("textarea.cv-input").Input(RightAnswer);
        var sending = cut.Find("button.oad-btn-green").ClickAsync(new());
        Assert.Equal("Checking…", cut.Find("button.oad-btn-green").TextContent.Trim());
        Assert.Equal(["Phone a friend"], Shares(cut, ".cv-answer").Select(s => s.Label));   // no flicker
        await cut.InvokeAsync(hold.SetResult);
        await sending;
        Assert.Empty(Shares(cut, ".cv-answer"));
    }

    [Fact]
    public void A_new_puzzle_starts_without_Phone_a_friend()
    {
        // Midnight brings the next puzzle to a page left open: nothing has been tried on it yet.
        var cut = Challenge();
        Answer(cut, WrongGuess);
        Assert.Single(cut.FindAll(".sh"));

        cut.Render(p => p.Add(c => c.Teaser, TeaserFactory.On("2026-08-13", question: "Another?", answer: "b")));

        Assert.Equal("Another?", cut.Find(".cv-question-text").TextContent.Trim());
        Assert.Empty(cut.FindAll(".sh"));
    }

    [Fact]
    public void A_solve_brings_Challenge_a_friend_in_the_dialog_under_the_result_and_in_the_block_that_stays()
    {
        _streak.Streak = new Streak { LastPlayed = Today, Current = 1, Longest = 1, DaysPlayed = 1, PlayedWeek = 1 };   // tried earlier today
        var cut = Challenge();

        Answer(cut, RightAnswer);

        var solved = (Label: "Challenge a friend", Text: "I solved today's Stumpty challenge. Can you?", Url: "http://localhost/");
        Assert.Equal([solved], Shares(cut, ".cv-solved"));
        Assert.Contains("oad-btn-green", cut.Find(".cv-solved .sh button").ClassList);
        // Above the solution, which can push the dialog's last buttons out of a laptop's sight.
        var dialog = cut.Find(".cv-solved").OuterHtml;
        var share = dialog.IndexOf("Challenge a friend", StringComparison.Ordinal);
        var solution = dialog.IndexOf(Solution, StringComparison.Ordinal);
        Assert.True(share >= 0 && solution >= 0 && share < solution,
            $"The dialog's share button ({share}) should come before the solution ({solution}).");
        Assert.Equal([solved], Shares(cut, ".cv-next"));
        Assert.Empty(Shares(cut, ".cv-answer"));   // Phone a friend has gone with the box

        cut.Find(".cv-solved-close").Click();
        Assert.Equal([solved], Shares(cut));
    }

    [Fact]
    public void A_first_try_says_so_and_only_with_the_badge()
    {
        var cut = Challenge();

        Answer(cut, RightAnswer);

        Assert.Single(cut.FindAll(".cv-solved .cv-firsttry"));
        Assert.All(Shares(cut), s => Assert.Equal("I solved today's Stumpty challenge on my first try. Can you?", s.Text));
        Assert.Equal(2, Shares(cut).Length);
    }

    [Fact]
    public void A_solve_after_a_wrong_answer_is_no_first_try()
    {
        var cut = Challenge();

        Answer(cut, WrongGuess);
        Answer(cut, RightAnswer);

        Assert.Empty(cut.FindAll(".cv-firsttry"));
        Assert.All(Shares(cut), s => Assert.Equal("I solved today's Stumpty challenge. Can you?", s.Text));
        Assert.Equal(2, Shares(cut).Length);
    }

    [Fact]
    public void Solving_again_the_same_day_in_one_answer_is_no_first_try()
    {
        // This browser solved it earlier today, then came back: one answer on this page, but not its first.
        _streak.Streak = new Streak { LastPlayed = Today, Current = 1, Longest = 1, DaysPlayed = 1, TotalSolved = 1, PlayedWeek = 1, SolvedWeek = 1, FirstTryWeek = 1 };
        var cut = Challenge();

        Answer(cut, RightAnswer);

        Assert.Empty(cut.FindAll(".cv-firsttry"));
        Assert.All(Shares(cut), s => Assert.Equal("I solved today's Stumpty challenge. Can you?", s.Text));
    }

    [Fact]
    public void Nothing_shared_spoils_the_puzzle_or_gives_away_a_guess()
    {
        var cut = Challenge();
        Answer(cut, WrongGuess);
        var stumped = Sent(cut);
        Answer(cut, RightAnswer);
        var solved = Sent(cut);

        foreach (var sent in new[] { stumped, solved })
        {
            Assert.NotEqual("", sent);
            foreach (var secret in new[] { "zebrafinch", RightAnswer, "quokkas", "toast", WrongGuess, Teaser.Id.ToString(), "2026-08-12" })
            {
                Assert.DoesNotContain(secret, sent, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public void Every_link_is_the_home_page_never_a_page_per_day()
    {
        var cut = Challenge();
        Answer(cut, WrongGuess);
        var links = Shares(cut).Select(s => s.Url).ToList();
        Answer(cut, RightAnswer);
        links.AddRange(Shares(cut).Select(s => s.Url));

        Assert.Equal(3, links.Count);
        Assert.All(links, url => Assert.Equal("http://localhost/", url));
    }

    [Fact]
    public void A_challenge_that_isnt_the_days_has_nothing_to_share()
    {
        // The words say "today's"; only the daily page uses them.
        var cut = Challenge(daily: false);

        Answer(cut, WrongGuess);
        Assert.Empty(cut.FindAll(".sh"));
        Answer(cut, RightAnswer);
        Assert.Empty(cut.FindAll(".sh"));
    }

    protected override void Dispose(bool disposing)
    {
        _env.Dispose();
        base.Dispose(disposing);
    }
}
