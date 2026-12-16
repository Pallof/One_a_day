using System.Reflection;
using System.Text.RegularExpressions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OneADay.Components;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// The daily email, offered right after a solve (author's decision, 2026-12-16; PRD 15): the
/// footer's small link was hard to find. In the Correct dialog and the block that stays, on the
/// Challenge of the day only. It opens the footer's own sign-up, over the dialog, and the two
/// never share Escape, the backdrop or focus.
/// </summary>
public class ChallengeSignUpTests : BunitContext
{
    private const string Offer = "Get tomorrow's challenge by email";
    private const string RightAnswer = "marmalade";
    private const string WrongGuess = "pumpernickel";

    private static readonly DateOnly Today = new(2026, 11, 13);

    private static readonly BrainTeaser Teaser =
        TeaserFactory.On("2026-08-12", question: "Which zebrafinch question is this?", answer: RightAnswer,
            solution: "Because quokkas say so.");

    private readonly TestEnvironment _env = new();
    private readonly ConfirmationQueue _queue;

    public ChallengeSignUpTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<TimeProvider>(new ManualClock());
        Services.AddSingleton(_env.NewStatsStore());
        Services.AddScoped<CurrentTeaserContext>();
        Services.AddDataProtection();
        Services.AddScoped<ProtectedLocalStorage>();
        Services.AddMetrics(_env, new InMemoryNoteStorage());
        Services.AddGrading(_env);
        Services.AddStreaks();

