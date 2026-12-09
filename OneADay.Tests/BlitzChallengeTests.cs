using System.Reflection;
using System.Text.RegularExpressions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using OneADay.Components.Pages;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// "Challenge a friend" on 24 Blitz (OAD-42, PRD 07): after a game of 1 or more, a button that sends
/// the score to beat, in the words and in the link; and the friend's page, which shows that score
/// before Go and how their game went against it, and never lets it near the game or the board.
/// </summary>
public class BlitzChallengeTests : BunitContext
{
    private readonly TestEnvironment _env = new();
    private readonly InMemoryPlayerStorage _player = new();
    private readonly ManualClock _clock = new();
    private readonly TwentyFourBoard _board;
    private readonly MetricsStore _metrics;

    public BlitzChallengeTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        _metrics = Services.AddMetrics(_env);
        Services.AddScoped<CurrentTeaserContext>();
        Services.AddSingleton<TimeProvider>(_clock);
        _board = Services.AddTwentyFour(_env, _player);
    }

    private IRenderedComponent<TwentyFour> Blitz(int? toBeat = null) =>
        Render<TwentyFour>(p => p.Add(c => c.Blitz, true).Add(c => c.ScoreToBeat, toBeat));

    /// <summary>The Blitz page at its address, with this after the "?".</summary>
    private IRenderedComponent<TwentyFourBlitz> BlitzPage(string query)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("twentyfour/blitz?" + query);
        return Render<TwentyFourBlitz>();
    }

    private void Start(IRenderedComponent<TwentyFour> page)
    {
        page.Find("button.tf-go").Click();
        page.InvokeAsync(() => _clock.Tick(TimeSpan.FromSeconds(3))).GetAwaiter().GetResult();
    }

    private static readonly FieldInfo HandField =
        typeof(TwentyFour).GetField("_hand", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static void Deal(IRenderedComponent<TwentyFour> page, params int[] hand)
    {
        HandField.SetValue(page.Instance, hand);
        page.Render();
    }

    /// <summary>Solves a hand of four sixes.</summary>
    private static void Score(IRenderedComponent<TwentyFour> page)
    {
        Deal(page, 6, 6, 6, 6);
        page.Find("input.tf-input").Input("6 + 6 + 6 + 6");
        page.Find("button.oad-btn-green").Click();
    }

    /// <summary>Calls a hand of four sixes impossible: one point off.</summary>
    private static void LoseOne(IRenderedComponent<TwentyFour> page)
    {
        Deal(page, 6, 6, 6, 6);
        page.Find("button.tf-call").Click();
    }

    /// <summary>A game played to this many hands solved, then left to run out.</summary>
    private IRenderedComponent<TwentyFour> Played(int solved, int? toBeat = null)
    {
        var page = Blitz(toBeat);
        Start(page);
        for (var i = 0; i < solved; i++)
        {
            Score(page);
        }
        page.InvokeAsync(() => _clock.Tick(TimeSpan.FromMinutes(5))).GetAwaiter().GetResult();
        return page;
    }

    private static string Text(IRenderedComponent<TwentyFour> page, string selector) =>
        Regex.Replace(page.Find(selector).TextContent, @"\s+", " ").Trim();

    private static (string Label, string? Text, string? Url)[] Shares(IRenderedComponent<TwentyFour> page) =>
        page.FindAll(".sh button")
            .Select(b => (b.TextContent.Trim(), b.GetAttribute("data-share-text"), b.GetAttribute("data-share-url")))
            .ToArray();

    // ---- the button ------------------------------------------------------------------

    [Fact]
    public void After_a_game_the_button_sends_the_score_to_beat_in_the_words_and_the_link()
    {
        var page = Played(solved: 2);

        Assert.Equal("Time's up. You scored 2.", Text(page, ".tf-result"));
        Assert.Equal([("Challenge a friend", "I scored 2 in 24 Blitz. Can you beat it?", "http://localhost/twentyfour/blitz?beat=2")],
            Shares(page));
        // Beside Play again, the site's plain button to its green one.
        var actions = page.Find(".tf-start-actions");
        Assert.NotNull(actions.QuerySelector("button.tf-go"));
        Assert.Contains("oad-btn-plain", actions.QuerySelector(".sh button")!.ClassList);
    }

    [Fact]
    public void A_game_ended_early_can_be_sent_too()
    {
        var page = Blitz();
        Start(page);
        Score(page);

        page.Find("button.tf-end").Click();

        Assert.Equal([("Challenge a friend", "I scored 1 in 24 Blitz. Can you beat it?", "http://localhost/twentyfour/blitz?beat=1")],
            Shares(page));
    }

    [Fact]
    public async Task A_game_on_zero_or_less_has_nothing_to_beat()
    {
        var zero = Played(solved: 0);
        Assert.Equal("Time's up. You scored 0.", Text(zero, ".tf-result"));
        Assert.Empty(zero.FindAll(".sh"));

        var below = Blitz();
        Start(below);
        LoseOne(below);
        await below.InvokeAsync(() => _clock.Tick(TimeSpan.FromMinutes(5)));
        Assert.Equal("Time's up. You scored −1.", Text(below, ".tf-result"));
        Assert.Empty(below.FindAll(".sh"));
    }

    [Fact]
    public void No_button_before_Go_or_while_a_game_is_on()
    {
        var page = Blitz();
        Assert.Empty(page.FindAll(".sh"));

        page.Find("button.tf-go").Click();
        Assert.Empty(page.FindAll(".sh"));   // the 3, 2, 1

        page.InvokeAsync(() => _clock.Tick(TimeSpan.FromSeconds(3))).GetAwaiter().GetResult();
        Score(page);
        Assert.Empty(page.FindAll(".sh"));   // playing, with a point already
    }

    [Fact]
    public void Play_again_puts_the_last_games_button_away()
    {
        var page = Played(solved: 1);
        Assert.Single(page.FindAll(".sh"));

        page.Find("button.tf-go").Click();

        Assert.Empty(page.FindAll(".sh"));
    }

    [Fact]
    public void The_normal_game_never_has_one()
    {
        var page = Render<TwentyFour>();

        Deal(page, 6, 6, 6, 6);
        page.Find("input.tf-input").Input("6 + 6 + 6 + 6");
        page.Find("button.oad-btn-green").Click();

        Assert.Contains("Correct!", page.Find(".tf-message").TextContent);
        Assert.Empty(page.FindAll(".sh"));
    }

    // ---- the friend's page -----------------------------------------------------------

    [Fact]
    public void The_link_shows_the_friend_the_score_to_beat_before_Go()
    {
        var page = BlitzPage("beat=7");

        Assert.Equal("Your friend scored 7. Can you beat it?", Regex.Replace(page.Find(".tf-beat").TextContent, @"\s+", " ").Trim());
        Assert.Equal("7", page.Find(".tf-beat .tf-beat-score").TextContent);
        Assert.Equal("Go", page.Find("button.tf-go").TextContent.Trim());
        Assert.Empty(page.FindAll(".tf-card"));   // still nothing dealt before Go
    }

    [Theory]
    [InlineData("beat=abc")]   // a number Blazor couldn't read would stop the page if it were read as one
    [InlineData("beat=0")]
    [InlineData("beat=1000")]
    [InlineData("beat=-3")]
    [InlineData("beat=7.5")]
    [InlineData("beat=%3Cscript%3E")]
    [InlineData("score=7")]
    [InlineData("")]
    public void Anything_but_a_score_from_1_to_999_is_the_plain_Blitz_page(string query)
    {
        var page = BlitzPage(query);

        Assert.Empty(page.FindAll(".tf-beat"));
        Assert.Equal("Go", page.Find("button.tf-go").TextContent.Trim());
        Assert.Null(page.FindComponent<TwentyFour>().Instance.ScoreToBeat);
    }

    [Fact]
    public void The_score_to_beat_goes_once_the_countdown_starts()
    {
        var page = Blitz(toBeat: 5);
        Assert.Single(page.FindAll(".tf-beat"));

        page.Find("button.tf-go").Click();

        Assert.Empty(page.FindAll(".tf-beat"));
    }

    [Theory]
    [InlineData(2, 1, "Time's up. You scored 2. You beat your friend's 1!", true)]
    [InlineData(2, 2, "Time's up. You scored 2. You tied your friend's 2.", false)]
    [InlineData(1, 3, "Time's up. You scored 1. Your friend's 3 still stands.", false)]
    public void After_the_friends_game_the_result_says_how_it_went_against_the_score(int solved, int toBeat, string result, bool won)
    {
        var page = Played(solved, toBeat);

        Assert.Equal(result, Text(page, ".tf-result"));
        Assert.Equal(won, page.Find(".tf-result .tf-verdict").ClassList.Contains("tf-verdict-won"));
        Assert.Equal(result, Text(page, ".tf-result-said[role=status]"));   // read out with the score
    }

    [Fact]
    public void The_end_of_each_game_is_read_out_from_a_region_that_was_already_there()
    {
        // The box the result is seen in is new at a game's end, and a live region that arrives with
        // its words in it often isn't read (cold review, 2026-12-09).
        var page = Blitz(toBeat: 1);
        Assert.Equal("", Text(page, ".tf-result-said[role=status]"));
        Assert.Empty(page.FindAll(".tf-result"));   // the region is there before any result is

        Start(page);
        Score(page);
        Score(page);
        Assert.Equal("", Text(page, ".tf-result-said"));   // nothing while playing
        page.Find("button.tf-end").Click();
        Assert.Equal("Game over. You scored 2. You beat your friend's 1!", Text(page, ".tf-result-said"));
        Assert.Null(page.Find(".tf-result").GetAttribute("role"));   // said once, not twice

        page.Find("button.tf-go").Click();
        Assert.Equal("", Text(page, ".tf-result-said"));   // emptied for the next game's end
        page.InvokeAsync(() => _clock.Tick(TimeSpan.FromSeconds(3))).GetAwaiter().GetResult();
        page.InvokeAsync(() => _clock.Tick(TimeSpan.FromMinutes(5))).GetAwaiter().GetResult();
        Assert.Equal("Time's up. You scored 0. Your friend's 1 still stands.", Text(page, ".tf-result-said"));
    }

    [Fact]
    public void Without_a_score_to_beat_the_result_is_just_the_score()
    {
        var page = Played(solved: 1);

        Assert.Empty(page.FindAll(".tf-verdict"));
    }

    [Fact]
    public void The_friend_can_send_their_own_score_back()
    {
        var page = Played(solved: 4, toBeat: 3);

        Assert.Equal([("Challenge a friend", "I scored 4 in 24 Blitz. Can you beat it?", "http://localhost/twentyfour/blitz?beat=4")],
            Shares(page));
    }

    [Fact]
    public void The_score_to_beat_never_touches_the_game_the_board_or_the_counts()
    {
        var me = new TwentyFourPlayer(Guid.NewGuid(), 3);
        _player.Player = me;

        var page = Played(solved: 1, toBeat: 999);

        Assert.Equal("Time's up. You scored 1. Your friend's 999 still stands.", Text(page, ".tf-result"));
        Assert.Equal([(me, 1)], _board.Blitz.AllTime.Select(e => (e.Player, e.Run)));
        Assert.Equal([(me, 1)], _board.Blitz.Today.Select(e => (e.Player, e.Run)));
        var today = _metrics.Read().Days[MetricsData.Key(AppTime.Today)].TwentyFour;
        Assert.Equal((1, 1, (int?)1), (today.BlitzGames, today.BlitzPoints, today.BlitzBest));
    }

    protected override void Dispose(bool disposing)
    {
        _env.Dispose();
        base.Dispose(disposing);
    }
}
