using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.JSInterop;
using OneADay.Components;
using OneADay.Components.Pages;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// How to play (OAD-44, PRD 01): the gist of solving and answering, under the answer box on today's
/// challenge, until the browser's Got it; and from the menu, at /how-to-play, whatever it remembers.
/// </summary>
public class HowToPlayTests : BunitContext
{
    private readonly TestEnvironment _env = new();
    private readonly BrainTeaser _todays;

    public HowToPlayTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;   // storage reads as empty unless a test says otherwise
        _todays = TeaserFactory.On(AppTime.Today.ToString("yyyy-MM-dd"), "Today's question?", answer: "a");
        _env.SeedTeasers(_todays);
        var rotation = _env.NewRotationStore();
        rotation.RecordScheduled(AppTime.Today, _todays.Id);
        Services.AddSingleton(new DailySchedule(_env.NewTeaserStore(), rotation));
        Services.AddSingleton(_env.NewStatsStore());
        Services.AddDataProtection();
        Services.AddScoped<ProtectedLocalStorage>();
        Services.AddMetrics(_env);
        Services.AddGrading(_env);
        Services.AddStreaks();
        Services.AddScoped<CurrentTeaserContext>();
        Services.AddSingleton<IHttpContextAccessor>(FixedHttpContextAccessor.From("203.0.113.7"));
        SetRendererInfo(new RendererInfo("Server", isInteractive: true));
    }

    private IRenderedComponent<ChallengeView> Challenge(bool daily = true, bool asked = false) =>
        Render<ChallengeView>(p => p
            .Add(c => c.Teaser, _todays)
            .Add(c => c.IsDaily, daily)
            .Add(c => c.ShowHowToPlay, asked));

    private static bool Present(IRenderedComponent<ChallengeView> cut) => cut.FindAll(".htp").Count > 0;

    /// <summary>The laptop note shows: there, and not hidden on wide screens.</summary>
    private static bool NoteShown(IRenderedComponent<ChallengeView> cut) =>
        cut.FindAll(".htp").SingleOrDefault() is { } htp && !htp.ClassList.Contains("htp-note-hidden");

    /// <summary>The phone drop-down is open: its button says so, and the class the stylesheet reads is on.</summary>
    private static bool DropDownOpen(IRenderedComponent<ChallengeView> cut)
    {
        var expanded = cut.Find(".htp-toggle").GetAttribute("aria-expanded");
        var open = cut.Find(".htp").ClassList.Contains("htp-open");
        Assert.Equal(expanded == "true", open);
        return open;
    }

    /// <summary>The browser remembers Got it: hand back what the page stored, as a browser would.</summary>
    private void BrowserRemembersGotIt(string stored) =>
        JSInterop.Setup<string>("localStorage.getItem", i => (string?)i.Arguments[0] == HowToPlay.ClosedKey)
                 .SetResult(stored);

    /// <summary>What Got it stored, encrypted as the page stores it.</summary>
    private string Stored() =>
        (string)Assert.Single(JSInterop.Invocations["localStorage.setItem"],
                              i => (string?)i.Arguments[0] == HowToPlay.ClosedKey).Arguments[1]!;

    /// <summary>Where focus was last moved.</summary>
    private ElementReference LastFocused() =>
        (ElementReference)JSInterop.Invocations["Blazor._internal.domWrapper.focus"].Last().Arguments[0]!;

    private static void GotIt(IRenderedComponent<ChallengeView> cut)
    {
        cut.WaitForAssertion(() => Assert.True(NoteShown(cut)));
        cut.Find(".htp-close").Click();
    }

    [Fact]
    public void A_browser_that_has_not_pressed_Got_it_sees_how_to_play_under_the_answer_box()
    {
        var cut = Challenge();

        cut.WaitForAssertion(() => Assert.True(NoteShown(cut)));
        var card = cut.Find(".htp");
        Assert.Equal("How to play", card.QuerySelector("h2")!.TextContent.Trim());
        Assert.True(card.PreviousElementSibling!.ClassList.Contains("cv-answer"));
        Assert.Equal(3, card.QuerySelectorAll("li").Length);
        Assert.Equal("Got it", cut.Find(".htp-close").TextContent.Trim());
    }

    [Fact]
    public void It_says_how_to_answer_with_an_example_that_comes_with_its_own_question()
    {
        // A number alone would be the answer itself on a day it was (PRD 01).
        var text = System.Text.RegularExpressions.Regex.Replace(Challenge().WaitForElement(".htp").TextContent, @"\s+", " ");

        Assert.Contains("For \"How many legs do 3 cats have?\" type 12, or 12 legs.", text);
        Assert.Contains("cold, warm or close", text);
        Assert.Contains("Yesterday's solution", text);
    }

    [Fact]
    public void Got_it_closes_the_note_and_the_browser_remembers_on_the_next_visit()
    {
        var cut = Challenge();
        GotIt(cut);

        Assert.False(NoteShown(cut));
        var stored = Stored();

        // The next visit: the browser gives back what was stored.
        BrowserRemembersGotIt(stored);
        var next = Challenge();
        Assert.False(NoteShown(next));
    }

    [Fact]
    public void It_is_not_shown_before_the_browser_says_it_has_not_closed_it()
    {
        // Shown and then taken away, it would make every returning visitor's page jump.
        var read = JSInterop.Setup<string>("localStorage.getItem", i => (string?)i.Arguments[0] == HowToPlay.ClosedKey);
        var cut = Challenge();

        Assert.False(NoteShown(cut));

        read.SetResult(null!);
        cut.WaitForAssertion(() => Assert.True(NoteShown(cut)));
    }

    [Fact]
    public void Storage_that_cannot_be_read_leaves_the_note_off_and_the_page_working()
    {
        // Got it couldn't be remembered there, so it would be back on every visit.
        JSInterop.Setup<string>("localStorage.getItem", i => (string?)i.Arguments[0] == HowToPlay.ClosedKey)
                 .SetException(new JSException("storage blocked"));
        var cut = Challenge();

        cut.Find("textarea.cv-input").Input("b");
        cut.Find("button.oad-btn-green").Click();

        cut.WaitForAssertion(() => Assert.Contains("Not quite", cut.Find(".cv-feedback").TextContent));
        Assert.False(NoteShown(cut));
    }

    [Fact]
    public void Got_it_moves_focus_to_the_answer_box_heading()
    {
        var cut = Challenge();
        var heading = cut.Find("#cv-answer-label").GetAttribute("blazor:elementreference");
        GotIt(cut);

        var focused = (ElementReference)JSInterop.VerifyFocusAsyncInvoke().Arguments[0]!;
        Assert.Equal((true, heading), (heading is { Length: > 0 }, focused.Id));
    }

    [Fact]
    public void On_a_phone_it_is_a_drop_down_that_starts_closed_and_opens_when_tapped()
    {
        var cut = Challenge();
        cut.WaitForAssertion(() => Assert.True(NoteShown(cut)));
        Assert.False(DropDownOpen(cut));

        cut.Find(".htp-toggle").Click();
        Assert.True(DropDownOpen(cut));

        cut.Find(".htp-toggle").Click();
        Assert.False(DropDownOpen(cut));
    }

    [Fact]
    public void The_drop_downs_button_is_named_by_the_heading_and_opens_the_points()
    {
        var cut = Challenge();
        var toggle = cut.Find(".htp-toggle");

        Assert.Equal("How to play", cut.Find("#" + toggle.GetAttribute("aria-labelledby")).TextContent.Trim());
        Assert.Equal(3, cut.Find("#" + toggle.GetAttribute("aria-controls")).QuerySelectorAll("li").Length);
        Assert.Equal("", toggle.TextContent.Trim());   // the heading's words aren't said twice
    }

    [Fact]
    public void On_a_phone_the_drop_down_stays_after_Got_it_and_starts_closed_next_visit()
    {
        // Got it is the laptop note's: the menu on a phone has no How to play, so this is the way.
        var cut = Challenge();
        cut.WaitForAssertion(() => Assert.True(NoteShown(cut)));
        cut.Find(".htp-toggle").Click();
        cut.Find(".htp-close").Click();

        Assert.True(Present(cut));
        BrowserRemembersGotIt(Stored());
        var next = Challenge();
        Assert.True(Present(next));
        Assert.False(DropDownOpen(next));
    }

    [Fact]
    public void It_is_not_on_yesterdays_solution()
    {
        var cut = Challenge(daily: false);

        cut.WaitForAssertion(() => Assert.DoesNotContain(
            JSInterop.Invocations["localStorage.getItem"],
            i => (string?)i.Arguments[0] == HowToPlay.ClosedKey));
        Assert.False(Present(cut));
    }

    [Fact]
    public void Once_solved_it_goes()
    {
        var cut = Challenge();
        cut.WaitForAssertion(() => Assert.True(NoteShown(cut)));

        cut.Find("textarea.cv-input").Input("a");
        cut.Find("button.oad-btn-green").Click();

        cut.WaitForAssertion(() => Assert.False(Present(cut)));
    }

    [Fact]
    public void Asked_for_it_shows_open_after_Got_it_and_after_solving_and_takes_focus()
    {
        var cut = Challenge();
        GotIt(cut);
        BrowserRemembersGotIt(Stored());

        var asked = Challenge(asked: true);
        Assert.True(NoteShown(asked));
        Assert.True(DropDownOpen(asked));
        LastFocused().ShouldBeElementReferenceTo(asked.Find("#htp-title"));

        asked.Find("textarea.cv-input").Input("a");
        asked.Find("button.oad-btn-green").Click();
        asked.WaitForAssertion(() => Assert.NotNull(asked.Find(".cv-solved")));
        Assert.True(NoteShown(asked));
    }

    [Fact]
    public void Asked_for_on_a_page_already_open_it_comes_back()
    {
        // From the bar on the home page itself: the same page, given the parameter again.
        var cut = Challenge();
        GotIt(cut);
        Assert.False(NoteShown(cut));

        cut.Render(p => p.Add(c => c.ShowHowToPlay, true));

        Assert.True(NoteShown(cut));
        Assert.True(DropDownOpen(cut));
    }

    [Theory]
    [InlineData("how-to-play", "Stumpty · How to play", true)]
    [InlineData("", "Stumpty · Challenge of the day", false)]
    public void The_bars_address_is_todays_challenge_with_how_to_play(string path, string title, bool asked)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(path);

        var page = Render<Home>();

        var tab = Render(page.FindComponent<PageTitle>().Instance.ChildContent!);
        Assert.Equal(title, tab.Markup.Trim());
        Assert.Equal(asked, page.FindComponent<ChallengeView>().Instance.ShowHowToPlay);
        Assert.Equal("Today's question?", page.Find(".cv-question-text").TextContent.Trim());
    }

    [Fact]
    public void The_bars_How_to_play_from_the_home_page_shows_it()
    {
        // The same page at both addresses, with no parameters, so the router alone doesn't draw it
        // again: in the browser, the bar's How to play did nothing from the home page.
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("");
        var page = Render<Home>();
        page.WaitForElement(".htp:not(.htp-note-hidden) .htp-close").Click();
        Assert.Single(page.FindAll(".htp.htp-note-hidden"));

        nav.NavigateTo("how-to-play");

        page.WaitForAssertion(() => Assert.Single(page.FindAll(".htp:not(.htp-note-hidden)")));
        Assert.Equal("Stumpty · How to play",
                     Render(page.FindComponent<PageTitle>().Instance.ChildContent!).Markup.Trim());
    }

    /// <summary>
    /// Which way it shows is the stylesheet's, as the server can't know the width: a drop-down at
    /// the width where the bar becomes the menu, which has no How to play; the note above it.
    /// </summary>
    [Fact]
    public void The_stylesheet_makes_it_a_drop_down_where_the_bar_becomes_the_menu()
    {
        var layout = File.ReadAllText(Path.Combine(RepoFiles.Root, "OneADay", "Components", "Layout", "MainLayout.razor.css"));
        Assert.Matches(@"@media \(max-width: 900px\) \{\s*\.oad-nav \{ display: none; \}", layout);

        var css = File.ReadAllText(Path.Combine(RepoFiles.Root, "OneADay", "Components", "HowToPlay.razor.css"));
        var phone = Block(css, "@media (max-width: 900px) {");
        var wide = css.Replace(phone, "");

        Assert.Equal("display: none;", Rule(wide, ".htp-note-hidden"));
        Assert.Equal("display: none;", Rule(wide, ".htp-toggle"));
        Assert.Equal("display: block;", Rule(phone, ".htp-note-hidden"));
        Assert.StartsWith("display: flex;", Rule(phone, ".htp-toggle"));
        Assert.Equal("display: none;", Rule(phone, ".htp:not(.htp-open) .htp-body"));
        Assert.Equal("display: none;", Rule(phone, ".htp-close"));
    }

    /// <summary>The block that opens with <paramref name="opening"/>, to its matching brace.</summary>
    private static string Block(string css, string opening)
    {
        var start = css.IndexOf(opening, StringComparison.Ordinal);
        Assert.True(start >= 0, opening);
        var depth = 0;
        for (var i = start; i < css.Length; i++)
        {
            if (css[i] == '{') depth++;
            if (css[i] == '}' && --depth == 0) return css[start..(i + 1)];
        }
        throw new InvalidDataException("Unclosed " + opening);
    }

    /// <summary>The declarations of the one rule for exactly <paramref name="selector"/>, comments left out.</summary>
    private static string Rule(string css, string selector)
    {
        var plain = System.Text.RegularExpressions.Regex.Replace(css, @"/\*.*?\*/", "", System.Text.RegularExpressions.RegexOptions.Singleline);
        var rules = System.Text.RegularExpressions.Regex.Matches(plain,
            @"(?:^|[{}])\s*" + System.Text.RegularExpressions.Regex.Escape(selector) + @"\s*\{([^}]*)\}");
        return System.Text.RegularExpressions.Regex.Replace(Assert.Single(rules).Groups[1].Value.Trim(), @"\s+", " ");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _env.Dispose();
        }
        base.Dispose(disposing);
    }
}
