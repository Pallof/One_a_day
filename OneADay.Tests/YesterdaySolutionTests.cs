using System.Globalization;
using Bunit;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.Extensions.DependencyInjection;
using OneADay.Components;
using OneADay.Components.Pages;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// Covers the "See yesterday's solution" button and the page it leads to:
/// which teaser is published, that the page can't be used to replay a puzzle,
/// and that the question shows while the solution stays veiled until deliberately
/// opened, and the hint never shows at all.
/// </summary>
public class YesterdaySolutionTests : BunitContext
{
    private readonly TestEnvironment _env = new();

    /// <summary>
    /// A bank big enough for the rotation to tell days apart. With only one or two
    /// teasers the refill threshold trips instantly and the cooldown rounds to zero,
    /// so yesterday can land on today's teaser — which the schedule then suppresses.
    /// </summary>
    private TeaserStore StoreWithBank(int size = 6)
    {
        var teasers = Enumerable.Range(1, size)
            .Select(i => TeaserFactory.On(
                new DateOnly(2026, 8, 1).AddDays(i).ToString("yyyy-MM-dd"),
                $"question {i}", answer: $"{i}", hint: $"hint {i}", solution: $"solution {i}"))
            .ToArray();
        return StoreWith(teasers);
    }

    private TeaserStore StoreWith(params BrainTeaser[] teasers)
    {
        _env.SeedTeasers(teasers);
        return _env.NewTeaserStore();
    }

    /// <summary>Registers everything ChallengeView and Yesterday need to render.</summary>
    private DailySchedule RegisterAppServices(TeaserStore store)
    {
        JSInterop.Mode = JSRuntimeMode.Loose;   // confetti + storage interop are fire-and-forget here
        Services.AddSingleton(store);
        Services.AddSingleton(_env.NewStatsStore());
        var rotation = _env.NewRotationStore();
        Services.AddSingleton(rotation);
        var schedule = new DailySchedule(store, rotation);
        // Someone opened the site yesterday, so it has a challenge. The page shows only what
        // ran, never a day worked out after the fact (PRD 03).
        schedule.ForDay(AppTime.Today.AddDays(-1));
        Services.AddSingleton(schedule);
        Services.AddScoped<CurrentTeaserContext>();
        Services.AddDataProtection();
        Services.AddScoped<ProtectedLocalStorage>();
        Services.AddMetrics(_env);
        Services.AddGrading(_env);
        Services.AddStreaks();
        return schedule;
    }

    // Which teaser counts as "yesterday's" is whatever the rotation's history says ran the day
    // before (DailySchedule.PreviousBefore, and DailyScheduleTests), pinned by the page tests below. Tests of the old date-based methods,
    // TeaserStore.GetCurrent and GetPreviousBefore, went with those methods: nothing in the
    // app called either (test audit, 2026-09-28).

    // ---- the button on the daily challenge ------------------------------------

    [Fact]
    public void Daily_challenge_shows_the_yesterday_button_linking_to_the_page()
    {
        var store = StoreWith(TeaserFactory.On("2026-08-12"));
        RegisterAppServices(store);

        var cut = Render<ChallengeView>(p => p
            .Add(c => c.Teaser, TeaserFactory.On("2026-08-12"))
            .Add(c => c.IsDaily, true));

        var link = cut.Find("a.cv-yesterday");
        Assert.Equal("yesterday", link.GetAttribute("href"));
        Assert.Contains("See yesterday's solution", link.TextContent);
    }

    [Fact]
    public void Yesterday_button_sits_outside_the_submission_box()
    {
        var store = StoreWith(TeaserFactory.On("2026-08-12"));
        RegisterAppServices(store);

        var cut = Render<ChallengeView>(p => p
            .Add(c => c.Teaser, TeaserFactory.On("2026-08-12"))
            .Add(c => c.IsDaily, true));

        var submissionBox = cut.Find("textarea.cv-input").Closest(".oad-box");
        var button = cut.Find("a.cv-yesterday");
        Assert.False(submissionBox!.Contains(button), "the button must be in its own container");
    }