        // What the sign-up needs, as in SubscribeDialogTests.
        _queue = new ConfirmationQueue(Options.Create(new EmailOptions
        {
            Enabled = true, To = "a@x.com", From = "a@x.com", Host = "h", AppPassword = "p",
        }));
        Services.AddSingleton(_env.NewSubscriberStore());
        Services.AddSingleton(_queue);
        Services.AddSingleton(Options.Create(new SiteOptions { BaseUrl = "https://site" }));
        Services.AddSingleton(new SignUpLimit(Options.Create(new SubscriptionOptions())));
        Services.AddSingleton<IHttpContextAccessor>(FixedHttpContextAccessor.From("203.0.113.7"));
    }

    private IRenderedComponent<ChallengeView> Challenge(bool daily = true) =>
        Render<ChallengeView>(p => p.Add(c => c.Teaser, Teaser).Add(c => c.IsDaily, daily).Add(c => c.Day, Today));

    private static void Answer(IRenderedComponent<ChallengeView> cut, string text)
    {
        cut.Find("textarea.cv-input").Input(text);
        cut.Find("button.oad-btn-green").Click();
    }

    /// <summary>A solved Challenge of the day, its dialog up.</summary>
    private IRenderedComponent<ChallengeView> Solved()
    {
        var cut = Challenge();
        Answer(cut, RightAnswer);
        return cut;
    }

    /// <summary>The elements given focus, in order.</summary>
    private string[] Focused() =>
        JSInterop.Invocations.Where(i => i.Identifier == "Blazor._internal.domWrapper.focus")
            .Select(i => ((ElementReference)i.Arguments[0]!).Id).ToArray();

    private static string RefOf(AngleSharp.Dom.IElement element) => element.GetAttribute("blazor:elementReference")!;

    private static FieldInfo Field(string name) =>
        typeof(ChallengeView).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)
        ?? throw new InvalidOperationException($"'{name}' not found on ChallengeView: was it renamed?");

    /// <summary>
    /// The page's own reference to an offer: "dialog" or "block". bUnit's markup carries an element's
    /// reference only on the render that first draws it, and the offers are drawn before they're pressed.
    /// </summary>
    private static string OfferRef(IRenderedComponent<ChallengeView> cut, string which) =>
        ((ElementReference)Field(which == "dialog" ? "_dialogSignUpOffer" : "_blockSignUpOffer").GetValue(cut.Instance)!).Id;

    // ---- where it shows ------------------------------------------------------------------

    [Fact]
    public void No_offer_before_a_solve_not_even_after_a_wrong_answer()
    {
        var cut = Challenge();
        Assert.Empty(cut.FindAll(".cv-signup"));

        Answer(cut, WrongGuess);

        Assert.Contains("Not quite", cut.Find(".cv-feedback").TextContent);   // the control: it was answered
        Assert.Empty(cut.FindAll(".cv-signup"));
    }

    [Fact]
    public void A_solve_offers_it_in_the_dialog_and_in_the_block_that_stays()
    {
        var cut = Solved();

        Assert.Equal(Offer, cut.Find(".cv-solved .cv-signup").TextContent.Trim());
        Assert.Equal(Offer, cut.Find(".cv-next .cv-signup").TextContent.Trim());
        Assert.Equal(2, cut.FindAll(".cv-signup").Count);
        Assert.All(cut.FindAll(".cv-signup"), offer => Assert.Equal("dialog", offer.GetAttribute("aria-haspopup")));
        Assert.Empty(cut.FindComponents<SubscribeDialog>());   // drawn only once it's asked for
    }

    [Fact]
    public void Only_on_the_Challenge_of_the_day()
    {
        var cut = Challenge(daily: false);

        Answer(cut, RightAnswer);

        Assert.Contains("Correct!", cut.Find(".cv-feedback").TextContent);   // the control: it was solved
        Assert.Empty(cut.FindAll(".cv-signup"));
    }

    [Fact]
    public void In_the_dialog_it_follows_Challenge_a_friend_and_comes_before_the_solution()
    {
        // Above the solution, which can be long enough to push the dialog's end out of a laptop's
        // sight, so a long one never hides it.
        var dialog = Solved().Find(".cv-solved").InnerHtml;

        var share = dialog.IndexOf("cv-solved-share", StringComparison.Ordinal);
        var offer = dialog.IndexOf("cv-solved-signup", StringComparison.Ordinal);
        var solution = dialog.IndexOf("cv-solved-solution", StringComparison.Ordinal);
        Assert.True(share >= 0 && share < offer && offer < solution, $"share {share}, offer {offer}, solution {solution}");
    }

    [Fact]
    public void It_looks_like_a_link_so_its_quieter_than_Challenge_a_friend()
    {
        var cut = Solved();

        Assert.All(cut.FindAll(".cv-signup"), offer => Assert.DoesNotContain("oad-btn", offer.ClassName));
        var rule = Rule(Css("ChallengeView.razor.css"), ".cv-signup");
        Assert.Contains("background: none;", rule);
        Assert.Contains("text-decoration: underline;", rule);
    }

    // ---- opening it ----------------------------------------------------------------------

    [Fact]
    public void The_dialogs_offer_opens_the_footers_sign_up_over_the_dialog()
    {
        var cut = Solved();

        cut.Find(".cv-solved .cv-signup").Click();

        var signUp = cut.FindComponent<SubscribeDialog>();
        Assert.Equal("Stumpty, in your inbox", signUp.Find("#sd-title").TextContent.Trim());
        Assert.Empty(signUp.FindAll("button.sd-open"));   // no second footer link
        Assert.Single(cut.FindAll(".cv-solved"));         // the dialog stays under it
        Assert.Equal(RefOf(cut.Find(".sd-dialog")), Focused().Last());
    }

    [Fact]
    public void The_sign_up_is_drawn_outside_the_dialog()
    {
        // Inside, its Escape would reach the dialog's too, and the dialog's transform would hold its
        // fixed backdrop to the dialog's own box.
        var cut = Solved();

        cut.Find(".cv-solved .cv-signup").Click();

        Assert.Single(cut.FindAll(".sd-dialog"));
        Assert.Empty(cut.FindAll(".cv-solved .sd-dialog, .cv-solved .sd-backdrop, .cv .sd-dialog"));
    }

    [Fact]
    public void The_blocks_offer_opens_it_too()
    {
        var cut = Solved();
        cut.Find(".cv-solved-close").Click();
        Assert.Empty(cut.FindAll(".cv-solved"));

        cut.Find(".cv-next .cv-signup").Click();

        Assert.Single(cut.FindAll(".sd-dialog"));
        Assert.Equal(RefOf(cut.Find(".sd-dialog")), Focused().Last());
    }

    [Fact]
    public void The_sign_up_sits_over_the_solve_dialog()
    {
        static int Z(string file, string selector) =>
            int.Parse(Regex.Match(Rule(Css(file), selector), @"z-index:\s*(\d+);").Groups[1].Value);

        var solveTop = Math.Max(Z("ChallengeView.razor.css", ".cv-solved-backdrop"), Z("ChallengeView.razor.css", ".cv-solved"));

        Assert.True(Z("SubscribeDialog.razor.css", ".sd-backdrop") > solveTop);
        Assert.True(Z("SubscribeDialog.razor.css", ".sd-dialog") > Z("SubscribeDialog.razor.css", ".sd-backdrop"));
    }

    // ---- closing it ----------------------------------------------------------------------

    [Fact]
    public void Escape_closes_the_sign_up_alone_and_a_second_Escape_the_dialog()
    {
        var cut = Solved();
        cut.Find(".cv-solved .cv-signup").Click();

        cut.Find(".sd-dialog").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Empty(cut.FindAll(".sd-dialog"));
        Assert.Single(cut.FindAll(".cv-solved"));
        cut.Find(".cv-solved").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        Assert.Empty(cut.FindAll(".cv-solved"));
    }

    [Fact]
    public void Its_backdrop_closes_the_sign_up_alone()
    {
        var cut = Solved();
        cut.Find(".cv-solved .cv-signup").Click();

        cut.Find(".sd-backdrop").Click();

        Assert.Empty(cut.FindAll(".sd-dialog, .sd-backdrop"));
        Assert.Single(cut.FindAll(".cv-solved"));
    }

    [Fact]
    public void Closed_it_opens_again_afresh()
    {
        var cut = Solved();
        cut.Find(".cv-solved .cv-signup").Click();
        cut.Find("#sd-email").Input("half-typed");
        cut.Find(".sd-close").Click();

        cut.Find(".cv-solved .cv-signup").Click();

        Assert.Single(cut.FindAll(".sd-dialog"));
        Assert.Equal("", cut.Find("#sd-email").GetAttribute("value"));
    }

    [Theory]
    [InlineData(".cv-solved", "dialog")]
    [InlineData(".cv-next", "block")]
    public void Closing_the_sign_up_puts_focus_back_on_the_offer_that_opened_it(string where, string which)
    {
        var cut = Solved();
        Assert.NotEqual(OfferRef(cut, "dialog"), OfferRef(cut, "block"));
        if (where == ".cv-next")
        {
            cut.Find(".cv-solved-close").Click();
        }
        cut.Find($"{where} .cv-signup").Click();

        cut.Find(".sd-close").Click();

        Assert.Empty(cut.FindAll(".sd-dialog"));
        Assert.Equal(OfferRef(cut, which), Focused().Last());
    }

    [Fact]
    public void Signing_up_from_the_solve_sends_one_confirmation_and_Done_goes_back_to_the_offer()
    {
        // The footer's sign-up itself, rules and all: the same screen, one confirmation.
        var cut = Solved();
        cut.Find(".cv-solved .cv-signup").Click();
        typeof(SubscribeDialog).GetField("_openedAt", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(cut.FindComponent<SubscribeDialog>().Instance, DateTime.UtcNow.AddMinutes(-2));   // past the bot floor

        cut.Find("#sd-email").Input("reader@example.com");
        cut.Find(".sd-dialog button.oad-btn-green").Click();

        Assert.Equal("Check your inbox", cut.Find("#sd-title").TextContent.Trim());
        Assert.True(_queue.Reader.TryRead(out var mail));
        Assert.Equal("reader@example.com", mail!.To);
        Assert.False(_queue.Reader.TryRead(out _));

        cut.Find(".sd-dialog button.sd-full").Click();   // Done

        Assert.Empty(cut.FindAll(".sd-dialog"));
        Assert.Equal(OfferRef(cut, "dialog"), Focused().Last());
    }

    // ---- the page around it --------------------------------------------------------------

    [Fact]
    public void What_was_typed_survives_the_countdowns_redraws()
    {
        // The page redraws every second for its countdown; drawing or opening the sign-up afresh
        // then would empty the box and restart its bot clock.
        var cut = Solved();
        cut.Find(".cv-solved .cv-signup").Click();
        cut.Find("#sd-email").Input("reader@example.com");

        cut.Render();

        Assert.Equal("reader@example.com", cut.Find("#sd-email").GetAttribute("value"));
    }

    [Fact]
    public void A_new_puzzle_takes_the_sign_up_away_with_the_solve()
    {
        var cut = Solved();
        cut.Find(".cv-solved .cv-signup").Click();

        cut.Render(p => p.Add(c => c.Teaser, TeaserFactory.On("2026-08-13", question: "Another?", answer: "b")));

        Assert.Equal("Another?", cut.Find(".cv-question-text").TextContent.Trim());
        Assert.Empty(cut.FindAll(".sd-dialog, .cv-signup"));
    }

    [Fact]
    public void A_new_puzzle_aims_no_focus_at_an_offer_that_has_gone()
    {
        // The browser's word on the redraw that closed the sign-up can come in after a new puzzle
        // has taken the offers away (as with the dialog, 2026-12-06); focusing one then would throw.
        var cut = Solved();
        Field("_focusSignUpOffer").SetValue(cut.Instance, true);   // the sign-up has just closed
        var before = Focused().Length;

        cut.Render(p => p.Add(c => c.Teaser, TeaserFactory.On("2026-08-13", question: "Another?", answer: "b")));

        Assert.Empty(cut.FindAll(".cv-signup"));
        Assert.Equal(before, Focused().Length);
    }

    // ---- the stylesheets -----------------------------------------------------------------

    private static string Css(string file) =>
        File.ReadAllText(Path.Combine(RepoFiles.Root, "OneADay", "Components", file));

    private static string Rule(string css, string selector) =>
        Regex.Match(css, @"(?m)^" + Regex.Escape(selector) + @"\s*\{([^}]*)\}").Groups[1].Value;

    protected override void Dispose(bool disposing)
    {
        _env.Dispose();
        base.Dispose(disposing);
    }
}
