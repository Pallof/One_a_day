using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using OneADay.Models;

namespace OneADay.Services;

/// <summary>
/// The second opinion on answers the checker turns down (PRD 02): Jev, TypeSafe's yes/no
/// decision model, reached through OpenRouter.
///
/// Everything here except <see cref="ApiKey"/> is safe to commit. The key is an OpenRouter key
/// and comes from user-secrets locally or the <c>Jev__ApiKey</c> environment variable on the
/// server. It must never appear in appsettings.json. Without it, or switched off, nothing is
/// ever sent and the checker alone decides: Jev's earlier verdicts aren't used either.
/// </summary>
public sealed class JevOptions
{
    public const string Section = "Jev";

    /// <summary>
    /// Master switch. The property default is <c>false</c>, which keeps tests from ever reaching
    /// out; appsettings.json sets it true, so a key is all it takes to turn the second opinion on.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>An OpenRouter API key. A secret: see the class summary.</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>OpenRouter's decisions endpoint. OpenRouter still calls it alpha, so it can be changed here.</summary>
    public string Endpoint { get; set; } = "https://openrouter.ai/api/alpha/decisions";

    /// <summary>A pinned version, so a newer model can't quietly move the line between right and wrong.</summary>
    public string Model { get; set; } = "typesafe/jev-1.14";

    /// <summary>
    /// The bar on a word question: Jev's chance that it's the same answer must reach this for the
    /// answer to count as right. Also the bar on any question that is neither of the two below.
    /// Seventy, not ninety (author's decision, 2026-10-28): on 47 trial answers every wrong one
    /// scored 0.49 or less and every right one 0.73 or more, and ninety failed 8 of the 27 right.
    /// </summary>
    public double Threshold { get; set; } = 0.7;

    /// <summary>
    /// The bar on a number question (<see cref="BrainTeaser.IsNumberQuestion"/>). Eighty
    /// (author's decision, 2026-11-26, issue 75): the number rules already stop every wrong
    /// number before Jev, so all a higher bar can catch is a wrong unit ("30 km/h" for "30 mph")
    /// or the right number for the wrong thing ("30 hours"). Not 85: right answers in the trial
    /// went as low as 0.73, and a loosely worded right one should still pass.
    /// </summary>
    public double NumberThreshold { get; set; } = 0.8;

    /// <summary>
    /// The bar on an explanation question (<see cref="BrainTeaser.IsExplanationQuestion"/>).
    /// Seventy, the same as a word question, not the 65 first suggested (author's decision,
    /// 2026-11-26, issue 75): wrong-reason answers on a yes-or-no question scored up to 0.60,
    /// one of them 0.51 on one run and 0.60 on the next, too close to 65. And since reworded
    /// accepted answers were added (2026-11-12), right methods score 0.78 to 0.98.
    /// </summary>
    public double ExplanationThreshold { get; set; } = 0.7;

    /// <summary>
    /// Most questions sent to Jev in one Pacific day. Past it the checker alone decides until
    /// midnight, so someone typing nonsense all day can't run up the bill. A thousand, up from
    /// 300, so a busy day doesn't run out by the afternoon (author's decision, 2026-10-28): at
    /// about $0.000017 a question, a full month is about 50 cents.
    /// </summary>
    public int MaxPerDay { get; set; } = 1000;

    /// <summary>
    /// Most of those one visitor address may use in a Pacific day, so one script can't spend
    /// everyone's. Thirty, since a home or office network counts as one address (author's
    /// decision, 2026-10-28); a player typing normally needs one or two.
    /// </summary>
    public int MaxPerAddressPerDay { get; set; } = 30;

    /// <summary>
    /// How long a visitor waits for Jev before the checker's "not quite" stands. Five, not two
    /// (author's decision, 2026-10-27): a wait now and then is better than a right answer
    /// marked wrong because the network was slow.
    /// </summary>
    public double TimeoutSeconds { get; set; } = 5;

    /// <summary>Switched on, with a key to call it with.</summary>
    public bool IsOn => Enabled && !string.IsNullOrWhiteSpace(ApiKey);

    /// <summary>Which of the three bars a question is held to, by what its accepted answers are.</summary>
    public static JevQuestionKind KindOf(BrainTeaser teaser) =>
        teaser.IsExplanationQuestion() ? JevQuestionKind.Explanation
        : teaser.IsNumberQuestion() ? JevQuestionKind.Number
        : JevQuestionKind.Word;

    public double BarFor(JevQuestionKind kind) => kind switch
    {
        JevQuestionKind.Number => NumberThreshold,
        JevQuestionKind.Explanation => ExplanationThreshold,
        _ => Threshold,
    };

    public double BarFor(BrainTeaser teaser) => BarFor(KindOf(teaser));

    /// <summary>
    /// Whether a chance from Jev counts as right at the question's bar today. Kept verdicts are
    /// judged by this too, so moving a bar regrades every verdict on that kind of question
    /// without asking Jev again.
    /// </summary>
    public bool Passes(double chance, BrainTeaser teaser) => Passes(chance, KindOf(teaser));

    /// <summary>Whether a chance from Jev counts as right on this kind of question.</summary>
    public bool Passes(double chance, JevQuestionKind kind) => chance >= BarFor(kind);

    /// <summary>Whether a value can be a bar: a chance, from 0 to 1. NaN can't.</summary>
    public static bool IsBar(double value) => value is >= 0 and <= 1;

    /// <summary>
    /// Registers these settings from <c>Jev</c> in appsettings.json, checked as the site starts:
    /// a bar outside 0 to 1 (an "80" meant as 0.8) would fail or pass every answer Jev judges
    /// without a word, so the site doesn't start with one (review of issue 75), as it doesn't
    /// with a broken teasers.json.
    /// </summary>
    public static void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<JevOptions>(configuration.GetSection(Section));
        services.AddSingleton<IValidateOptions<JevOptions>, JevBarsCheck>();
        services.AddOptions<JevOptions>().ValidateOnStart();
    }
}

/// <summary>Refuses a bar that isn't a chance from 0 to 1, naming the setting (see <see cref="JevOptions.Register"/>).</summary>
public sealed class JevBarsCheck : IValidateOptions<JevOptions>
{
    public ValidateOptionsResult Validate(string? name, JevOptions options)
    {
        var bad = new (string Setting, double Value)[]
            {
                (nameof(JevOptions.Threshold), options.Threshold),
                (nameof(JevOptions.NumberThreshold), options.NumberThreshold),
                (nameof(JevOptions.ExplanationThreshold), options.ExplanationThreshold),
            }
            .Where(bar => !JevOptions.IsBar(bar.Value))
            .Select(bar => string.Format(CultureInfo.InvariantCulture,
                "{0}:{1} is {2}, but a bar is a chance from 0 to 1, as 0.8 is for 80%.", JevOptions.Section, bar.Setting, bar.Value))
            .ToList();
        return bad.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(bad);
    }
}

/// <summary>The kinds of question Jev holds to different bars (PRD 02). Formula questions never reach Jev.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<JevQuestionKind>))]
public enum JevQuestionKind
{
    Word,
    Number,
    Explanation,
}
