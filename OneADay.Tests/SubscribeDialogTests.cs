using System.Reflection;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OneADay.Components;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// The sign-up dialog. Two rules carry the whole feature, and both are invisible in the
/// markup: **the same screen for every outcome**, so nobody can test whether an address
/// is on the list, and **nothing queued unless the sign-up is new**, so the confirmation
/// can't be aimed at a stranger's inbox.
/// </summary>
public class SubscribeDialogTests : BunitContext
{
    private static readonly DateTime T0 = new(2026, 9, 11, 16, 0, 0, DateTimeKind.Utc);
    private const string Inbox = "Check your inbox";

    private readonly TestEnvironment _env = new();
    private readonly SubscriberStore _store;
    private readonly ConfirmationQueue _queue;

    public SubscribeDialogTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        _store = _env.NewSubscriberStore();
        _queue = new ConfirmationQueue(Options.Create(new EmailOptions
        {
            Enabled = true, To = "a@x.com", From = "a@x.com", Host = "h", AppPassword = "p",
        }));
        Services.AddSingleton(_store);
        Services.AddSingleton(_queue);
        Services.AddSingleton(Options.Create(new SiteOptions { BaseUrl = "https://site" }));

        // Every sign-up here comes from one address, so its daily allowance is reachable.
        Services.AddSingleton(new SignUpLimit(Options.Create(new SubscriptionOptions())));
        Services.AddSingleton<IHttpContextAccessor>(FixedHttpContextAccessor.From("203.0.113.7"));
    }

    /// <summary>How many confirmations are waiting to be sent.</summary>
    private int Queued()
    {
        var count = 0;
        while (_queue.Reader.TryRead(out _))
        {
            count++;
        }
        return count;
    }

    /// <summary>Opens the dialog and backdates its clock past the compose floor.</summary>
    private IRenderedComponent<SubscribeDialog> Open()
    {
        var dialog = Render<SubscribeDialog>();
        dialog.Find("button.sd-open").Click();

        var field = typeof(SubscribeDialog).GetField("_openedAt", BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException(
                "'_openedAt' not found on SubscribeDialog — was it renamed? These tests " +
                "depend on it to skip the compose floor.");
        field.SetValue(dialog.Instance, DateTime.UtcNow.AddMinutes(-2));

        return dialog;
    }

    private static void SignUp(IRenderedComponent<SubscribeDialog> dialog, string address, string? honeypot = null)
    {
        dialog.Find("#sd-email").Input(address);
        if (honeypot is not null)
        {
            dialog.Find("#sd-website").Input(honeypot);
        }
        dialog.Find("button.oad-btn-green").Click();
    }

    [Fact]
    public void A_new_address_is_stored_and_queues_exactly_one_confirmation()
    {
        // The control case. Without it, every test below would pass with the dialog
        // wired to nothing at all.
        var dialog = Open();

        SignUp(dialog, "reader@example.com");

        Assert.Equal(1, Queued());
        Assert.Equal((0, 1), _store.Counts);   // pending, not confirmed
        Assert.Contains(Inbox, dialog.Markup);
        Assert.Contains("spam folder", dialog.Markup);
    }

    [Fact]
    public void An_address_already_subscribed_sees_the_same_screen_and_queues_nothing()
    {
        // The anti-enumeration rule: "you're already subscribed" would let anyone test
        // whether an address reads this site.
        var token = _store.Request("reader@example.com", T0).Token!;
        _store.Confirm(token, T0);

        var dialog = Open();
        SignUp(dialog, "reader@example.com");

        Assert.Equal(0, Queued());
        Assert.Contains(Inbox, dialog.Markup);
    }

    [Fact]
    public void Signing_up_again_while_pending_sees_the_same_screen_and_queues_nothing()
    {
        _store.Request("reader@example.com", DateTime.UtcNow);

        var dialog = Open();
        SignUp(dialog, "reader@example.com");

        Assert.Equal(0, Queued());
        Assert.Contains(Inbox, dialog.Markup);
    }

    [Fact]
    public void A_honeypot_hit_sees_the_same_screen_and_nothing_is_stored_or_queued()
    {
        var dialog = Open();

        SignUp(dialog, "bot@example.com", honeypot: "http://spam.example");

        Assert.Equal(0, Queued());
        Assert.Equal((0, 0), _store.Counts);
        Assert.Contains(Inbox, dialog.Markup);   // never tell a script which check caught it
    }

    [Fact]
    public void A_submission_faster_than_the_floor_stores_and_queues_nothing()
    {
        var dialog = Render<SubscribeDialog>();
        dialog.Find("button.sd-open").Click();   // no backdating: the clock starts now

        SignUp(dialog, "bot@example.com");

        Assert.Equal(0, Queued());
        Assert.Equal((0, 0), _store.Counts);
        Assert.Contains(Inbox, dialog.Markup);
    }

    [Fact]
    public void An_unusable_address_is_the_one_message_allowed_to_differ()
    {
        var dialog = Open();

        SignUp(dialog, "not-an-address");

        Assert.Equal(0, Queued());
        Assert.Equal((0, 0), _store.Counts);
        Assert.DoesNotContain(Inbox, dialog.Markup);
        Assert.Contains("doesn't look like an email address", dialog.Markup);
    }

    [Fact]
    public void Past_an_addresses_daily_sign_ups_the_screen_is_the_same_and_nothing_is_stored_or_queued()
    {
        // One script mustn't spend the day's confirmations for everyone (security review,
        // 2026-09-28). And like every other refusal here, it must look like success.
        var allowed = new SubscriptionOptions().MaxSignUpsPerAddressPerDay;
        for (var i = 1; i <= allowed; i++)
        {
            SignUp(Open(), $"reader{i}@example.com");
        }
        Assert.Equal(allowed, Queued());   // the control: each allowed sign-up really sends

        var over = Open();
        SignUp(over, "one-more@example.com");

        Assert.Equal(0, Queued());
        Assert.Equal((0, allowed), _store.Counts);
        Assert.Contains(Inbox, over.Markup);
    }

    [Fact]
    public void A_caught_bot_never_uses_up_the_addresses_sign_ups()
    {
        // The bot check runs first, so a script on a shared address can't lock out the
        // household it shares it with.
        for (var i = 0; i < 5; i++)
        {
            SignUp(Open(), $"bot{i}@example.com", honeypot: "http://spam.example");
        }

        SignUp(Open(), "reader@example.com");

        Assert.Equal(1, Queued());
    }

    [Fact]
    public void The_confirmation_carries_an_absolute_link_with_the_subscribers_token()
    {
        // Relative links are meaningless in an inbox, and the token has to be the one
        // stored for that address or the link confirms nothing.
        var dialog = Open();
        SignUp(dialog, "reader@example.com");

        Assert.True(_queue.Reader.TryRead(out var mail));
        Assert.Equal("reader@example.com", mail!.To);
        var token = _store.FindByToken(ExtractToken(mail.Body));
        Assert.NotNull(token);
        Assert.Equal("reader@example.com", token!.Email);
        Assert.Contains($"https://site/subscribe/confirm?token=", mail.Body);
    }

    // ---- opened by the challenge after a solve (author's decision, 2026-12-16; PRD 15) --------

    [Fact]
    public void In_the_footer_it_starts_closed_behind_its_link()
    {
        // The control: the footer's sign-up is as it was.
        var dialog = Render<SubscribeDialog>();

        Assert.Equal("Get the daily challenge by email", dialog.Find("button.sd-open").TextContent.Trim());
        Assert.Empty(dialog.FindAll(".sd-dialog"));
    }

    [Fact]
    public void Drawn_by_a_page_it_opens_at_once_with_focus_and_no_link()
    {
        var dialog = Render<SubscribeDialog>(p => p.Add(c => c.OpenAtOnce, true));

        Assert.Single(dialog.FindAll(".sd-dialog"));
        Assert.Empty(dialog.FindAll("button.sd-open"));
        var focused = (ElementReference)JSInterop.VerifyFocusAsyncInvoke().Arguments[0]!;
        focused.ShouldBeElementReferenceTo(dialog.Find(".sd-dialog"));
    }

    [Fact]
    public void Drawn_by_a_page_it_opens_once_not_again_with_new_parameters()
    {
        // Opening again would empty what's been typed and restart the bot clock.
        var dialog = Render<SubscribeDialog>(p => p.Add(c => c.OpenAtOnce, true));
        dialog.Find("#sd-email").Input("reader@example.com");

        dialog.Render(p => p.Add(c => c.OpenAtOnce, true));

        Assert.Equal("reader@example.com", dialog.Find("#sd-email").GetAttribute("value"));
    }

    [Theory]
    [InlineData("close button")]
    [InlineData("Escape")]
    [InlineData("backdrop")]
    [InlineData("Done")]
    public void Every_way_of_closing_tells_the_page_once(string how)
    {
        // So the page can put focus back on its offer.
        var closed = 0;
        var dialog = Render<SubscribeDialog>(p => p.Add(c => c.OpenAtOnce, true).Add(c => c.OnClosed, () => closed++));

        switch (how)
        {
            case "close button":
                dialog.Find(".sd-close").Click();
                break;
            case "Escape":
                dialog.Find(".sd-dialog").KeyDown(new KeyboardEventArgs { Key = "Escape" });
                break;
            case "backdrop":
                dialog.Find(".sd-backdrop").Click();
                break;
            case "Done":
                SignUp(dialog, "reader@example.com");   // inside the floor: the same screen, nothing kept
                Assert.Contains(Inbox, dialog.Markup);
                dialog.Find("button.sd-full").Click();
                break;
        }

        Assert.Equal(1, closed);
        Assert.Empty(dialog.FindAll(".sd-dialog"));
    }

    [Fact]
    public void Keys_other_than_Escape_leave_it_open()
    {
        var closed = 0;
        var dialog = Render<SubscribeDialog>(p => p.Add(c => c.OpenAtOnce, true).Add(c => c.OnClosed, () => closed++));

        dialog.Find(".sd-dialog").KeyDown(new KeyboardEventArgs { Key = "Tab" });

        Assert.Equal(0, closed);
        Assert.Single(dialog.FindAll(".sd-dialog"));
    }

    private static string ExtractToken(string body)
    {
        var marker = "token=";
        var start = body.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
        var end = body.IndexOfAny([' ', '\r', '\n'], start);
        return end < 0 ? body[start..] : body[start..end];
    }

    protected override void Dispose(bool disposing)
    {
        _env.Dispose();
        base.Dispose(disposing);
    }
}
