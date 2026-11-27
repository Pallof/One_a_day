using System.Net;
using System.Text.RegularExpressions;
using Bunit;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OneADay.Components;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// The closeness meter on the challenge page (PRD 02; author's decisions, 2026-11-26): a wrong
/// number gets a flair that pops up over the button, says Cold, Warm or Close, and goes away by
/// itself. No bar of all three. "Warmer" or "colder" only when the band changes, and five
/// readings a question a day for each address, kept by the server so a refresh doesn't reset
/// them. Every question here is made up.
/// </summary>
public class ClosenessMeterPageTests : BunitContext
{
    private const string Usual = "Not quite. Stretch that brain and try again!";
    private const string UsedUp = "That's all the closeness readings for today. Your answers are still checked.";

    private readonly TestEnvironment _env = new();
    private readonly SwitchableAddress _address = new("203.0.113.7");
    private readonly ManualClock _clock = new();
    private readonly FakeJudge _jev;

    private static readonly BrainTeaser Jar = new()
    {
        Id = Guid.Parse("4b1f0c2e-8a57-4d2b-9c61-1e3f5a7b9d02"),
        Date = new DateOnly(2026, 11, 20),
        Question = "How many marbles are in the jar?",
        Answer = "533; 533 marbles",
    };

    public ClosenessMeterPageTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton(_env.NewStatsStore());
        Services.AddScoped<CurrentTeaserContext>();
        Services.AddDataProtection();
        Services.AddScoped<ProtectedLocalStorage>();
        Services.AddMetrics(_env);
        Services.AddSingleton<TimeProvider>(_clock);
        _jev = Services.AddGrading(_env, GradingTestServices.On());
        Services.AddSingleton<IHttpContextAccessor>(_address);
    }

    private IRenderedComponent<ChallengeView> RenderPuzzle(BrainTeaser? teaser = null) =>
        Render<ChallengeView>(p => p.Add(c => c.Teaser, teaser ?? Jar).Add(c => c.IsDaily, true));

    private static void Answer(IRenderedComponent<ChallengeView> cut, string text)
    {
        cut.Find("textarea.cv-input").Input(text);
        cut.Find("button.oad-btn-green").Click();
    }

    private static string Feedback(IRenderedComponent<ChallengeView> cut) => cut.Find(".cv-feedback").TextContent.Trim();

    /// <summary>What the flair says, or null when there's none.</summary>
    private static string? Flair(IRenderedComponent<ChallengeView> cut) =>
        cut.FindAll(".cv-flair .cv-flair-text").SingleOrDefault()?.TextContent.Trim();

    /// <summary>The flair's "warmer" or "colder" line, or null.</summary>
    private static string? Direction(IRenderedComponent<ChallengeView> cut) =>
        cut.FindAll(".cv-flair .cv-flair-direction").SingleOrDefault()?.TextContent.Trim();

    /// <summary>The flair's colour: cold, warm, close or quiet.</summary>
    private static string? Tone(IRenderedComponent<ChallengeView> cut) =>
        cut.FindAll(".cv-flair").SingleOrDefault()?.ClassList.Single(c => c.StartsWith("cv-flair-"))["cv-flair-".Length..];

    [Theory]
    // The author's example (issue 72): 500 for 533
    [InlineData("500", "Close, but no cigar!", "close")]
    [InlineData("I think it's 420", "Warm, but not close yet.", "warm")]
    [InlineData("100 marbles", "Cold. Way off.", "cold")]
    public void A_wrong_number_pops_up_how_close_it_came(string typed, string flair, string tone)
    {
        var cut = RenderPuzzle();

        Answer(cut, typed);

        Assert.Equal(flair, Flair(cut));
        Assert.Equal(tone, Tone(cut));
        Assert.Null(Direction(cut));   // the first reading has nothing to compare with
        Assert.Equal(Usual, Feedback(cut));   // the line that stays says nothing about closeness
    }

    [Fact]
    public void Only_the_one_band_is_shown_never_all_three()
    {
        var cut = RenderPuzzle();

        Answer(cut, "500");

        // The author's decision, 2026-11-26: a flair, not a meter of Cold, Warm and Close.
        Assert.DoesNotContain("Cold", cut.Find(".cv").TextContent);
        Assert.DoesNotContain("Warm", cut.Find(".cv").TextContent);
        Assert.Single(cut.FindAll(".cv-flair"));
    }

    [Fact]
    public void The_flair_goes_away_by_itself()
    {
        var cut = RenderPuzzle();
        Answer(cut, "500");
        Assert.NotNull(Flair(cut));

        _clock.Tick(ChallengeView.FlairShowsFor);

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".cv-flair")));
        Assert.Equal(Usual, Feedback(cut));
        Assert.Empty(_clock.Running);
    }

    [Fact]
    public void The_flair_stays_up_for_five_seconds()
    {
        var cut = RenderPuzzle();

        Answer(cut, "500");

        Assert.Equal(TimeSpan.FromSeconds(5), ChallengeView.FlairShowsFor);
        Assert.Equal(ChallengeView.FlairShowsFor, Assert.Single(_clock.Running).DueTime);
    }

    [Fact]
    public void A_new_reading_replaces_the_flair_and_starts_its_time_again()
    {
        var cut = RenderPuzzle();
        Answer(cut, "100");
        var first = cut.Find(".cv-flair").GetAttribute("data-reading");

        Answer(cut, "200");

        // A new element, so it pops up afresh even with the same colour.
        Assert.NotEqual(first, cut.Find(".cv-flair").GetAttribute("data-reading"));
        Assert.Equal("Still cold.", Flair(cut));
        Assert.Single(_clock.Running);
    }

    [Fact]
    public void The_slot_a_screen_reader_listens_to_is_there_before_any_answer()
    {
        var cut = RenderPuzzle();

        var slot = cut.Find(".cv-submit-row .cv-flair-slot");

        Assert.Equal("status", slot.GetAttribute("role"));
        Assert.Empty(slot.Children);
    }

    [Fact]
    public void Warmer_or_colder_only_when_the_band_changes()
    {
        var cut = RenderPuzzle();

        Answer(cut, "100");
        Assert.Equal("Cold. Way off.", Flair(cut));
        Assert.Null(Direction(cut));

        Answer(cut, "420");
        Assert.Equal("Warm, but not close yet.", Flair(cut));
        Assert.Equal("You're moving in the right direction.", Direction(cut));

        Answer(cut, "430");
        Assert.Equal("Still warm.", Flair(cut));
        Assert.Null(Direction(cut));

        Answer(cut, "500");
        Assert.Equal("Close, but no cigar!", Flair(cut));
        Assert.Equal("You're moving in the right direction.", Direction(cut));

        // The author's example: 501 after 500 is no closer as far as the meter says, since
        // which way on every guess would be a binary search to the answer.
        Answer(cut, "501");
        Assert.Equal("Still close, but no cigar!", Flair(cut));
        Assert.Null(Direction(cut));
        Assert.Equal("close", Tone(cut));
    }

    [Fact]
    public void The_same_band_again_says_still()
    {
        var cut = RenderPuzzle();

        Answer(cut, "100");
        Answer(cut, "200");

        Assert.Equal("Still cold.", Flair(cut));
        Assert.Null(Direction(cut));
        Assert.Equal("cold", Tone(cut));
    }

    [Fact]
    public void Drifting_away_says_so()
    {
        var cut = RenderPuzzle();

        Answer(cut, "500");
        Answer(cut, "300");

        Assert.Equal("Cold. Way off.", Flair(cut));
        Assert.Equal("You've drifted further off.", Direction(cut));
        Assert.Equal("cold", Tone(cut));
    }

    [Fact]
    public void After_five_readings_the_flair_says_so_and_answers_are_still_checked()
    {
        var cut = RenderPuzzle();
        foreach (var guess in new[] { "100", "200", "300", "400", "500" })
        {
            Answer(cut, guess);
        }

        Answer(cut, "600");

        Assert.Equal(Usual, Feedback(cut));
        Assert.Equal(UsedUp, Flair(cut));
        Assert.Equal("quiet", Tone(cut));

        _clock.Tick(ChallengeView.FlairShowsFor);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".cv-flair")));

        Answer(cut, "533");
        Assert.StartsWith("Correct!", Feedback(cut));
    }

    [Fact]
    public void A_number_already_read_is_read_again_after_the_five_are_spent()
    {
        var cut = RenderPuzzle();
        foreach (var guess in new[] { "100", "200", "300", "400", "500" })
        {
            Answer(cut, guess);
        }
        Answer(cut, "600");

        Answer(cut, "500");

        // "Still": the last reading this page had was 500's too.
        Assert.Equal("Still close, but no cigar!", Flair(cut));
        Assert.Equal("close", Tone(cut));
        Assert.Null(Direction(cut));
    }

    [Fact]
    public async Task A_refresh_keeps_the_count()
    {
        var first = RenderPuzzle();
        foreach (var guess in new[] { "100", "200", "300", "400", "500" })
        {
            Answer(first, guess);
        }
        await DisposeComponentsAsync();

        var refreshed = RenderPuzzle();
        Answer(refreshed, "600");

        Assert.Equal(UsedUp, Flair(refreshed));
    }

    [Fact]
    public async Task A_refresh_forgets_the_last_band_so_the_first_reading_after_it_has_no_direction()
    {
        var first = RenderPuzzle();
        Answer(first, "100");
        await DisposeComponentsAsync();

        var refreshed = RenderPuzzle();
        Answer(refreshed, "500");

        Assert.Equal("Close, but no cigar!", Flair(refreshed));
        Assert.Null(Direction(refreshed));
    }

    [Fact]
    public async Task Leaving_the_page_stops_the_flairs_clock()
    {
        var cut = RenderPuzzle();
        Answer(cut, "500");

        await DisposeComponentsAsync();

        Assert.Empty(_clock.Running);
    }

    [Fact]
    public void A_new_question_on_the_same_page_starts_without_a_flair_or_a_last_band()
    {
        var cut = RenderPuzzle();
        Answer(cut, "100");

        // As at midnight, should the page ever be handed the next question without a reload.
        cut.Render(p => p.Add(c => c.Teaser, new BrainTeaser { Id = Guid.NewGuid(), Question = "How many beads?", Answer = "80" }));
        Assert.Empty(cut.FindAll(".cv-flair"));
        Assert.Empty(_clock.Running);

        Answer(cut, "75");

        Assert.Equal("Close, but no cigar!", Flair(cut));
        Assert.Null(Direction(cut));
    }

    [Fact]
    public void Each_address_has_its_own_five()
    {
        var cut = RenderPuzzle();
        foreach (var guess in new[] { "100", "200", "300", "400", "500" })
        {
            Answer(cut, guess);
        }

        _address.Set("198.51.100.9");   // another household, on the same page for brevity
        Answer(cut, "600");

        Assert.Equal("Warm, but not close yet.", Flair(cut));
        Assert.Equal("warm", Tone(cut));
    }

    [Theory]
    [InlineData("a teapot; teapot", "500")]                      // a word answer
    [InlineData("9; nine", "8")]                                 // too small to measure
    [InlineData("533; 533 marbles", "500 or 520")]               // two numbers typed
    [InlineData("533; 533 marbles", "lots")]                     // none typed
    public void No_flair_where_the_meter_has_nothing_to_measure(string answer, string typed)
    {
        var cut = RenderPuzzle(new BrainTeaser { Id = Guid.NewGuid(), Question = "How many?", Answer = answer });

        Answer(cut, typed);

        Assert.Equal(Usual, Feedback(cut));
        Assert.Empty(cut.FindAll(".cv-flair"));
        Assert.Empty(_clock.Running);
    }

    [Fact]
    public void No_flair_where_the_author_ticked_the_meter_off()
    {
        var cut = RenderPuzzle(new BrainTeaser { Id = Guid.NewGuid(), Question = "How many?", Answer = "533", NoClosenessMeter = true });

        Answer(cut, "500");

        Assert.Equal(Usual, Feedback(cut));
        Assert.Empty(cut.FindAll(".cv-flair"));
    }

    [Fact]
    public void A_right_answer_takes_the_flair_away()
    {
        var cut = RenderPuzzle();
        Answer(cut, "100");
        Answer(cut, "500");

        Answer(cut, "533 marbles");

        Assert.StartsWith("Correct!", Feedback(cut));
        Assert.Empty(cut.FindAll(".cv-flair"));
        Assert.Empty(_clock.Running);
    }

    [Fact]
    public void A_wrong_word_answer_after_a_reading_takes_the_flair_away()
    {
        var cut = RenderPuzzle();
        Answer(cut, "500");

        Answer(cut, "lots");

        Assert.Equal(Usual, Feedback(cut));
        Assert.Empty(cut.FindAll(".cv-flair"));
    }

    [Fact]
    public void The_meter_reads_what_was_sent_even_if_the_box_changes_while_Jev_thinks()
    {
        // The right number with words the checker doesn't know goes to Jev, who says no.
        _jev.Chance = _ => 0.1;
        _jev.Hold = new TaskCompletionSource();
        var cut = RenderPuzzle();

        Answer(cut, "533 glass marbles");
        cut.Find("textarea.cv-input").Input("100");
        _jev.Hold.SetResult();

        cut.WaitForAssertion(() => Assert.Equal("Close, but no cigar!", Flair(cut)));
        Assert.Equal(["533 glass marbles"], _jev.Asked);
    }

    // ---- the stylesheet --------------------------------------------------------------------------

    private static string Css() =>
        File.ReadAllText(Path.Combine(RepoFiles.Root, "OneADay", "Components", "ChallengeView.razor.css"));

    private static string Rule(string css, string selector) =>
        Regex.Match(css, Regex.Escape(selector) + @"\s*\{([^}]*)\}").Groups[1].Value;

    [Fact]
    public void The_flair_floats_over_the_page_and_lets_clicks_through()
    {
        var css = Css();

        Assert.Contains("position: relative", Rule(css, ".cv-submit-row"));
        var slot = Rule(css, ".cv-flair-slot");
        Assert.Contains("position: absolute", slot);   // never pushes the page about
        Assert.Contains("pointer-events: none", slot);   // the box beneath still takes clicks
    }

    [Fact]
    public void The_fade_lasts_as_long_as_the_flair_stays()
    {
        var css = Css();

        Assert.Matches($@"animation:\s*cv-flair\s+{ChallengeView.FlairShowsFor.TotalSeconds}s\b", Rule(css, ".cv-flair"));
        Assert.Matches(@"100%\s*\{\s*opacity:\s*0;", css[css.IndexOf("@keyframes cv-flair", StringComparison.Ordinal)..]);
    }

    [Fact]
    public void Less_motion_means_no_pop_and_the_page_still_takes_the_flair_away()
    {
        var css = Css();
        var reduced = css[css.IndexOf("@media (prefers-reduced-motion: reduce)", StringComparison.Ordinal)..];

        Assert.Matches(@"\.cv-flair\s*\{\s*animation:\s*none", reduced);
    }

    /// <summary>A visitor's address that a test can change between answers.</summary>
    private sealed class SwitchableAddress(string address) : IHttpContextAccessor
    {
        private readonly DefaultHttpContext _context = At(address);

        public HttpContext? HttpContext { get => _context; set { } }

        public void Set(string next) => _context.Connection.RemoteIpAddress = IPAddress.Parse(next);

        private static DefaultHttpContext At(string address)
        {
            var context = new DefaultHttpContext();
            context.Connection.RemoteIpAddress = IPAddress.Parse(address);
            return context;
        }
    }
}
