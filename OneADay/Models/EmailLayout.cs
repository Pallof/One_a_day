using System.Net;

namespace OneADay.Models;

/// <summary>
/// The HTML every subscriber email shares, drawn to look like the site: paper background,
/// the duck-and-wordmark header, a serif title on the left, flat white cards, green buttons, 6px
/// corners. The daily email has no title: like today's page, one small line gives the date, the
/// page's name and the difficulty, and the question is the headline under it (issue 70; until
/// 2026-12 a centred title over a gold rule, the question in a card with a tinted pill).
/// </summary>
/// <remarks>
/// <para><b>Email HTML is its own dialect.</b> Gmail ignores CSS variables and web fonts,
/// and Outlook for Windows renders with Word. So every style is inline, layout is tables,
/// and the colours are literal copies of the app.css tokens — <b>keep them in step</b>
/// when the site's palette changes. Fonts fall back to Georgia (for Lora) and the system
/// sans (for Atkinson Hyperlegible); the webfonts would only ever load in Apple Mail.</para>
///
/// <para>Every value that isn't a fixed string goes through <see cref="E"/>. Teasers are
/// written by the author, not visitors, but an inbox is the wrong place to discover that a
/// question contained a stray &lt;.</para>
///
/// <para>Each email also carries a plain-text twin (see <see cref="SubscriptionMail"/>),
/// for clients that won't render HTML and for spam filters, which distrust HTML-only mail.</para>
/// </remarks>
public static class EmailLayout
{
    // app.css tokens, as literals. Internal so the author's weekly summary draws from the
    // same palette rather than a copy of it.
    internal const string Paper = "#FCFBF6";
    internal const string CardBg = "#FFFFFF";
    internal const string Line = "#E4E1D6";
    internal const string Ink = "#22334D";
    internal const string InkSoft = "#54627A";
    /// <summary>The site's separator dots: the soft ink at 60% on the paper, as a colour, since
    /// Outlook ignores opacity.</summary>
    internal const string InkFaint = "#979FAC";
    internal const string BlueDeep = "#1E5E9C";
    internal const string Gold = "#F0A500";
    internal const string GoldTint = "#FDF3DA";
    internal const string Amber = "#9A6700";
    internal const string Green = "#2F855A";
    internal const string GreenDeep = "#256B49";
    internal const string Red = "#B03A2E";
    internal const string RedTint = "#F9E9E7";
    internal const string Plum = "#5B2A86";

    internal const string Serif = "Georgia,'Times New Roman',serif";
    internal const string Sans = "'Segoe UI',-apple-system,BlinkMacSystemFont,Helvetica,Arial,sans-serif";

    /// <summary>
    /// Invisible padding after the preview text. Without it, an inbox fills the rest of
    /// the preview line with whatever comes next in the body — here, the wordmark.
    /// </summary>
    private static readonly string PreheaderFill = string.Concat(Enumerable.Repeat("&#847;&zwnj;&nbsp;", 40));

    /// <summary>HTML-encodes text for use in content or an attribute.</summary>
    public static string E(string text) => WebUtility.HtmlEncode(text);

