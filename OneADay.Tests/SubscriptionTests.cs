using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// Daily-challenge subscriptions: address validation, the subscriber lifecycle, and the
/// 7am digest.
///
/// <para>The properties worth pinning are mostly about <b>not</b> doing things — not
/// emailing an address that never confirmed, not sending the same challenge twice, not
/// leaking who is subscribed, not putting an answer in an inbox. Each of those fails
/// silently and in a way a subscriber would notice before the author did.</para>
/// </summary>
public class SubscriptionTests
{
    private static readonly DateTime T0 = new(2026, 9, 11, 16, 0, 0, DateTimeKind.Utc);

    // ==== address validation ====================================================

    [Theory]
    [InlineData("reader@example.com", "reader@example.com")]
    [InlineData("  Reader@Example.COM  ", "reader@example.com")]   // trimmed, lowered
    [InlineData("first.last+tag@sub.example.co.uk", "first.last+tag@sub.example.co.uk")]
    public void Valid_addresses_are_normalised(string raw, string expected)
    {
        Assert.Equal(expected, EmailAddress.Normalise(raw));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("no-at-sign.com")]
    [InlineData("two@@example.com")]
    [InlineData("a@b@example.com")]
    [InlineData("@example.com")]
    [InlineData("reader@")]
    [InlineData("reader@localhost")]            // valid syntax, useless for a newsletter
    [InlineData("reader@.example.com")]
    [InlineData("with space@example.com")]
    [InlineData("Bob <bob@example.com>")]
    // The rows above are each caught twice, by a check of our own and again by MailAddress.
    // The ones below each get past everything but one check, so every check has a row that
    // fails without it (test audit, 2026-09-28).
    [InlineData("Bob<bob@example.com>")]        // display-name form MailAddress accepts
    [InlineData("\"with space\"@example.com")]  // a quoted space MailAddress accepts
    [InlineData("\"a@b\"@example.com")]         // a quoted second @ MailAddress accepts
    [InlineData("reader@example..com")]         // left to MailAddress alone
    [InlineData("reader@example.com.")]         // left to the trailing-dot check alone
    public void Unusable_addresses_are_rejected(string? raw)
    {
        Assert.Null(EmailAddress.Normalise(raw));
    }

    [Theory]
    [InlineData("reader@example.com\r\nBcc: victim@example.com")]
    [InlineData("reader@example.com\nX-Injected: yes")]
    [InlineData("reader@example.com\r")]
    public void Line_breaks_are_rejected_before_they_can_reach_a_mail_header(string raw)
    {
        // This value becomes the To header. A CR/LF there is header injection — it would
        // let a sign-up add its own Bcc and turn the site into a spam relay.
        Assert.Null(EmailAddress.Normalise(raw));
    }

    [Fact]
    public void Overlong_addresses_are_rejected()
    {
        var address = new string('a', EmailAddress.MaxLength) + "@example.com";
        Assert.Null(EmailAddress.Normalise(address));
    }

    [Theory]
    [InlineData("danielsing@gmail.com", "d********g@gmail.com")]
    [InlineData("ab@example.com", "a*@example.com")]
    [InlineData("a@example.com", "a*@example.com")]
    public void Masking_hides_the_local_part_but_keeps_it_recognisable(string address, string expected)
    {
        Assert.Equal(expected, EmailAddress.Mask(address));
    }

    // ==== the subscriber lifecycle ==============================================

    [Fact]
    public void A_new_address_is_stored_pending_and_asks_for_a_confirmation()
    {
        using var env = new TestEnvironment();
        var store = env.NewSubscriberStore();

        var result = store.Request("reader@example.com", T0);

        Assert.Equal(SubscribeOutcome.SendConfirmation, result.Outcome);
        Assert.NotNull(result.Token);
        Assert.Equal((0, 1), store.Counts);   // pending, not confirmed
    }

    [Fact]
    public void Signing_up_twice_in_a_row_sends_only_one_confirmation()
    {
        // Without this the form is a way to fill a stranger's inbox: submit their
        // address fifty times, and they get fifty emails from us.
        using var env = new TestEnvironment();
        var store = env.NewSubscriberStore();

        store.Request("reader@example.com", T0);
        var again = store.Request("reader@example.com", T0.AddMinutes(5));

        Assert.Equal(SubscribeOutcome.AlreadyPending, again.Outcome);
        Assert.Null(again.Token);
        Assert.Equal((0, 1), store.Counts);   // no duplicate record either
    }

