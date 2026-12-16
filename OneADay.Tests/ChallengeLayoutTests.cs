using System.Globalization;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OneADay.Components;
using OneADay.Components.Layout;
using OneADay.Components.Pages;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// Today's challenge and yesterday's solution on a laptop (PRD 09, "Fitting on one screen"): two
/// columns, the question and its picture on the left, and a long question's picture giving way so
/// the page still fits the window. The widths and heights themselves are CSS, checked by
/// measurement; these pin what the CSS relies on.
/// </summary>
public class ChallengeLayoutTests : BunitContext
{
    private readonly TestEnvironment _env = new();

    /// <summary>Yesterday's question: 120 characters, so three lines at 50 a line.</summary>
    private static readonly string YesterdaysQuestion = new('y', 120);

    public ChallengeLayoutTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        // Two days, so yesterday's solution has something to show that isn't today's challenge.
        var today = AppTime.Today;
        var todays = TeaserFactory.On(today.ToString("yyyy-MM-dd"), "Today's question?");
        var yesterdays = TeaserFactory.On(today.AddDays(-1).ToString("yyyy-MM-dd"), YesterdaysQuestion,
                                          hint: "Think it through.", solution: "Because.");
        _env.SeedTeasers(todays, yesterdays);
        // Each day settled on its question, as the site would have. A date alone no longer says
        // which day a question runs (PRD 08).
        var rotation = _env.NewRotationStore();
        rotation.RecordScheduled(today.AddDays(-1), yesterdays.Id);
        rotation.RecordScheduled(today, todays.Id);
        Services.AddSingleton(new DailySchedule(_env.NewTeaserStore(), rotation));
        Services.AddReportDialog(_env);         // the layout carries it on every page
        Services.AddSingleton(_env.NewStatsStore());
        Services.AddDataProtection();
        Services.AddScoped<ProtectedLocalStorage>();
        Services.AddMetrics(_env);
        Services.AddGrading(_env);
        Services.AddStreaks();
        Services.AddScoped<CurrentTeaserContext>();
        // The challenge page's footer offers the email sign-up, which needs these.
        Services.AddSingleton(_env.NewSubscriberStore());
        Services.AddSingleton(new ConfirmationQueue(Options.Create(new EmailOptions())));
        Services.AddSingleton(new SignUpLimit(Options.Create(new SubscriptionOptions())));
        Services.AddSingleton<IHttpContextAccessor>(FixedHttpContextAccessor.From("203.0.113.7"));
        Services.AddSingleton(Options.Create(new SiteOptions { BaseUrl = "https://site" }));
        // Last: it reads the services, and bUnit locks them on the first read.
        SetRendererInfo(new RendererInfo("Server", isInteractive: true));
    }

    private IRenderedComponent<ChallengeView> Challenge(string question) =>
        Render<ChallengeView>(p => p
            .Add(c => c.Teaser, TeaserFactory.On("2026-08-12", question, hint: "Think it through."))
            .Add(c => c.IsDaily, true));

    /// <summary>
    /// The picture's height is the window less the question's lines, and the CSS reads those from
    /// --q-lines. 40 characters a line at the big size, and 54 at the smaller size a long question
    /// gets, never undercount a question in the bank, so the picture is never left too tall for
    /// the window.
    /// </summary>
    [Theory]
    [InlineData(35, 1)]
    [InlineData(40, 1)]
    [InlineData(41, 2)]
    [InlineData(350, 9)]    // the longest at the big size
    [InlineData(351, 7)]    // the shortest at the smaller size
    [InlineData(378, 7)]
    [InlineData(379, 8)]
    [InlineData(663, 13)]   // the bank's longest, which runs to 12 lines
    public void A_question_tells_its_picture_how_many_lines_it_takes(int length, int lines)
    {
        var challenge = Challenge(new string('a', length));

        Assert.Contains($"--q-lines: {lines}", challenge.Find(".cv-question").GetAttribute("style"));
    }

    /// <summary>
    /// The question is the headline (issue 70, fix 3), but a long one is set smaller: at the big
    /// size the bank's longest ran to 15 lines, too tall for a laptop's window. The stylesheet
    /// keys the smaller size off this class.
    /// </summary>
    [Theory]
    [InlineData(350, false)]
    [InlineData(351, true)]
    public void A_long_question_is_set_smaller(int length, bool smaller)
    {
        var challenge = Challenge(new string('a', length));

        Assert.Equal(smaller, challenge.Find(".cv-question").ClassList.Contains("cv-question-long"));
    }

    /// <summary>
    /// The question sits on the page, with no card, and the answer box is the one card left
    /// (issue 70, fix 3): every box on the site being the same white card was part of what made it
    /// look machine-made. Yesterday's solution is a plain link, not a card of its own.
    /// </summary>
    [Fact]
    public void The_answer_box_is_the_one_card()
    {
        var challenge = Challenge("How many legs does a duck have?");

        Assert.DoesNotContain("oad-box", challenge.Find(".cv-question").ClassList);
        var card = Assert.Single(challenge.FindAll(".cv .oad-box"));
        Assert.NotNull(card.QuerySelector("textarea.cv-input"));
        Assert.Equal("cv-side", challenge.Find("a.cv-yesterday").ParentElement!.ClassList.Last());
    }

    /// <summary>
    /// With no label on screen, the question keeps a heading for screen readers, who find their
    /// way round a page by its headings. No colon on it, or on the answer box's.
    /// </summary>
    [Fact]
    public void The_question_has_a_heading_for_screen_readers_only()
    {
        var challenge = Challenge("How many legs does a duck have?");

        var heading = challenge.Find(".cv-question h2");
        Assert.Equal(("Question", true), (heading.TextContent.Trim(), heading.ClassList.Contains("cv-sr-only")));
        // Then How to play's, for a browser that hasn't closed it (OAD-44).
        Assert.Equal(["Question", "Your answer", "How to play"], challenge.FindAll(".cv h2").Select(h => h.TextContent.Trim()));
    }

    /// <summary>
    /// Over the question, one small line where a big centred heading and a gold rule were (issue 70,
    /// fix 1): today's date, the page's name as its heading, and the difficulty. Today's date, never
    /// the teaser's, which with recycling would give away a repeat.
    /// </summary>
    [Fact]
    public void Todays_line_names_the_day_the_page_and_the_difficulty()
    {
        // Written 100 days ago, so its own date is never today's, whatever day the test runs.
        var written = AppTime.Today.AddDays(-100);
        var teaser = TeaserFactory.On(written.ToString("yyyy-MM-dd"), "How many legs does a duck have?");
        teaser.Difficulty = Difficulty.Hard;
        var challenge = Render<ChallengeView>(p => p.Add(c => c.Teaser, teaser).Add(c => c.IsDaily, true));

        var line = challenge.Find(".cv-question-head");
        // The heading, then the difficulty.
        Assert.Equal(["H1", "SPAN"], line.Children.Where(c => !c.ClassList.Contains("cv-sep")).Select(c => c.TagName));
        Assert.Equal("Hard", line.QuerySelector(".diff-mark")!.TextContent.Trim());
        // The heading holds the date first, where a screen reader starts once the router has moved
        // focus to it, then the page's name.
        var heading = line.QuerySelector("h1")!;
        Assert.Equal(
            [AppTime.Today.ToString("dddd, MMMM d", CultureInfo.InvariantCulture), "Challenge of the day"],
            heading.Children.Where(c => !c.ClassList.Contains("cv-sep")).Select(c => c.TextContent.Trim()));
        Assert.DoesNotContain(written.ToString("MMMM d", CultureInfo.InvariantCulture), line.TextContent);
    }

    /// <summary>
    /// Today's page has no masthead over the challenge any more: no dateline, no big title, and the
    /// one heading at the top of the page is the name in the line over the question.
    /// </summary>
    [Fact]
    public void Todays_page_has_no_masthead_over_the_challenge()
    {
        var page = Render<Home>();

        Assert.Empty(page.FindAll(".oad-banner, .oad-dateline"));
        var heading = Assert.Single(page.FindAll("h1"));
        Assert.Equal("cv-question-head", heading.ParentElement!.ClassName);
    }

    /// <summary>
    /// A question's difficulty is a stump's rings (issue 70, fix 2): the bark ring and one more for
    /// each step up, with the word beside them for anyone who can't see the drawing. No pill.
    /// </summary>
    [Theory]
    [InlineData(Difficulty.Easy, 1)]
    [InlineData(Difficulty.Medium, 2)]
    [InlineData(Difficulty.Hard, 3)]
    [InlineData(Difficulty.Diabolical, 4)]
    public void Difficulty_shows_as_a_stumps_rings_one_more_for_each_step(Difficulty level, int rings)
    {
        var mark = Render<DifficultyBadge>(p => p.Add(b => b.Level, level)).Find(".diff-mark");

        var drawing = mark.QuerySelector("svg")!;
        Assert.Equal("true", drawing.GetAttribute("aria-hidden"));
        Assert.Equal(rings, drawing.QuerySelectorAll("circle:not(.diff-core)").Length);
        Assert.Equal(level.ToString(), mark.TextContent.Trim());
        Assert.Contains($"diff-{level.ToString().ToLowerInvariant()}", mark.ClassList);
    }

    /// <summary>
    /// A visitor's teaser credits them under the question, by the name they gave (author's
    /// decision, 2026-10-30), and the credit's lines count with the question's, so the picture
    /// gives way to it too.
    /// </summary>
    [Fact]
    public void A_visitors_question_credits_them_and_its_picture_gives_way_to_the_credit()
    {
        var teaser = TeaserFactory.On("2026-08-12", new string('a', 40));
        teaser.SuggestedBy = " Sam Rivera ";

        var challenge = Render<ChallengeView>(p => p.Add(c => c.Teaser, teaser).Add(c => c.IsDaily, true));

        var question = challenge.Find(".cv-question");
        Assert.Equal("Today's question was given by Sam Rivera", question.QuerySelector(".cv-credit")!.TextContent.Trim());
        Assert.Contains("--q-lines: 2", question.GetAttribute("style"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("\u3164")]   // a Hangul filler, in a bank edited by hand
    public void A_question_with_no_one_to_credit_says_nothing_of_it(string? suggestedBy)
    {
        var teaser = TeaserFactory.On("2026-08-12", new string('a', 40));
        teaser.SuggestedBy = suggestedBy;

        var challenge = Render<ChallengeView>(p => p.Add(c => c.Teaser, teaser).Add(c => c.IsDaily, true));

        Assert.Empty(challenge.FindAll(".cv-credit"));
        Assert.DoesNotContain("given by", challenge.Markup);
        Assert.Contains("--q-lines: 1", challenge.Find(".cv-question").GetAttribute("style"));
    }

    /// <summary>
    /// The grid puts the question on the left and everything else on the right, so everything
    /// else has to be one box: the answer box and the way to yesterday's solution.
    /// </summary>
    [Fact]
    public void Everything_after_the_question_is_one_column()
    {
        var challenge = Challenge("How many legs does a duck have?");

        var columns = challenge.Find(".cv").Children;
        Assert.Equal(["cv-question", "cv-side"], columns.Select(c => c.ClassList.Last()));
        var side = columns[1];
        Assert.NotNull(side.QuerySelector("textarea.cv-input"));
        Assert.NotNull(side.QuerySelector("a.cv-yesterday"));
    }

    /// <summary>
    /// Yesterday's question tells its picture its line count too: the same left column, so the
    /// same count.
    /// </summary>
    [Fact]
    public void Yesterdays_question_tells_its_picture_how_many_lines_it_takes()
    {
        var page = Render<Yesterday>();

        Assert.Contains("--q-lines: 3", page.Find(".ys-question").GetAttribute("style"));
    }

    /// <summary>
    /// On a phone yesterday's page reads warning, question, solution, the way back, and the
    /// laptop's grid only moves those same parts into two columns. So the markup keeps that order,
    /// and marks each part for the grid to place.
    /// </summary>
    [Fact]
    public void Yesterdays_page_keeps_the_phone_order_and_marks_each_part_for_the_grid()
    {
        var page = Render<Yesterday>().Find(".ys-page");

        Assert.Contains("ys-split", page.ClassList);
        Assert.Equal(
            ["oad-banner", "ys-spoiler-warning", "ys-question", "ys-solution", "ys-back"],
            page.Children.Select(c => c.ClassList.First(n => n.StartsWith("ys-") || n == "oad-banner")));
    }

    /// <summary>
    /// Only today's challenge, yesterday's solution and Twenty Four widen for their two columns;
    /// every other page keeps the reading column. Twenty Four under its old address too, and 24 Blitz.
    /// </summary>
    [Theory]
    [InlineData("", true)]
    [InlineData("how-to-play", true)]   // today's challenge, with How to play (OAD-44)
    [InlineData("yesterday", true)]
    [InlineData("twentyfour", true)]
    [InlineData("questions", true)]
    [InlineData("twentyfour/blitz", true)]
    [InlineData("twentyfour#oad-main", true)]   // after "Skip to content"
    [InlineData("#oad-main", true)]
    [InlineData("about", false)]
    [InlineData("contact", false)]
    public void Only_the_two_column_pages_widen(string path, bool widens)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(path);
        var layout = Render<MainLayout>(p => p.Add(l => l.Body, (RenderFragment)(_ => { })));

        Assert.Equal(widens, layout.Find("main").ClassList.Contains("oad-measure-split"));
    }

    /// <summary>
    /// The bar lights up where the visitor is, in the inline bar and the menu alike. 24 Blitz is
    /// in Twenty Four's section, so "Play 24" lights up there too, but as its section, not its page.
    /// </summary>
    [Theory]
    [InlineData("twentyfour", "Play 24", "page")]
    [InlineData("twentyfour/blitz", "Play 24", "true")]
    [InlineData("about", "About", "page")]
    public void The_bar_lights_up_the_section_the_visitor_is_in(string path, string label, string current)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(path);
        var layout = Render<MainLayout>(p => p.Add(l => l.Body, (RenderFragment)(_ => { })));

        var lit = Assert.Single(layout.FindAll(".oad-nav a"), a => a.ClassList.Contains("oad-nav-current"));
        Assert.Equal((label, current), (lit.TextContent.Trim(), lit.GetAttribute("aria-current")));
        Assert.Single(layout.FindAll(".oad-nav a[aria-current]"));
        var menu = Assert.Single(layout.FindAll(".oad-menu-panel a[aria-current]"));
        Assert.Equal((label, current), (menu.TextContent.Trim(), menu.GetAttribute("aria-current")));
    }

    /// <summary>
    /// How to play is in the wide screens' bar, and lit up at its address, but not in the phones'
    /// menu: on a phone it's a drop-down under the answer box instead (OAD-44).
    /// </summary>
    [Fact]
    public void How_to_play_is_in_the_bar_but_not_the_phones_menu()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("how-to-play");
        var layout = Render<MainLayout>(p => p.Add(l => l.Body, (RenderFragment)(_ => { })));

        var lit = Assert.Single(layout.FindAll(".oad-nav a"), a => a.ClassList.Contains("oad-nav-current"));
        Assert.Equal(("How to play", "how-to-play"), (lit.TextContent.Trim(), lit.GetAttribute("href")));
        Assert.DoesNotContain("How to play", layout.FindAll(".oad-menu-panel a").Select(a => a.TextContent.Trim()));
        Assert.Contains("Yesterday's solution", layout.FindAll(".oad-menu-panel a").Select(a => a.TextContent.Trim()));
    }
}