    /// <summary>The whole document: wordmark header, the body, and a footer.</summary>
    /// <param name="preheader">The preview line an inbox shows beside the subject.</param>
    public static string Page(string title, string preheader, string siteUrl, string body, string footer) => $$"""
        <!DOCTYPE html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <meta name="x-apple-disable-message-reformatting">
        <meta name="color-scheme" content="light">
        <meta name="supported-color-schemes" content="light">
        <title>{{E(title)}}</title>
        <style>
          a[x-apple-data-detectors] { color: inherit !important; text-decoration: none !important; }
          @media (max-width: 520px) {
            .oad-pad { padding-left: 18px !important; padding-right: 18px !important; }
            .oad-card { padding: 20px 20px 22px !important; }
            .oad-title { font-size: 26px !important; line-height: 32px !important; }
            .oad-q { font-size: 22px !important; line-height: 31px !important; }
            .oad-name { display: none !important; }
          }
        </style>
        </head>
        <body style="margin:0;padding:0;background-color:{{Paper}};">
        <div style="display:none;max-height:0;overflow:hidden;mso-hide:all;font-size:1px;line-height:1px;color:{{Paper}};opacity:0;">{{E(preheader)}}{{PreheaderFill}}</div>
        <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" bgcolor="{{Paper}}" style="background-color:{{Paper}};">
        <tr><td align="center">
        <table role="presentation" width="600" cellpadding="0" cellspacing="0" border="0" style="width:100%;max-width:600px;">
        <tr><td class="oad-pad" style="padding:22px 28px 16px;border-bottom:1px solid {{Line}};">
        <table role="presentation" cellpadding="0" cellspacing="0" border="0"><tr>
        <td width="28" height="34" valign="middle"><img src="{{E(siteUrl.TrimEnd('/'))}}/img/stumpty-mark.png" width="28" height="34" alt="" style="display:block;width:28px;height:34px;border:0;"></td>
        <td style="padding-left:10px;font-family:{{Serif}};font-size:23px;line-height:34px;font-weight:700;color:{{Ink}};"><a href="{{E(siteUrl)}}" style="color:{{Ink}};text-decoration:none;">Stumpty</a></td>
        </tr></table>
        </td></tr>
        <tr><td class="oad-pad" style="padding:30px 28px 34px;">
        {{body}}
        </td></tr>
        <tr><td class="oad-pad" style="padding:22px 28px 36px;border-top:1px solid {{Line}};text-align:center;font-family:{{Sans}};font-size:14px;line-height:22px;color:{{InkSoft}};">
        {{footer}}
        </td></tr>
        </table>
        </td></tr>
        </table>
        </body>
        </html>
        """;

    /// <summary>A page title like the site's <c>.oad-banner</c>: serif, on the left, no rule under
    /// it, with an optional line over it.</summary>
    public static string Masthead(string? dateline, string title)
    {
        var date = dateline is null
            ? ""
            : $$"""<p style="margin:0 0 4px;font-family:{{Sans}};font-size:15px;line-height:22px;color:{{InkSoft}};">{{E(dateline)}}</p>""";

        return $$"""
            {{date}}
            <h1 class="oad-title" style="margin:0 0 22px;font-family:{{Serif}};font-size:30px;line-height:36px;font-weight:700;letter-spacing:-0.3px;color:{{Ink}};">{{E(title)}}</h1>
            """;
    }

    /// <summary>A white card, like <c>.oad-box</c>: hairline border, 6px corners, no shadow.</summary>
    public static string Card(string inner) => $$"""
        <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" bgcolor="{{CardBg}}" style="background-color:{{CardBg}};border:1px solid {{Line}};border-radius:6px;">
        <tr><td class="oad-card" style="padding:24px 28px 26px;">
        {{inner}}
        </td></tr>
        </table>
        """;

    /// <summary>
    /// The line over the question, as on today's page: the date in bold, the page's name, and the
    /// difficulty. A phone shows the date and the difficulty only, to keep it to one row.
    /// </summary>
    public static string QuestionLine(string date, Difficulty level, string siteUrl)
    {
        var dot = $$"""<span style="color:{{InkFaint}};">&nbsp;·&nbsp;</span>""";
        return $$"""<p style="margin:0 0 12px;font-family:{{Sans}};font-size:15px;line-height:24px;color:{{InkSoft}};"><b style="font-weight:700;color:{{Ink}};">{{E(date)}}</b><span class="oad-name"> {{dot}} Challenge of the day</span> {{dot}} {{DifficultyMark(level, siteUrl)}}</p>""";
    }

    /// <summary>
    /// The difficulty as the site's <c>DifficultyBadge.razor</c> shows it: a stump's rings and the
    /// word in small capitals, both in the level's colour (issue 70, fix 2). The rings are pictures
    /// from the site (<c>docs/brand/difficulty-rings.swift</c>), since mail apps don't all show the
    /// SVG the site draws them with. They're decoration: an app that holds pictures back still
    /// shows the word.
    /// </summary>
    public static string DifficultyMark(Difficulty level, string siteUrl)
    {
        var colour = level switch
        {
            Difficulty.Easy => GreenDeep,
            Difficulty.Hard => Red,
            Difficulty.Diabolical => Plum,
            _ => Amber,
        };
        var rings = $"{siteUrl.TrimEnd('/')}/img/rings-{level.ToString().ToLowerInvariant()}.png";
        return $$"""<span style="white-space:nowrap;font-size:13px;font-weight:700;letter-spacing:1.2px;text-transform:uppercase;color:{{colour}};"><img src="{{E(rings)}}" width="18" height="18" alt="" style="display:inline-block;width:18px;height:18px;border:0;vertical-align:middle;margin:0 6px 2px 0;">{{level}}</span>""";
    }