    [Fact]
    public void Non_daily_challenge_has_no_yesterday_button()
    {
        var store = StoreWith(TeaserFactory.On("2026-08-12"));
        RegisterAppServices(store);

        var cut = Render<ChallengeView>(p => p
            .Add(c => c.Teaser, TeaserFactory.On("2026-08-12"))
            .Add(c => c.IsDaily, false));

        Assert.Empty(cut.FindAll("a.cv-yesterday"));
    }

    // ---- the page itself -------------------------------------------------------

    [Fact]
    public void Page_never_publishes_the_teaser_running_today()
    {
        // With recycling, "yesterday" is whichever teaser the rotation drew for that
        // day — not simply the one dated earliest. The invariant that matters is that
        // it is never the challenge people are being asked to solve right now.
        var schedule = RegisterAppServices(StoreWithBank());

        var today = schedule.ForDay(AppTime.Today);
        var cut = Render<Yesterday>();

        foreach (var b in cut.FindAll("button.ys-unveil").ToList()) { b.Click(); }
        Assert.DoesNotContain(today!.Question, cut.Find(".ys-question-text").TextContent);
    }

    [Fact]
    public void Page_shows_nothing_when_the_bank_holds_only_todays_teaser()
    {
        // A single teaser would have to serve as both today's challenge and yesterday's
        // solution — which would hand over the live answer.
        var store = StoreWith(TeaserFactory.On("2026-08-12", "the only one", solution: "s"));
        RegisterAppServices(store);

        var cut = Render<Yesterday>();

        Assert.Empty(cut.FindAll(".ys-veil"));
        Assert.Contains("no earlier challenge", cut.Markup);
        Assert.DoesNotContain("the only one", cut.Markup);
    }

    [Fact]
    public void Page_has_no_submission_box()
    {
        RegisterAppServices(StoreWithBank());

        var cut = Render<Yesterday>();

        Assert.Empty(cut.FindAll("textarea"));
        Assert.Empty(cut.FindAll("button.oad-btn-green"));
    }

    [Fact]
    public void Page_warns_about_spoilers()
    {
        RegisterAppServices(StoreWithBank());

        var cut = Render<Yesterday>();

        Assert.Contains("Spoilers ahead", cut.Find(".ys-spoiler-warning").TextContent);
    }

    [Fact]
    public void Page_names_yesterday_not_the_day_the_teaser_was_written()
    {
        // With recycling the teaser on this page may have been authored months ago.
        // Printing its own date read as plainly wrong ("the challenge from 30 June"
        // when it ran yesterday) and gave away that the puzzle was a repeat — the
        // exact leak the daily page removes its date note to avoid.
        var store = StoreWithBank();
        var schedule = RegisterAppServices(store);
        var shown = schedule.PreviousBefore(AppTime.Today);

        var cut = Render<Yesterday>();
        var warning = cut.Find(".ys-spoiler-warning").TextContent;

        var yesterday = AppTime.Today.AddDays(-1);
        Assert.Contains(
            $"from {yesterday.ToString("dddd, MMMM d", CultureInfo.InvariantCulture)}, and its full solution", warning);

        // And the teaser's own date must not appear. The bank is dated well in the
        // past, so if this ever prints _teaser.Date again the two won't match.
        Assert.NotEqual(yesterday, shown!.Date);
        Assert.DoesNotContain(
            shown.Date.ToString("MMMM d", CultureInfo.InvariantCulture), warning);
    }

    [Fact]
    public void Yesterdays_day_is_written_as_todays_challenge_writes_a_day()
    {
        // First-visitor review, 2026-12-16: the daily page said "Wednesday, December 16" and this
        // one "Tuesday 15 December 2026". One way for a day across the site (PRD 09), with no year,
        // which yesterday doesn't need. In English whatever language the server runs in.
        var before = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("fr-FR");
        try
        {
            RegisterAppServices(StoreWithBank());
            var yesterday = AppTime.Today.AddDays(-1);
            var daily = Render<ChallengeView>(p => p
                .Add(c => c.Teaser, TeaserFactory.On("2026-08-12"))
                .Add(c => c.IsDaily, true)
                .Add(c => c.Day, yesterday));
            var asTheDailyPageWritesIt = daily.Find(".cv-day").TextContent.Trim();

            var warning = Render<Yesterday>().Find(".ys-spoiler-warning").TextContent;

            Assert.Equal(yesterday.ToString("dddd, MMMM d", CultureInfo.InvariantCulture), asTheDailyPageWritesIt);
            Assert.Contains($"This is the challenge from {asTheDailyPageWritesIt}, and its full solution.", warning);
            Assert.DoesNotContain(yesterday.Year.ToString(CultureInfo.InvariantCulture), warning);
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = before;
        }
    }

