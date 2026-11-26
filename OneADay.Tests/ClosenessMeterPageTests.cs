using System.Net;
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
/// number says Cold, Warm or Close, "warmer" or "colder" only when the band changes, and five
/// readings a question a day for each address, kept by the server so a refresh doesn't reset
/// them. Every question here is made up.
/// </summary>
public class ClosenessMeterPageTests : BunitContext
{
    private readonly TestEnvironment _env = new();
    private readonly SwitchableAddress _address = new("203.0.113.7");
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

    private static string? Note(IRenderedComponent<ChallengeView> cut) =>
        cut.FindAll(".cv-meter-note").SingleOrDefault()?.TextContent.Trim();

    /// <summary>The steps lit up on the meter, from Cold upwards; empty when there's no meter.</summary>
    private static string[] Lit(IRenderedComponent<ChallengeView> cut) =>
        cut.FindAll(".cv-meter .cv-meter-step.cv-meter-on").Select(s => s.TextContent.Trim()).ToArray();

    [Theory]
    // The author's example (issue 72): 500 for 533
    [InlineData("500", "Not quite. Close, but no cigar!", new[] { "Cold", "Warm", "Close" })]
    [InlineData("I think it's 420", "Not quite. Warm, but not close yet.", new[] { "Cold", "Warm" })]
    [InlineData("100 marbles", "Not quite. Cold. Way off.", new[] { "Cold" })]
    public void A_wrong_number_says_how_close_it_came(string typed, string feedback, string[] lit)
    {
        var cut = RenderPuzzle();

        Answer(cut, typed);

        Assert.Equal(feedback, Feedback(cut));
        Assert.Equal(lit, Lit(cut));
        Assert.Equal(["Cold", "Warm", "Close"], cut.FindAll(".cv-meter-step").Select(s => s.TextContent.Trim()));
        Assert.Null(Note(cut));   // the first reading has nothing to compare with
    }

    [Fact]
    public void The_bar_is_for_the_eye_since_the_words_say_it_for_a_screen_reader()
    {
        var cut = RenderPuzzle();

        Answer(cut, "500");

        Assert.Equal("true", cut.Find(".cv-meter").GetAttribute("aria-hidden"));
    }

    [Fact]
    public void Warmer_or_colder_only_when_the_band_changes()
    {
        var cut = RenderPuzzle();

        Answer(cut, "100");
        Assert.Equal("Not quite. Cold. Way off.", Feedback(cut));
        Assert.Null(Note(cut));

        Answer(cut, "420");
        Assert.Equal("Not quite. Warm, but not close yet.", Feedback(cut));
        Assert.Equal("You're moving in the right direction.", Note(cut));

        Answer(cut, "430");
        Assert.Equal("Not quite. Still warm.", Feedback(cut));
        Assert.Null(Note(cut));

        Answer(cut, "500");
        Assert.Equal("Not quite. Close, but no cigar!", Feedback(cut));
        Assert.Equal("You're moving in the right direction.", Note(cut));

        // The author's example: 501 after 500 is no closer as far as the meter says, since
        // which way on every guess would be a binary search to the answer.
        Answer(cut, "501");
        Assert.Equal("Not quite. Still close, but no cigar!", Feedback(cut));
        Assert.Null(Note(cut));
        Assert.Equal(["Cold", "Warm", "Close"], Lit(cut));
    }

    [Fact]
    public void The_same_band_again_says_still()
    {
        var cut = RenderPuzzle();

        Answer(cut, "100");
        Answer(cut, "200");

        Assert.Equal("Not quite. Still cold.", Feedback(cut));
        Assert.Null(Note(cut));
        Assert.Equal(["Cold"], Lit(cut));
    }

    [Fact]
    public void Drifting_away_says_so()
    {
        var cut = RenderPuzzle();

        Answer(cut, "500");
        Answer(cut, "300");

        Assert.Equal("Not quite. Cold. Way off.", Feedback(cut));
        Assert.Equal("You've drifted further off.", Note(cut));
        Assert.Equal(["Cold"], Lit(cut));
    }

