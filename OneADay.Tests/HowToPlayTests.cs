using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using OneADay.Components;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// How to play (OAD-44, PRD 01): the gist of solving and answering, under the answer box on today's
/// challenge. Shown open until the browser's Got it, then folded into a drop-down right under the
/// answer box so anyone can reopen it without a header tab.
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

    private IRenderedComponent<ChallengeView> Challenge(bool daily = true) =>
        Render<ChallengeView>(p => p
            .Add(c => c.Teaser, _todays)
            .Add(c => c.IsDaily, daily));

    private static bool Present(IRenderedComponent<ChallengeView> cut) => cut.FindAll(".htp").Count > 0;

    /// <summary>Open first-time note mode (not folded into the drop-down).</summary>
    private static bool NoteShown(IRenderedComponent<ChallengeView> cut) =>
        cut.FindAll(".htp").SingleOrDefault() is { } htp && !htp.ClassList.Contains("htp-dropdown");

    /// <summary>Drop-down mode: after Got it, on return visits, and before storage responds.</summary>
    private static bool IsDropDown(IRenderedComponent<ChallengeView> cut) =>
        cut.FindAll(".htp").SingleOrDefault() is { } htp && htp.ClassList.Contains("htp-dropdown");

    /// <summary>The drop-down is open: its button says so, and the class the stylesheet reads is on.</summary>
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
    public void It_says_how_to_answer_with_an_example_and_does_not_mention_yesterdays_solution()
    {
        // A number alone would be the answer itself on a day it was (PRD 01).
        var text = System.Text.RegularExpressions.Regex.Replace(Challenge().WaitForElement(".htp").TextContent, @"\s+", " ");

        Assert.Contains("For \"How many legs do 3 cats have?\" type 12, or 12 legs.", text);
        Assert.Contains("cold, warm or close", text);
        Assert.Contains("appear tomorrow.", text);
        Assert.DoesNotContain("Yesterday's solution", text, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(Challenge().FindAll(".htp a"));
    }

    [Fact]
    public void Got_it_turns_it_into_a_closed_drop_down_and_the_browser_remembers_on_the_next_visit()
    {
        var cut = Challenge();
        GotIt(cut);

        Assert.True(IsDropDown(cut));
        Assert.False(DropDownOpen(cut));

        // Clicking the drop-down opens it; Got it stays inside and closes it again too.
        cut.Find(".htp-toggle").Click();
        Assert.True(DropDownOpen(cut));
        cut.Find(".htp-close").Click();
        Assert.True(IsDropDown(cut));
        Assert.False(DropDownOpen(cut));

        // Clicking the heading toggles it open and closed as well.
        cut.Find(".htp-toggle").Click();
        Assert.True(DropDownOpen(cut));
        cut.Find(".htp-toggle").Click();
        Assert.False(DropDownOpen(cut));

        // The next visit: the browser gives back what was stored, so it starts as a closed drop-down.
        BrowserRemembersGotIt(Stored());
        var next = Challenge();
        Assert.True(IsDropDown(next));
        Assert.False(DropDownOpen(next));
        next.Find(".htp-toggle").Click();
        Assert.True(DropDownOpen(next));
    }

    [Fact]
    public void It_starts_as_a_closed_drop_down_before_the_browser_says_it_has_not_closed_it()
    {
        // Starting collapsed prevents a layout jump for returning visitors.
        var read = JSInterop.Setup<string>("localStorage.getItem", i => (string?)i.Arguments[0] == HowToPlay.ClosedKey);
        var cut = Challenge();

        Assert.True(IsDropDown(cut));
        Assert.False(DropDownOpen(cut));

        read.SetResult(null!);
        cut.WaitForAssertion(() => Assert.True(NoteShown(cut)));
    }

    [Fact]
    public void Storage_that_cannot_be_read_leaves_it_as_a_closed_drop_down_and_the_page_working()
    {
        // Got it couldn't be remembered there, so staying as a closed drop-down avoids nagging
        // on every visit while still letting the visitor open it on demand.
        JSInterop.Setup<string>("localStorage.getItem", i => (string?)i.Arguments[0] == HowToPlay.ClosedKey)
                 .SetException(new JSException("storage blocked"));
        var cut = Challenge();

        cut.Find("textarea.cv-input").Input("b");
        cut.Find("button.oad-btn-green").Click();

        cut.WaitForAssertion(() => Assert.Contains("Not quite", cut.Find(".cv-feedback").TextContent));
        Assert.True(IsDropDown(cut));
        Assert.False(DropDownOpen(cut));
        cut.Find(".htp-toggle").Click();
        Assert.True(DropDownOpen(cut));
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
    public void The_drop_downs_button_is_named_by_the_heading_and_opens_the_points()
    {
        var cut = Challenge();
        var toggle = cut.Find(".htp-toggle");

        Assert.Equal("How to play", cut.Find("#" + toggle.GetAttribute("aria-labelledby")).TextContent.Trim());
        Assert.Equal(3, cut.Find("#" + toggle.GetAttribute("aria-controls")).QuerySelectorAll("li").Length);
        Assert.Equal("", toggle.TextContent.Trim());   // the heading's words aren't said twice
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

    /// <summary>
    /// Drop-down mode applies at every width once Got it is pressed (or on return visits), and
    /// phones always use the closed drop-down even before Got it.
    /// </summary>
    [Fact]
    public void The_stylesheet_makes_it_a_drop_down_after_Got_it_and_on_phones()
    {
        var css = File.ReadAllText(Path.Combine(RepoFiles.Root, "OneADay", "Components", "HowToPlay.razor.css"));
        var phone = Block(css, "@media (max-width: 900px) {");
        var wide = css.Replace(phone, "");

        // Wide screens: open note before Got it; drop-down once .htp-dropdown is set.
        Assert.Equal("display: none;", Rule(wide, ".htp-toggle"));
        Assert.StartsWith("display: flex;", Rule(wide, ".htp-dropdown .htp-toggle"));
        Assert.Equal("display: none;", Rule(wide, ".htp-dropdown:not(.htp-open) .htp-body"));

        // Phones: always a drop-down.
        Assert.StartsWith("display: flex;", Rule(phone, ".htp-toggle"));
        Assert.Equal("display: none;", Rule(phone, ".htp:not(.htp-open) .htp-body"));

        // Got it stays visible whenever the drop-down is open (never hidden by display: none).
        Assert.DoesNotContain(".htp-dropdown .htp-close", wide);
        Assert.DoesNotContain(".htp-close", phone);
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
