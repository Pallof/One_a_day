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
/// itself. No bar of all three. "Warmer" or "colder" only when the band changes, and two
/// readings a question a day for each address, kept by the server so a refresh doesn't reset
/// them. Every question here is made up.
/// </summary>
public class ClosenessMeterPageTests : BunitContext
{
    private const string Usual = "Not quite. Try again.";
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
        Services.AddStreaks();
        Services.AddSingleton<IHttpContextAccessor>(_address);
    }

    private IRenderedComponent<ChallengeView> RenderPuzzle(BrainTeaser? teaser = null) =>
        Render<ChallengeView>(p => p.Add(c => c.Teaser, teaser ?? Jar).Add(c => c.IsDaily, true));

    /// <summary>
    /// The date over the question is the day the puzzle on screen was loaded. Typing redraws the
    /// page, and past midnight that used to put tomorrow's date over the puzzle still showing (cold
    /// review, 2026-12-05).
    /// </summary>
    [Fact]
    public void Past_midnight_the_date_stays_with_the_puzzle_on_screen()
    {
        _clock.Now = new DateTimeOffset(2026, 12, 5, 7, 55, 0, TimeSpan.Zero);   // 11:55pm Pacific, Friday the 4th
        var cut = RenderPuzzle();
        Assert.Equal("Friday, December 4", cut.Find(".cv-day").TextContent.Trim());

        _clock.Skip(TimeSpan.FromMinutes(10));                                     // 12:05am, Saturday the 5th
        cut.Find("textarea.cv-input").Input("still thinking");

        Assert.Equal("Friday, December 4", cut.Find(".cv-day").TextContent.Trim());
    }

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
    [InlineData("500", ClosenessBand.Close, "close")]
    [InlineData("I think it's 420", ClosenessBand.Warm, "warm")]
    [InlineData("100 marbles", ClosenessBand.Cold, "cold")]
    public void A_wrong_number_pops_up_how_close_it_came(string typed, ClosenessBand band, string tone)
    {
        var cut = RenderPuzzle();

        Answer(cut, typed);

        Assert.Contains(Flair(cut), ClosenessFlair.LinesFor(band, again: false));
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
        Assert.Contains(Flair(cut), ClosenessFlair.LinesFor(ClosenessBand.Cold, again: true));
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

    [Theory]
    [InlineData("100", "420", ClosenessBand.Warm, false, true, "warm")]
    [InlineData("100", "500", ClosenessBand.Close, false, true, "close")]
    [InlineData("500", "420", ClosenessBand.Warm, false, false, "warm")]
    [InlineData("500", "300", ClosenessBand.Cold, false, false, "cold")]
    [InlineData("100", "200", ClosenessBand.Cold, true, null, "cold")]
    [InlineData("420", "430", ClosenessBand.Warm, true, null, "warm")]
    // The author's example: 501 after 500 is no closer as far as the meter says, since which
    // way on every guess would be a binary search to the answer.
    [InlineData("500", "501", ClosenessBand.Close, true, null, "close")]
    public void Warmer_or_colder_only_when_the_band_changes(
        string first, string second, ClosenessBand band, bool again, bool? warmer, string tone)
    {
        var cut = RenderPuzzle();
        Answer(cut, first);

        Answer(cut, second);

        Assert.Contains(Flair(cut), ClosenessFlair.LinesFor(band, again));
        if (warmer is { } movedWarmer)
        {
            Assert.Contains(Direction(cut), ClosenessFlair.DirectionLines(movedWarmer));
        }
        else
        {
            Assert.Null(Direction(cut));
        }
        Assert.Equal(tone, Tone(cut));
    }

    [Fact]
    public void Repeated_readings_on_the_same_page_do_not_repeat_the_exact_same_line_back_to_back()
    {
        var cut = RenderPuzzle();
        // Two readings in Cold, then free repeats of the same two numbers stay in StillCold.
        Answer(cut, "100");
        Answer(cut, "200");
        var previous = Flair(cut);
        Assert.Contains(previous, ClosenessFlair.StillColdLines);

        for (var i = 0; i < 12; i++)
        {
            Answer(cut, i % 2 == 0 ? "100" : "200");
            var current = Flair(cut);
            Assert.Contains(current, ClosenessFlair.StillColdLines);
            Assert.NotEqual(previous, current);
            previous = current;
        }
    }

    [Fact]
    public void Alternating_band_readings_do_not_repeat_the_direction_line_back_to_back()
    {
        var cut = RenderPuzzle();
        // Spend the two readings on Cold (100) and Close (500); repeating them is free and alternates bands.
        Answer(cut, "100");
        Answer(cut, "500");
        var lastWarmer = Direction(cut);
        Assert.Contains(lastWarmer, ClosenessFlair.WarmerLines);

        Answer(cut, "100");
        var lastColder = Direction(cut);
        Assert.Contains(lastColder, ClosenessFlair.ColderLines);

        for (var i = 0; i < 10; i++)
        {
            Answer(cut, "500");
            var warmer = Direction(cut);
            Assert.Contains(warmer, ClosenessFlair.WarmerLines);
            Assert.NotEqual(lastWarmer, warmer);
            lastWarmer = warmer;

            Answer(cut, "100");
            var colder = Direction(cut);
            Assert.Contains(colder, ClosenessFlair.ColderLines);
            Assert.NotEqual(lastColder, colder);
            lastColder = colder;
        }
    }

    [Fact]
    public void After_two_readings_the_flair_says_so_and_answers_are_still_checked()
    {
        var cut = RenderPuzzle();
        Answer(cut, "100");
        Answer(cut, "200");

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
    public void A_number_already_read_is_read_again_after_the_two_are_spent()
    {
        var cut = RenderPuzzle();
        Answer(cut, "100");
        Answer(cut, "500");
        Answer(cut, "600");

        Answer(cut, "500");

        // "Still": the last reading this page had was 500's too.
        Assert.Contains(Flair(cut), ClosenessFlair.LinesFor(ClosenessBand.Close, again: true));
        Assert.Equal("close", Tone(cut));
        Assert.Null(Direction(cut));
    }

    [Fact]
    public async Task A_refresh_keeps_the_count()
    {
        var first = RenderPuzzle();
        Answer(first, "100");
        Answer(first, "200");
        await DisposeComponentsAsync();

        var refreshed = RenderPuzzle();
        Answer(refreshed, "600");

        // No reading: they're spent. And no "That's all", since this page never had one.
        Assert.Empty(refreshed.FindAll(".cv-flair"));
        Answer(refreshed, "100");   // read before, so free
        Assert.Contains(Flair(refreshed), ClosenessFlair.LinesFor(ClosenessBand.Cold, again: false));
    }

    [Fact]
    public void A_first_guess_on_an_address_already_spent_isnt_told_its_had_them_all()
    {
        // Cold review of 2026-11-27: a shared or unknown address can be spent by someone else.
        var housemate = RenderPuzzle();
        Answer(housemate, "100");
        Answer(housemate, "200");

        var cut = RenderPuzzle();
        Answer(cut, "600");
        Assert.Empty(cut.FindAll(".cv-flair"));
        Assert.Equal(Usual, Feedback(cut));

        // Once this page has had a reading, it does say so.
        Answer(cut, "200");
        Answer(cut, "700");
        Assert.Equal(UsedUp, Flair(cut));
    }

    [Fact]
    public void The_right_number_with_other_words_says_the_number_is_right()
    {
        // Jev is asked about "about 533" and gives no verdict, as when it's down, so it's wrong.
        var cut = RenderPuzzle();

        Answer(cut, "about 533");

        Assert.Equal(Usual, Feedback(cut));
        Assert.Equal("That number's right. Try typing just the answer.", Flair(cut));
        Assert.Equal("right", Tone(cut));
        Assert.Null(Direction(cut));

        // It cost no reading: two more still read.
        Answer(cut, "100");
        Answer(cut, "420");
        Assert.Contains(Flair(cut), ClosenessFlair.LinesFor(ClosenessBand.Warm, again: false));
    }

    [Fact]
    public async Task A_refresh_forgets_the_last_band_so_the_first_reading_after_it_has_no_direction()
    {
        var first = RenderPuzzle();
        Answer(first, "100");
        await DisposeComponentsAsync();

        var refreshed = RenderPuzzle();
        Answer(refreshed, "500");

        Assert.Contains(Flair(refreshed), ClosenessFlair.LinesFor(ClosenessBand.Close, again: false));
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

        Assert.Contains(Flair(cut), ClosenessFlair.LinesFor(ClosenessBand.Close, again: false));
        Assert.Null(Direction(cut));
    }

    [Fact]
    public void Each_address_has_its_own_two()
    {
        var cut = RenderPuzzle();
        Answer(cut, "100");
        Answer(cut, "500");

        _address.Set("198.51.100.9");   // another household, on the same page for brevity
        Answer(cut, "600");

        Assert.Contains(Flair(cut), ClosenessFlair.LinesFor(ClosenessBand.Warm, again: false));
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

        cut.WaitForAssertion(() => Assert.Equal("That number's right. Try typing just the answer.", Flair(cut)));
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
