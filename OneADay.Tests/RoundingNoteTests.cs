using System.Text.RegularExpressions;
using Bunit;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.Extensions.DependencyInjection;
using OneADay.Components;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// The answer box asks for an answer that isn't whole to be rounded to the hundredths (PRD 01,
/// author's decision, 2026-12-08), on every question with a number answer, whole or not: shown
/// only where the answer is a decimal, it would say the answer isn't whole. Made-up questions.
/// </summary>
public class RoundingNoteTests : BunitContext
{
    private readonly TestEnvironment _env = new();

    public RoundingNoteTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;   // confetti and storage are fire-and-forget here
        Services.AddSingleton(_env.NewStatsStore());
        Services.AddScoped<CurrentTeaserContext>();
        Services.AddDataProtection();
        Services.AddScoped<ProtectedLocalStorage>();
        Services.AddMetrics(_env);
        Services.AddGrading(_env);
        Services.AddStreaks();
    }

    /// <summary>A made-up method, 15 words, so the question is an explanation question.</summary>
    private const string Method = "pour the small jug into the big one and fill it again to the top";

    private IRenderedComponent<ChallengeView> Puzzle(string answer) =>
        Render<ChallengeView>(p => p.Add(c => c.Teaser, TeaserFactory.On("2026-08-12", answer: answer)));

    [Theory]
    [InlineData("37")]
    [InlineData("2.67")]
    [InlineData("-3")]
    [InlineData("seven")]
    [InlineData("62 mph")]
    [InlineData("50%")]
    [InlineData("12 (a dozen)")]
    [InlineData("a dozen; 12")]          // any accepted answer that's a number
    [InlineData("Room 101; 101")]
    [InlineData("a dozen (12)")]         // the number in brackets is an answer on its own
    [InlineData("one hundred and twenty three thousand four hundred and fifty six")]   // long, but one amount
    public void A_number_question_asks_for_the_hundredths_and_the_box_says_so_to_a_screen_reader(string answer)
    {
        var cut = Puzzle(answer);

        var note = cut.Find("p.cv-round-note");
        Assert.Equal("Not a whole number? Round it to two decimal places.", note.TextContent.Trim());
        Assert.Equal(note.Id, cut.Find("textarea.cv-input").GetAttribute("aria-describedby"));
    }

    [Theory]
    [InlineData("a teapot")]
    [InlineData("Room 101")]             // a number after words isn't an amount
    [InlineData("6 red and 4 blue")]     // nor two of them
    [InlineData("5:2")]                  // a ratio
    [InlineData("3:15")]                 // a time
    [InlineData("5*(5-(1/5))")]          // a formula
    [InlineData(Method)]                 // a method written out
    [InlineData(Method + "; another way is to fill the big jug and pour it into the small one twice")]
    public void A_word_ratio_formula_or_explanation_question_doesnt(string answer)
    {
        var cut = Puzzle(answer);

        Assert.Empty(cut.FindAll(".cv-round-note"));
        Assert.Null(cut.Find("textarea.cv-input").GetAttribute("aria-describedby"));
    }

    [Theory]
    [InlineData("3", "2.67")]
    [InlineData("62 mph", "61.5 mph")]
    [InlineData("seven", "0.33")]
    public void The_answer_box_is_the_same_whether_the_answer_is_whole_or_not(string whole, string decimals)
    {
        Assert.Equal(AnswerBox(Puzzle(whole)), AnswerBox(Puzzle(decimals)));
        Assert.Contains("cv-round-note", AnswerBox(Puzzle(whole)));
    }

    /// <summary>
    /// The answer box's markup, without the numbers Blazor gives its event handlers, which run on
    /// from render to render, or the ids it gives elements the page holds on to (the heading, OAD-44).
    /// </summary>
    private static string AnswerBox(IRenderedComponent<ChallengeView> cut) =>
        Regex.Replace(cut.Find(".cv-answer").OuterHtml, @"blazor:(on\w+|elementreference)=""[^""]*""", "",
            RegexOptions.IgnoreCase);

    [Fact]
    public void Once_solved_the_note_goes()
    {
        var cut = Puzzle("2.67");

        cut.Find("textarea.cv-input").Input("8/3");
        cut.Find("button.oad-btn-green").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".cv-round-note")));
        Assert.Null(cut.Find("textarea.cv-input").GetAttribute("aria-describedby"));
    }

    [Fact]
    public void Once_the_solution_is_revealed_the_note_goes()
    {
        var cut = Render<ChallengeView>(p => p
            .Add(c => c.Teaser, TeaserFactory.On("2026-08-12", answer: "2.67"))
            .Add(c => c.CanReveal, true));
        Assert.Single(cut.FindAll(".cv-round-note"));

        cut.Find("button.cv-reveal").Click();

        Assert.Empty(cut.FindAll(".cv-round-note"));
        Assert.Null(cut.Find("textarea.cv-input").GetAttribute("aria-describedby"));
    }

    [Fact]
    public void A_wrong_answer_leaves_it_there()
    {
        var cut = Puzzle("2.67");

        cut.Find("textarea.cv-input").Input("2.7");
        cut.Find("button.oad-btn-green").Click();

        cut.WaitForAssertion(() => Assert.Contains("cv-incorrect", cut.Find(".cv-feedback").ClassList));
        Assert.Single(cut.FindAll(".cv-round-note"));
    }
}