    [Fact]
    public void A_stale_pending_sign_up_can_ask_again_after_a_day()
    {
        using var env = new TestEnvironment();
        var store = env.NewSubscriberStore();

        var first = store.Request("reader@example.com", T0);
        var later = store.Request("reader@example.com", T0 + SubscriberStore.ConfirmationResendAfter);

        Assert.Equal(SubscribeOutcome.SendConfirmation, later.Outcome);
        Assert.Equal(first.Token, later.Token);   // same link still works
    }

    [Fact]
    public void Re_subscribing_a_confirmed_address_sends_nothing()
    {
        using var env = new TestEnvironment();
        var store = env.NewSubscriberStore();
        var token = store.Request("reader@example.com", T0).Token;
        store.Confirm(token, T0);

        var again = store.Request("reader@example.com", T0.AddDays(3));

        Assert.Equal(SubscribeOutcome.AlreadyConfirmed, again.Outcome);
        Assert.Null(again.Token);
    }

    [Fact]
    public void Confirming_with_the_right_token_activates_the_subscription()
    {
        using var env = new TestEnvironment();
        var store = env.NewSubscriberStore();
        var token = store.Request("reader@example.com", T0).Token;

        Assert.True(store.Confirm(token, T0));
        Assert.True(store.FindByToken(token)!.IsConfirmed);
        Assert.Equal((1, 0), store.Counts);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-real-token")]
    public void A_wrong_token_confirms_and_unsubscribes_nothing(string? token)
    {
        using var env = new TestEnvironment();
        var store = env.NewSubscriberStore();
        store.Request("reader@example.com", T0);

        Assert.False(store.Confirm(token, T0));
        Assert.False(store.Unsubscribe(token));
        Assert.Equal((0, 1), store.Counts);   // the real sign-up is untouched
    }

    [Fact]
    public void Confirming_twice_is_harmless()
    {
        using var env = new TestEnvironment();
        var store = env.NewSubscriberStore();
        var token = store.Request("reader@example.com", T0).Token;

        store.Confirm(token, T0);
        var firstConfirmedAt = store.FindByToken(token)!.ConfirmedAt;
        store.Confirm(token, T0.AddHours(5));

        Assert.Equal(firstConfirmedAt, store.FindByToken(token)!.ConfirmedAt);
    }

    [Fact]
    public void Unsubscribing_deletes_the_address_rather_than_flagging_it()
    {
        using var env = new TestEnvironment();
        var store = env.NewSubscriberStore();
        var token = store.Request("reader@example.com", T0).Token;
        store.Confirm(token, T0);

        Assert.True(store.Unsubscribe(token));

        Assert.Null(store.FindByToken(token));
        Assert.Equal((0, 0), store.Counts);
        Assert.DoesNotContain("reader@example.com", env.ReadDataFile("subscribers.json"));
    }

    [Fact]
    public void Tokens_are_long_random_and_unrelated_to_the_address()
    {
        using var env = new TestEnvironment();
        var store = env.NewSubscriberStore();

        var tokens = Enumerable.Range(0, 200)
            .Select(i => store.Request($"reader{i}@example.com", T0).Token!)
            .ToList();

        Assert.All(tokens, t => Assert.Equal(64, t.Length));   // 256 bits, hex
        Assert.Equal(tokens.Count, tokens.Distinct().Count());

        // Unrelated to the address: the same address signing up afresh elsewhere gets a
        // different token. A token computed from the address (a hash of it, say) would pass
        // everything above — hex never contains "reader" — and fail here.
        using var elsewhere = new TestEnvironment();
        var again = elsewhere.NewSubscriberStore().Request("reader0@example.com", T0).Token;
        Assert.NotEqual(tokens[0], again);
    }

    [Fact]
    public void Unconfirmed_sign_ups_expire_but_confirmed_ones_never_do()
    {
        // An address that never confirmed was never consent to keep it.
        using var env = new TestEnvironment();
        var store = env.NewSubscriberStore();
        store.Request("abandoned@example.com", T0);
        var keeper = store.Request("keeper@example.com", T0).Token;
        store.Confirm(keeper, T0);

        var removed = store.PruneExpired(T0 + SubscriberStore.PendingExpiry + TimeSpan.FromMinutes(1));

        Assert.Equal(1, removed);
        Assert.Equal((1, 0), store.Counts);
        // Persisted, so an expired pending address never comes back after a restart.
        Assert.Equal((1, 0), env.NewSubscriberStore().Counts);
    }

    [Fact]
    public void Subscriptions_survive_a_restart()
    {
        using var env = new TestEnvironment();
        var token = env.NewSubscriberStore().Request("reader@example.com", T0).Token;
        env.NewSubscriberStore().Confirm(token, T0);

        Assert.True(env.NewSubscriberStore().FindByToken(token)!.IsConfirmed);
    }

    [Fact]
    public void The_subscriber_file_can_never_be_committed()
    {
        // The whole point of keeping addresses in App_Data/ is that it is gitignored.
        // Proven by asking git itself rather than reading .gitignore: a later line such as
        // "!OneADay/App_Data/" would undo the rule while the rule's own line still read the
        // same, and this is the one file in the project that would put other people's data
        // on the public repo.
        using var git = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "git",
            ArgumentList = { "check-ignore", "--quiet", "OneADay/App_Data/subscribers.json" },
            WorkingDirectory = FindRepoRoot(),
            UseShellExecute = false,
        })!;
        git.WaitForExit();

