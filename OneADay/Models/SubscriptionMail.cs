using System.Globalization;
using static OneADay.Models.EmailLayout;

namespace OneADay.Models;

/// <summary>Subject and bodies of one subscription email, before it's addressed.</summary>
/// <param name="Body">The plain-text version — sent alongside, never instead.</param>
/// <param name="Html">The styled version, drawn by <see cref="EmailLayout"/>.</param>
public sealed record MailContent(string Subject, string Body, string Html);

/// <summary>Where the digest's links point, already absolute.</summary>
/// <param name="Blitz">24 Blitz, which the digest invites readers to try (2026-12-05).</param>
public sealed record DigestLinks(string Solve, string Unsubscribe, string Blitz);

/// <summary>The teaser's picture: its absolute address, and what it shows in words.</summary>
public sealed record DigestPicture(string Url, string Description);

/// <summary>
/// The wording of every email a subscriber receives, kept pure so it can be tested
/// without SMTP.
///
/// <para>Each email goes out as HTML styled like the site, with a plain-text twin for
/// clients that won't render it. Both say the same thing, and neither ever includes an
/// answer or a hint: the digest sends the question and a link, and solving happens on the
/// site, where the spoiler rules live.</para>
/// </summary>
public static class SubscriptionMail
{
    public static MailContent Confirmation(string confirmUrl, string siteUrl)
    {
        const string subject = "Stumpty · please confirm your email";

        var text = $"""
            Thanks for signing up for Stumpty: one brain teaser, every morning.

            Please confirm this is your address by opening this link:

            {confirmUrl}

            Nothing will be sent until you do. If you didn't sign up, ignore this email and
            you won't hear from us again.
            """;

        var body =
            Masthead(dateline: null, "Confirm your email") +
            Card(
                Lead("Thanks for signing up for Stumpty: one brain teaser, every morning.") +
                Soft("Confirm this is your address and your first challenge arrives at 7am Pacific. " +
                     "Nothing is sent until you do.") +
                Spacer(24) +
                Button(confirmUrl, "Confirm my email") +
                Spacer(22) +
                FooterLine($"Button not working? Paste this into your browser:<br>{Link(confirmUrl, confirmUrl, labelIsUrl: true)}", margin: "0"));

        var footer =
            FooterLine("Didn&#39;t sign up? Ignore this email and you won&#39;t hear from us again.") +
            Tagline;

        return new MailContent(subject, text, Page(subject,
            preheader: "One click and the daily challenge starts arriving at 7am Pacific.",
            siteUrl, body, footer));
    }

    /// <summary>
    /// The daily challenge.
    /// </summary>
    /// <param name="picture">
    /// The teaser's picture, if it has one (PRD 15). The styled version shows it under the
    /// question; an email app that holds pictures back shows its description instead. The
    /// plain-text version can't show a picture, so it gives the description and says where
    /// to see it.
    /// </param>
    public static MailContent Digest(
        DateOnly day, Difficulty difficulty, string question, DigestPicture? picture, DigestLinks links)
    {
        var date = day.ToString("dddd, MMMM d", CultureInfo.InvariantCulture);
        var subject = $"Stumpty · {date} · {difficulty}";

        var text = $"""
            Challenge of the day · {date} · {difficulty}

            {question}
            {(picture is null ? "" : $"\n(Picture: {picture.Description.TrimEnd('.')}. See it on the site.)\n")}
            Solve today's challenge: {links.Solve}

            {BlitzInvite} 24 Blitz: {BlitzPitch}.
            {links.Blitz}

            --
            You're receiving this because you subscribed to Stumpty.
            Unsubscribe in one click: {links.Unsubscribe}
            """;

        // Like today's page (issue 70): the small line, then the question as the headline, with no
        // title over it and no card around it.
        var body =
            QuestionLine(date, difficulty, links.Solve) +
            Question(question) +
            (picture is null ? "" : Picture(picture.Url, picture.Description)) +
            Spacer(28) +
            Button(links.Solve, "Solve today's challenge") +
            Spacer(20) +
            $$"""<p style="margin:0;font-family:{{Sans}};font-size:16px;line-height:25px;color:{{InkSoft}};">{{BlitzInvite}} {{Link(links.Blitz, "24 Blitz")}}: {{BlitzPitch}}.</p>""";

        var footer =
            Tagline +
            FooterLine($"You&#39;re getting this because you subscribed. {FooterLink(links.Unsubscribe, "Unsubscribe")} in one click.",
                margin: "0");

        return new MailContent(subject, text, Page(subject,
            preheader: $"{difficulty} · {Preview(question)}",
            links.Solve, body, footer));
    }

    // Under the button, an invitation to 24 Blitz (the author's request, 2026-12-05). The same
    // words in both versions; the styled one makes "24 Blitz" the link.
    private const string BlitzInvite = "Got five minutes? Try";
    private const string BlitzPitch = "make 24 from as many hands as you can";

    /// <summary>The start of the question, cut at a word, for the inbox preview line.</summary>
    private static string Preview(string question, int max = 110)
    {
        var flat = string.Join(' ', question.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (flat.Length <= max)
        {
            return flat;
        }
        var cut = flat.LastIndexOf(' ', max);
        return flat[..(cut > 0 ? cut : max)] + "…";
    }
}