    [Fact]
    public void After_five_readings_the_meter_stops_and_answers_are_still_checked()
    {
        var cut = RenderPuzzle();
        foreach (var guess in new[] { "100", "200", "300", "400", "500" })
        {
            Answer(cut, guess);
        }

        Answer(cut, "600");

        Assert.Equal("Not quite. Stretch that brain and try again!", Feedback(cut));
        Assert.Equal("That's all the closeness readings for today. Your answers are still checked.", Note(cut));
        Assert.Empty(cut.FindAll(".cv-meter"));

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
        Assert.Equal("Not quite. Still close, but no cigar!", Feedback(cut));
        Assert.Equal(["Cold", "Warm", "Close"], Lit(cut));
        Assert.Null(Note(cut));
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

        Assert.Equal("That's all the closeness readings for today. Your answers are still checked.", Note(refreshed));
        Assert.Empty(refreshed.FindAll(".cv-meter"));
    }

    [Fact]
    public async Task A_refresh_forgets_the_last_band_so_the_first_reading_after_it_has_no_direction()
    {
        var first = RenderPuzzle();
        Answer(first, "100");
        await DisposeComponentsAsync();

        var refreshed = RenderPuzzle();
        Answer(refreshed, "500");

        Assert.Equal("Not quite. Close, but no cigar!", Feedback(refreshed));
        Assert.Null(Note(refreshed));
    }

    [Fact]
    public void A_new_question_on_the_same_page_starts_without_a_last_band()
    {
        var cut = RenderPuzzle();
        Answer(cut, "100");

        // As at midnight, should the page ever be handed the next question without a reload.
        cut.Render(p => p.Add(c => c.Teaser, new BrainTeaser { Id = Guid.NewGuid(), Question = "How many beads?", Answer = "80" }));
        Answer(cut, "75");

        Assert.Equal("Not quite. Close, but no cigar!", Feedback(cut));
        Assert.Null(Note(cut));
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

        Assert.Equal("Not quite. Warm, but not close yet.", Feedback(cut));
        Assert.Equal(["Cold", "Warm"], Lit(cut));
    }

    [Theory]
    [InlineData("a teapot; teapot", "500")]                  // a word answer
    [InlineData("9; nine", "8")]                                 // too small to measure
    [InlineData("533; 533 marbles", "500 or 520")]               // two numbers typed
    [InlineData("533; 533 marbles", "lots")]                     // none typed
    public void No_reading_where_the_meter_has_nothing_to_measure(string answer, string typed)
    {
        var cut = RenderPuzzle(new BrainTeaser { Id = Guid.NewGuid(), Question = "How many?", Answer = answer });

        Answer(cut, typed);

        Assert.Equal("Not quite. Stretch that brain and try again!", Feedback(cut));
        Assert.Empty(cut.FindAll(".cv-meter"));
        Assert.Null(Note(cut));
    }

    [Fact]
    public void No_reading_where_the_author_ticked_the_meter_off()
    {
        var cut = RenderPuzzle(new BrainTeaser { Id = Guid.NewGuid(), Question = "How many?", Answer = "533", NoClosenessMeter = true });

        Answer(cut, "500");

        Assert.Equal("Not quite. Stretch that brain and try again!", Feedback(cut));
        Assert.Empty(cut.FindAll(".cv-meter"));
    }

    [Fact]
    public void A_right_answer_clears_the_meter()
    {
        var cut = RenderPuzzle();
        Answer(cut, "100");
        Answer(cut, "500");

        Answer(cut, "533 marbles");

        Assert.StartsWith("Correct!", Feedback(cut));
        Assert.Empty(cut.FindAll(".cv-meter"));
        Assert.Null(Note(cut));
    }

    [Fact]
    public void A_wrong_word_answer_after_a_reading_takes_the_meter_away()
    {
        var cut = RenderPuzzle();
        Answer(cut, "500");

        Answer(cut, "lots");

        Assert.Equal("Not quite. Stretch that brain and try again!", Feedback(cut));
        Assert.Empty(cut.FindAll(".cv-meter"));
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

        cut.WaitForAssertion(() => Assert.Equal("Not quite. Close, but no cigar!", Feedback(cut)));
        Assert.Equal(["533 glass marbles"], _jev.Asked);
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