    /// <summary>
    /// The question as the headline: large, on the page, with no card or label (issue 70, fix 3).
    /// A long one is set smaller, past the same length as on the site
    /// (<see cref="Components.QuestionLines.LongQuestion"/>).
    /// </summary>
    public static string Question(string text) => Components.QuestionLines.IsLong(text)
        ? $$"""<p style="margin:0;font-family:{{Sans}};font-size:20px;line-height:30px;color:{{Ink}};">{{E(text)}}</p>"""
        : $$"""<p class="oad-q" style="margin:0;font-family:{{Sans}};font-size:25px;line-height:36px;letter-spacing:-0.1px;color:{{Ink}};">{{E(text)}}</p>""";

    /// <summary>Body text at the size the site sets a question in.</summary>
    public static string Lead(string text, string margin = "0") =>
        $$"""<p style="margin:{{margin}};font-family:{{Sans}};font-size:19px;line-height:30px;color:{{Ink}};">{{E(text)}}</p>""";

    /// <summary>Secondary text in the soft ink.</summary>
    public static string Soft(string text, string margin = "12px 0 0") =>
        $$"""<p style="margin:{{margin}};font-family:{{Sans}};font-size:16px;line-height:25px;color:{{InkSoft}};">{{E(text)}}</p>""";

    /// <summary>
    /// The teaser's picture, the width of the email's column, with no frame and 4px corners as on
    /// the site. The width attribute is for Outlook, which ignores the style and would otherwise
    /// draw it full size; everyone else shrinks it to fit.
    /// </summary>
    public static string Picture(string url, string description) =>
        $$"""<img src="{{E(url)}}" alt="{{E(description)}}" width="544" style="display:block;width:100%;max-width:544px;height:auto;margin:20px 0 0;border:0;border-radius:4px;font-family:{{Sans}};font-size:15px;line-height:22px;color:{{InkSoft}};">""";

    /// <summary>The green primary button, like <c>.oad-btn-green</c>: on the left, 6px corners.</summary>
    public static string Button(string href, string label) => $$"""
        <table role="presentation" cellpadding="0" cellspacing="0" border="0" style="margin:0;"><tr>
        <td align="center" bgcolor="{{Green}}" style="border-radius:6px;background-color:{{Green}};">
        <a href="{{E(href)}}" style="display:inline-block;padding:14px 30px;font-family:{{Sans}};font-size:17px;line-height:22px;font-weight:700;color:#FFFFFF;text-decoration:none;border-radius:6px;">{{E(label)}}</a>
        </td></tr></table>
        """;

    /// <summary>A bare link in the site's link colour.</summary>
    /// <param name="labelIsUrl">
    /// The label is the raw URL, so let it break anywhere rather than widen the email on a
    /// phone. Only then: on words it splits "Unsubscribe" into "Unsubscri-be".
    /// </param>
    public static string Link(string href, string label, string color = BlueDeep, bool labelIsUrl = false) =>
        $$"""<a href="{{E(href)}}" style="color:{{color}};text-decoration:underline;{{(labelIsUrl ? "word-break:break-all;" : "")}}">{{E(label)}}</a>""";

    /// <summary>Vertical space that survives Outlook, which ignores margins on most things.</summary>
    public static string Spacer(int px) =>
        $$"""<table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0"><tr><td height="{{px}}" style="height:{{px}}px;font-size:0;line-height:0;">&nbsp;</td></tr></table>""";

    /// <summary>A footer line; <paramref name="html"/> must already be encoded.</summary>
    public static string FooterLine(string html, string margin = "0 0 6px") =>
        $$"""<p style="margin:{{margin}};font-family:{{Sans}};font-size:14px;line-height:22px;color:{{InkSoft}};">{{html}}</p>""";

    /// <summary>The site's own footer tagline.</summary>
    public static string Tagline => FooterLine("Stumpty · one puzzle a day. No hints, no archive.");

    /// <summary>The soft ink, for links that sit in the footer.</summary>
    public static string FooterLink(string href, string label) => Link(href, label, InkSoft);
}