        Assert.Equal(0, git.ExitCode);   // 0 = ignored; 1 = would be committed
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, ".gitignore")))
        {
            dir = dir.Parent;
        }
        return dir?.FullName ?? throw new InvalidOperationException("Couldn't find the repo root.");
    }

    // ==== email content =========================================================

    private static readonly DigestLinks Links =
        new("https://site/", "https://site/unsubscribe?token=abc123", "https://site/twentyfour/blitz");

    private static MailContent Digest(string question = "Q?", DigestPicture? picture = null,
                                      Difficulty difficulty = Difficulty.Easy) =>
        SubscriptionMail.Digest(new DateOnly(2026, 9, 11), difficulty, question, picture, Links);

    /// <summary>What a reader sees in the HTML version, entities and all resolved.</summary>
    private static string Rendered(MailContent mail) => WebUtility.HtmlDecode(mail.Html);

    [Fact]
    public void The_digest_carries_the_question_in_both_versions_and_never_offers_a_hint()
    {
        // A reader may only ever see one version, so the question is in both, and neither
        // promises a hint: the site's spoiler rules live on the site. Whether the answer can
        // leak is a question for the whole send, not this template — Digest is never handed
        // one — so it's pinned in The_digest_matches_the_challenge_on_the_site_and_leaks_nothing.
        var mail = Digest("What has keys but can't open locks?", difficulty: Difficulty.Hard);

        foreach (var version in new[] { mail.Body, Rendered(mail) })
        {
            Assert.Contains("What has keys but can't open locks?", version);
            // The footer's tagline says there are none ("No hints, no archive.", the author's words of
            // 2026-12-05); anything else about a hint would be an offer.
            Assert.DoesNotContain("hint", version.Replace("No hints, no archive.", ""), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Every_digest_carries_its_unsubscribe_link_in_both_versions()
    {
        var mail = Digest();

        Assert.Contains("https://site/unsubscribe?token=abc123", mail.Body);
        Assert.Contains("href=\"https://site/unsubscribe?token=abc123\"", mail.Html);
    }

    [Fact]
    public void Both_versions_link_to_todays_challenge()
    {
        var mail = Digest();

        // The button itself: the header's wordmark links to the site too, so any link there
        // would pass for it.
        Assert.Matches(@"<a href=""https://site/""[^>]*>Solve today's challenge</a>", Rendered(mail));
        Assert.Contains("Solve today's challenge: https://site/", mail.Body);
    }

    /// <summary>
    /// Under the button, both versions invite the reader to 24 Blitz (the author's request,
    /// 2026-12-05): the styled one with "24 Blitz" as the link, the plain one with the address.
    /// </summary>
    [Fact]
    public void Both_versions_invite_the_reader_to_24_Blitz()
    {
        var mail = Digest();

        Assert.Matches(@"Got five minutes\? Try <a href=""https://site/twentyfour/blitz""[^>]*>24 Blitz</a>: make 24 from as many hands as you can\.",
            Rendered(mail));
        Assert.Contains("Got five minutes? Try 24 Blitz: make 24 from as many hands as you can.\nhttps://site/twentyfour/blitz",
            mail.Body.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void A_teaser_with_a_picture_shows_it_and_says_what_it_shows()
    {
        // The styled version shows the picture under the question, with its description for an
        // app that holds pictures back. The plain one can't show it, so it describes it and says
        // where to look (PRD 15).
        var picture = new DigestPicture("https://site/teaser-images/poles.png", "Two poles, d = ? apart.");
        var mail = Digest(picture: picture);

        Assert.Matches(@"<img src=""https://site/teaser-images/poles.png"" alt=""Two poles, d = \? apart."" width=""544""", mail.Html);
        Assert.Contains("(Picture: Two poles, d = ? apart. See it on the site.)", mail.Body);

        var plain = Digest();
        Assert.DoesNotContain("teaser-images", plain.Html);
        Assert.DoesNotContain("Picture", plain.Body);
    }

    [Fact]
    public void No_email_carries_the_brain_emoji()
    {
        // The duck replaced it on the site (PRD 09); the emails kept it in their header badge
        // and footer line until 2026-10-18. The header now shows the duck from the site.
        var mails = new[]
        {
            SubscriptionMail.Confirmation("https://site/subscribe/confirm?token=t", "https://site/"),
            Digest(),
            Digest(picture: new DigestPicture("https://site/teaser-images/p.png", "p")),
        };

        foreach (var mail in mails)
        {
            foreach (var version in new[] { mail.Body, mail.Html, Rendered(mail) })
            {
                Assert.DoesNotContain("🧠", version);
                Assert.DoesNotContain("&#129504;", version);
            }
            Assert.Contains("<img src=\"https://site/img/stumpty-mark.png\"", mail.Html);
        }
    }

    [Fact]
    public void Teaser_text_is_encoded_so_it_cannot_become_markup()
    {
        // Teasers come from the author, not visitors — but a question about "a < b" must
        // arrive as text, and a pasted tag must never become a live element in an inbox.
        var mail = Digest("Is 3 < 5 & 5 > 3? <script>alert(1)</script>");

        Assert.DoesNotContain("<script>", mail.Html);
        Assert.Contains("&lt;script&gt;", mail.Html);
        Assert.Contains("Is 3 < 5 & 5 > 3?", Rendered(mail));
    }

    /// <summary>
    /// The difficulty is the site's: a stump's rings and the word, both in the level's colour (issue
    /// 70, fix 2). The rings are pictures on the site, one for each level, so each must be there.
    /// </summary>
    [Theory]
    [InlineData(Difficulty.Easy, "#256B49")]
    [InlineData(Difficulty.Medium, "#9A6700")]
    [InlineData(Difficulty.Hard, "#B03A2E")]
    [InlineData(Difficulty.Diabolical, "#5B2A86")]
    public void The_difficulty_shows_the_sites_rings_and_word_in_its_colour(Difficulty level, string colour)
    {
        var mail = Digest(difficulty: level);
        var name = level.ToString().ToLowerInvariant();

        Assert.Matches(
            $@"<span style=""[^""]*color:{colour};""><img src=""https://site/img/rings-{name}.png""[^>]*alt=""""[^>]*>{level}</span>",
            mail.Html);
        Assert.True(File.Exists(Path.Combine(FindRepoRoot(), "OneADay", "wwwroot", "img", $"rings-{name}.png")),
            $"rings-{name}.png isn't in wwwroot/img, so the email would show a broken picture");
        Assert.Contains($"· {level}", mail.Subject);
    }

    /// <summary>
    /// Like today's page (issue 70, fixes 1 and 3): one small line gives the date, the page's name
    /// and the difficulty, and the question is the headline under it, large, with no title over it,
    /// no card around it and no "Question:" label. Then the button.
    /// </summary>
    [Fact]
    public void The_question_is_the_headline_under_one_small_line()
    {
        // The body only: the subject in the head's title has the date and level too.
        var page = Rendered(Digest("What has keys but can't open locks?", difficulty: Difficulty.Hard));
        var html = page[page.IndexOf("<body", StringComparison.Ordinal)..];

        var order = new[] { "Friday, September 11", "Challenge of the day", ">Hard<",
                            ">What has keys but can't open locks?<", ">Solve today's challenge<" }
            .Select(text => html.IndexOf(text, StringComparison.Ordinal)).ToList();
        Assert.DoesNotContain(-1, order);
        Assert.Equal(order.Order(), order);

        Assert.Contains("font-size:25px;line-height:36px;letter-spacing:-0.1px;color:#22334D;\">What has keys", html);
        Assert.DoesNotContain("Question:", html);
        Assert.DoesNotContain("<h1", html);
        // The question's on the page, not in a card: nothing before it opens a card's table.
        Assert.DoesNotContain("border:1px solid", html[..order[3]]);
    }

    /// <summary>
    /// A phone shows the date and the difficulty only, to keep the line to one row, as the site does;
    /// the page's name sits in the part the phone hides.
    /// </summary>
    [Fact]
    public void On_a_phone_the_line_drops_the_pages_name()
    {
        var mail = Digest();

        Assert.Matches(@"<span class=""oad-name"">[^<]*<span[^>]*>&nbsp;·&nbsp;</span> Challenge of the day</span>", mail.Html);
        // Inside the phone's rules, not after them: a run of rules, then this one.
        Assert.Matches(@"@media \(max-width: 520px\) \{(?:\s*\.[^{]+\{[^}]*\})*\s*\.oad-name \{ display: none !important; \}", mail.Html);
    }

    /// <summary>
    /// Past the same length as on the site (QuestionLines.LongQuestion), the question is set smaller,
    /// so the longest don't arrive as a wall of big type.
    /// </summary>
    [Fact]
    public void A_long_question_is_set_smaller_as_on_the_site()
    {
        var atTheLimit = new string('a', OneADay.Components.QuestionLines.LongQuestion);
        var past = atTheLimit + "a";

        Assert.Contains($"font-size:25px;line-height:36px;letter-spacing:-0.1px;color:#22334D;\">{atTheLimit}<", Digest(atTheLimit).Html);
        Assert.Contains($"font-size:20px;line-height:30px;color:#22334D;\">{past}<", Digest(past).Html);
    }

    /// <summary>
    /// The emails draw corners like the site (issue 70, fix 4): 6px or less, cards with no shadow,
    /// and no gold rule under a title. Pills (999px) are only the summary's "too few to judge" tags.
    /// </summary>
    [Fact]
    public void Every_email_has_the_sites_corners_and_no_shadow_or_gold_rule()
    {
        var htmls = new[]
        {
            SubscriptionMail.Confirmation("https://site/subscribe/confirm?token=t", "https://site/").Html,
            Digest().Html,
            Digest(picture: new DigestPicture("https://site/teaser-images/p.png", "p")).Html,
        };

        foreach (var html in htmls)
        {
            var radii = Regex.Matches(html, @"border-radius:(\d+)px").Select(m => int.Parse(m.Groups[1].Value)).ToList();
            Assert.NotEmpty(radii);
            Assert.All(radii, r => Assert.InRange(r, 1, 6));
            Assert.DoesNotContain("box-shadow", html);
            Assert.DoesNotContain("#F0A500", html);   // the gold rule's colour
        }
    }

    /// <summary>The titles of the other emails sit on the left, like the site's page titles.</summary>
    [Fact]
    public void The_confirmations_title_is_on_the_left()
    {
        var html = SubscriptionMail.Confirmation("https://site/subscribe/confirm?token=t", "https://site/").Html;

        var title = Regex.Match(html, @"<h1 [^>]*>Confirm your email</h1>").Value;
        Assert.NotEmpty(title);
        Assert.DoesNotContain("text-align:center", title);
    }

    [Fact]
    public void The_confirmation_link_is_in_both_versions_and_nothing_else_is_promised()
    {
        var mail = SubscriptionMail.Confirmation("https://site/subscribe/confirm?token=t0k", "https://site/");

        Assert.Contains("https://site/subscribe/confirm?token=t0k", mail.Body);
        Assert.Contains("href=\"https://site/subscribe/confirm?token=t0k\"", mail.Html);
        // The fallback link is printed for clients that won't show the button.
        Assert.Contains(">https://site/subscribe/confirm?token=t0k<", mail.Html);
        Assert.Contains("Nothing is sent until you do", Rendered(mail));
    }

    [Fact]
    public void Site_links_join_cleanly_whatever_the_slashes()
    {
        Assert.Equal("https://site/unsubscribe?token=x",
            new SiteOptions { BaseUrl = "https://site/" }.Link("/unsubscribe?token=x"));
        Assert.Equal("https://site/unsubscribe?token=x",
            new SiteOptions { BaseUrl = "https://site" }.Link("unsubscribe?token=x"));
    }
}

/// <summary>A mailer that records instead of sending, and can be told to fail.</summary>
/// <param name="options">Its settings; configured unless given others, such as
/// <c>new EmailOptions()</c> to stand in for a server with no email set up.</param>
internal sealed class RecordingMailer(EmailOptions? options = null) : SmtpMailer(
    Options.Create(options ?? new EmailOptions
    {
        Enabled = true, To = "a@x.com", From = "a@x.com", Host = "h", AppPassword = "p",
    }),
    NullLogger<SmtpMailer>.Instance)
{
    public List<OutgoingMail> Sent { get; } = [];

    /// <summary>Every send asked for, including the ones told to fail.</summary>
    public List<OutgoingMail> Tried { get; } = [];

    /// <summary>Addresses whose sends should fail, to exercise the retry path.</summary>
    public HashSet<string> FailFor { get; } = [];

    public override Task<bool> SendAsync(OutgoingMail mail, CancellationToken token)
    {
        Tried.Add(mail);
        if (FailFor.Contains(mail.To))
        {
            return Task.FromResult(false);
        }
        Sent.Add(mail);
        return Task.FromResult(true);
    }
}

/// <summary>The 7am digest — its schedule, its idempotency, and its limits.</summary>
public class DailyDigestTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private static readonly DateTime Morning = new(2026, 9, 11, 7, 30, 0);   // Pacific
    private static readonly DateTime Night = new(2026, 9, 11, 3, 0, 0);

    private (DailyDigestService Service, SubscriberStore Store, RecordingMailer Mailer) Build(
        int maxPerDay = 400, bool pictures = false)
    {
        _env.SeedTeasers(Enumerable.Range(1, 6)
            .Select(i =>
            {
                var teaser = TeaserFactory.On($"2026-08-{i:00}", $"question {i}", answer: $"answer {i}", hint: $"hint {i}");
                if (pictures)
                {
                    teaser.ImageFileName = $"picture-{i}.png";
                    teaser.ImageAlt = $"picture {i}";
                }
                return teaser;
            })
            .ToArray());

        var services = new ServiceCollection();
        var store = _env.NewSubscriberStore();
        var teasers = _env.NewTeaserStore();
        services.AddSingleton(store);
        services.AddSingleton(new DailySchedule(teasers, _env.NewRotationStore()));
        var provider = services.BuildServiceProvider();

        var mailer = new RecordingMailer();
        var service = new DailyDigestService(
            provider, mailer,
            Options.Create(new SubscriptionOptions { SendHourPacific = 7, MaxDigestsPerDay = maxPerDay }),
            Options.Create(new SiteOptions { BaseUrl = "https://site" }),
            NullLogger<DailyDigestService>.Instance);
        return (service, store, mailer);
    }

    /// <summary>1pm Pacific the day before <see cref="Morning"/> — comfortably owed its digest.</summary>
    private static readonly DateTime DayBefore = new(2026, 9, 10, 20, 0, 0, DateTimeKind.Utc);

    private static string Subscribe(SubscriberStore store, string email, bool confirm = true,
                                    DateTime? confirmedAtUtc = null)
    {
        var at = confirmedAtUtc ?? DayBefore;
        var token = store.Request(email, at).Token!;
        if (confirm)
        {
            store.Confirm(token, at);
        }
        return token;
    }

    [Fact]
    public async Task Confirming_after_the_send_waits_for_the_next_morning()
    {
        // 10:30pm Pacific. "Send today's now" would be a late-night email about a puzzle
        // they just saw — the thing the 7am send exists to avoid.
        var (service, store, mailer) = Build();
        Subscribe(store, "night-owl@example.com",
                  confirmedAtUtc: new DateTime(2026, 9, 12, 5, 30, 0, DateTimeKind.Utc));

        Assert.Equal(0, await service.RunOnceAsync(new DateTime(2026, 9, 11, 22, 31, 0), default));
        Assert.Equal(1, await service.RunOnceAsync(new DateTime(2026, 9, 12, 7, 0, 0), default));
    }

    [Fact]
    public async Task Confirming_before_the_send_gets_that_mornings()
    {
        var (service, store, mailer) = Build();
        Subscribe(store, "early@example.com",
                  confirmedAtUtc: new DateTime(2026, 9, 11, 13, 0, 0, DateTimeKind.Utc));   // 6am PDT

        Assert.Equal(1, await service.RunOnceAsync(Morning, default));
    }

    [Fact]
    public async Task Every_digest_goes_out_styled_with_a_plain_text_twin()
    {
        var (service, store, mailer) = Build();
        Subscribe(store, "reader@example.com");

        await service.RunOnceAsync(Morning, default);
        var mail = Assert.Single(mailer.Sent);

        Assert.StartsWith("<!DOCTYPE html>", mail.Html);
        Assert.Contains("Challenge of the day", mail.Html);
        Assert.False(string.IsNullOrWhiteSpace(mail.Body));
    }

    [Fact]
    public async Task Nothing_goes_out_before_the_send_hour()
    {
        var (service, store, mailer) = Build();
        Subscribe(store, "reader@example.com");

        Assert.Equal(0, await service.RunOnceAsync(Night, default));
        Assert.Empty(mailer.Sent);
    }

    [Fact]
    public async Task Every_confirmed_subscriber_gets_one_after_the_send_hour()
    {
        var (service, store, mailer) = Build();
        Subscribe(store, "one@example.com");
        Subscribe(store, "two@example.com");

        Assert.Equal(2, await service.RunOnceAsync(Morning, default));
        Assert.Equal(["one@example.com", "two@example.com"], mailer.Sent.Select(m => m.To).Order());
    }

    [Fact]
    public async Task An_unconfirmed_address_is_never_mailed()
    {
        // Double opt-in: nothing is broadcast to anyone who didn't click the link.
        //
        // The pending sign-up is made "now", by the real clock, because the send prunes
        // expired sign-ups by the real clock. Made on a fixed past date, as this test first
        // was, it aged past the 7-day expiry on 2026-09-17 and was pruned before the check it
        // exists for ever ran — so the test could no longer fail (test audit, 2026-09-28).
        var (service, store, mailer) = Build();
        Subscribe(store, "confirmed@example.com");
        Subscribe(store, "pending@example.com", confirm: false, confirmedAtUtc: DateTime.UtcNow);

        await service.RunOnceAsync(Morning, default);

        Assert.Equal(1, store.Counts.Pending);   // still there: the send saw it and skipped it
        Assert.Equal(["confirmed@example.com"], mailer.Sent.Select(m => m.To));

        // Two filters stand in the way, and the mail above only goes wrong if both do. The
        // store's own list is the first: pinned on its own, here.
        Assert.DoesNotContain(store.DueForDigest(DateOnly.FromDateTime(Morning)),
            s => s.Email == "pending@example.com");
    }

    [Fact]
    public async Task Running_again_the_same_day_sends_nothing()
    {
        // The poll runs every minute. Without per-subscriber tracking, everyone would get
        // the same challenge sixty times an hour.
        var (service, store, mailer) = Build();
        Subscribe(store, "reader@example.com");

        await service.RunOnceAsync(Morning, default);
        var second = await service.RunOnceAsync(Morning.AddMinutes(1), default);
        var third = await service.RunOnceAsync(Morning.AddHours(8), default);

        Assert.Equal(0, second);
        Assert.Equal(0, third);
        Assert.Single(mailer.Sent);
    }

    [Fact]
    public async Task A_failed_send_is_retried_on_the_next_tick_not_skipped()
    {
        var (service, store, mailer) = Build();
        Subscribe(store, "flaky@example.com");
        mailer.FailFor.Add("flaky@example.com");

        await service.RunOnceAsync(Morning, default);
        Assert.Empty(mailer.Sent);

        mailer.FailFor.Clear();
        await service.RunOnceAsync(Morning.AddMinutes(1), default);

        Assert.Single(mailer.Sent);   // delivered on the retry
    }

    [Fact]
    public async Task A_retry_the_next_minute_is_the_same_email_not_a_second_one()
    {
        // A send can report failure after the mail arrived: on 2026-10-21 Gmail took it, then
        // its "OK" came too late. The retry has to carry the same Message-ID, which Gmail
        // shows only once.
        var (service, store, mailer) = Build();
        Subscribe(store, "flaky@example.com");
        Subscribe(store, "other@example.com");
        mailer.FailFor.Add("flaky@example.com");

        await service.RunOnceAsync(Morning, default);
        mailer.FailFor.Clear();
        await service.RunOnceAsync(Morning.AddMinutes(1), default);
        await service.RunOnceAsync(Morning.AddDays(1), default);

        var flaky = mailer.Tried.Where(m => m.To == "flaky@example.com").Select(m => m.MessageKey).ToList();
        Assert.Equal(3, flaky.Count);
        Assert.NotNull(flaky[0]);
        Assert.Equal(flaky[0], flaky[1]);       // retried: the same email
        Assert.NotEqual(flaky[1], flaky[2]);    // tomorrow's is a new one
        Assert.DoesNotContain(mailer.Tried.First(m => m.To == "other@example.com").MessageKey, flaky);
    }

    [Fact]
    public async Task A_new_day_sends_again()
    {
        var (service, store, mailer) = Build();
        Subscribe(store, "reader@example.com");

        await service.RunOnceAsync(Morning, default);
        await service.RunOnceAsync(Morning.AddDays(1), default);

        Assert.Equal(2, mailer.Sent.Count);
    }

    [Fact]
    public async Task The_daily_cap_stops_the_send_and_the_rest_wait()
    {
        var (service, store, mailer) = Build(maxPerDay: 2);
        for (var i = 0; i < 5; i++)
        {
            Subscribe(store, $"reader{i}@example.com");
        }

        var sent = await service.RunOnceAsync(Morning, default);

        Assert.Equal(2, sent);
        Assert.Equal(3, store.DueForDigest(DateOnly.FromDateTime(Morning)).Count);   // still owed
    }

    [Fact]
    public async Task Each_digest_carries_its_own_subscribers_unsubscribe_link_and_header()
    {
        var (service, store, mailer) = Build();
        var token = Subscribe(store, "reader@example.com");

        await service.RunOnceAsync(Morning, default);
        var mail = Assert.Single(mailer.Sent);

        Assert.Contains($"https://site/unsubscribe?token={token}", mail.Body);
        // The invite to 24 Blitz is the site's own address too, made absolute.
        Assert.Contains("https://site/twentyfour/blitz", mail.Body);
        Assert.Equal($"<https://site/unsubscribe?token={token}>", mail.Headers!["List-Unsubscribe"]);
        Assert.Equal("List-Unsubscribe=One-Click", mail.Headers["List-Unsubscribe-Post"]);
    }

    [Fact]
    public async Task The_digest_matches_the_challenge_on_the_site_and_leaks_nothing()
    {
        var (service, store, mailer) = Build();
        Subscribe(store, "reader@example.com");

        await service.RunOnceAsync(Morning, default);
        var mail = Assert.Single(mailer.Sent);

        // Whatever the rotation settled for today is what the site shows, and the email must
        // carry that question — not yesterday's, and not just any question from the bank...
        var today = _env.NewRotationStore().RunFor(DateOnly.FromDateTime(Morning));
        Assert.NotNull(today);
        var question = _env.NewTeaserStore().GetById(today!.TeaserId)!.Question;

        // ...and none of the answers or hints in the bank — in either version.
        foreach (var version in new[] { mail.Body, WebUtility.HtmlDecode(mail.Html!) })
        {
            Assert.Contains(question, version);
            Assert.DoesNotContain("answer ", version);
            Assert.DoesNotContain("hint ", version);
        }
    }

    [Fact]
    public async Task The_digest_shows_the_days_picture_from_the_site()
    {
        var (service, store, mailer) = Build(pictures: true);
        Subscribe(store, "reader@example.com");

        await service.RunOnceAsync(Morning, default);
        var mail = Assert.Single(mailer.Sent);

        // Today's own picture, at its address on the site: an inbox has nothing to be relative to.
        var today = _env.NewRotationStore().RunFor(DateOnly.FromDateTime(Morning));
        var teaser = _env.NewTeaserStore().GetById(today!.TeaserId)!;
        Assert.Contains($"<img src=\"https://site/teaser-images/{teaser.ImageFileName}\" alt=\"{teaser.ImageAlt}\"", mail.Html);
    }

    public void Dispose() => _env.Dispose();
}