    [Fact]
    public void The_question_shows_while_the_solution_starts_veiled()
    {
        // The question gives nothing away and is what someone who missed the day needs to
        // have a go (author's decision, 2026-10-14).
        RegisterAppServices(StoreWithBank());

        var cut = Render<Yesterday>();

        var question = cut.Find(".ys-question-text");
        Assert.StartsWith("question ", question.TextContent.Trim());
        Assert.Null(question.Closest(".ys-veil"));

        var veil = cut.Find(".ys-veil");
        Assert.NotNull(veil.QuerySelector(".ys-answer"));
        Assert.DoesNotContain("ys-open", veil.ClassName);
        Assert.Equal("Tap to reveal the solution", cut.Find("button.ys-unveil").TextContent.Trim());
    }

    [Fact]
    public void Opening_the_veil_reveals_the_answer_and_explanation_but_never_the_hint()
    {
        // The bank keeps its hints; the site shows none (author's decision, 2026-10-27; PRD 03).
        var store = StoreWithBank();
        RegisterAppServices(store);

        var cut = Render<Yesterday>();
        cut.Find("button.ys-unveil").Click();

        Assert.Contains("ys-open", cut.Find(".ys-veil").ClassName);

        // Any teaser in the bank may be drawn, so check the revealed answer and explanation
        // belong to the question that actually appeared.
        var shownQuestion = cut.Find(".ys-question-text").TextContent.Trim();
        var shown = store.GetAll().Single(x => x.Question == shownQuestion);
        Assert.Contains(shown.Answer, cut.Find(".ys-answer").TextContent);
        Assert.Contains(shown.Solution!, cut.Find(".ys-explanation").TextContent);
        Assert.Empty(cut.FindAll("button.ys-unveil"));
        Assert.NotNull(shown.Hint);
        Assert.DoesNotContain("hint", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    // ---- an explanation question's answer is the method --------------------------

    private const string MethodAnswer =
        "Put 1 pill of type 1, 2 of type 2, and so on, and weigh them all at once";

    [Fact]
    public void Yesterdays_method_shows_once_in_the_solution_not_again_as_the_answer()
    {
        // Every teaser in the bank is an explanation question, so whichever is drawn counts.
        var teasers = Enumerable.Range(1, 6)
            .Select(i => TeaserFactory.On(
                new DateOnly(2026, 8, 1).AddDays(i).ToString("yyyy-MM-dd"),
                $"question {i}", answer: MethodAnswer, solution: $"solution {i}"))
            .ToArray();
        RegisterAppServices(StoreWith(teasers));

        var cut = Render<Yesterday>();
        cut.Find("button.ys-unveil").Click();

        Assert.Empty(cut.FindAll(".ys-answer"));
        Assert.StartsWith("solution ", cut.Find(".ys-explanation").TextContent.Trim());
    }

    [Fact]
    public void A_revealed_method_shows_once_in_the_solution_not_again_as_the_answer()
    {
        RegisterAppServices(StoreWithBank());
        var cut = Render<ChallengeView>(p => p
            .Add(c => c.Teaser, TeaserFactory.On("2026-08-12", answer: MethodAnswer, solution: "zq-solution"))
            .Add(c => c.CanReveal, true));

        cut.Find("button.cv-reveal").Click();

        var solution = cut.Find(".cv-solution").TextContent;
        Assert.Contains("zq-solution", solution);
        Assert.DoesNotContain("Answer:", solution);
        Assert.DoesNotContain(MethodAnswer, solution);
    }

    protected override void Dispose(bool disposing)
    {
        _env.Dispose();
        base.Dispose(disposing);
    }
}
