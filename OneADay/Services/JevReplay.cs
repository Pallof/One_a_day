using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using OneADay.Models;

namespace OneADay.Services;

/// <summary>One set of bars to try, by name.</summary>
public sealed record ReplayScheme(string Name, JevOptions Bars)
{
    /// <summary>
    /// "0.7,0.8,0.65": the word, number and explanation bars, each from 0 to 1. Null if it isn't
    /// three such numbers.
    /// </summary>
    public static ReplayScheme? Parse(string text, string name = "yours")
    {
        var parts = text.Split(',', StringSplitOptions.TrimEntries);
        var bars = new double[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out bars[i]) || !JevOptions.IsBar(bars[i]))
            {
                return null;
            }
        }
        return bars.Length == 3 ? Of(name, bars[0], bars[1], bars[2]) : null;
    }

    public static ReplayScheme Of(string name, double word, double number, double explanation) =>
        new(name, new JevOptions { Threshold = word, NumberThreshold = number, ExplanationThreshold = explanation });

    /// <summary>"0.70 / 0.80 / 0.70": the word, number and explanation bars.</summary>
    public static string Describe(JevOptions bars) =>
        string.Format(CultureInfo.InvariantCulture, "{0:0.00} / {1:0.00} / {2:0.00}",
            bars.Threshold, bars.NumberThreshold, bars.ExplanationThreshold);
}

/// <summary>How one scheme does on the kept verdicts.</summary>
public sealed record ReplayResult(
    ReplayScheme Scheme,
    IReadOnlyDictionary<JevQuestionKind, int> Passed,
    int Agrees,
    int PassesRuledWrong,
    int FailsRuledRight,
    int FlipsStanding);

/// <summary>Everything the replay found, as counts only.</summary>
public sealed record ReplayReport(
    int Verdicts,
    int Questions,
    int Skipped,
    DateTime? From,
    DateTime? To,
    IReadOnlyDictionary<JevQuestionKind, int> ByKind,
    int KindGuessed,
    int Standing,
    int InUse,
    int Agreed,
    int RuledWrong,
    int AcceptedSince,
    IReadOnlyDictionary<JevQuestionKind, int[]> Bands,
    IReadOnlyList<ReplayResult> Results)
{
    public int Rulings => Agreed + RuledWrong + AcceptedSince;
}

/// <summary>
/// Replays Jev's kept verdicts against other bars, offline, to choose between them (PRD 02,
/// issue 75). Each verdict keeps Jev's chance, and a scheme's verdict depends on nothing but that
/// chance and the question, so every scheme can be tried on every answer ever judged without
/// asking Jev again. Run by tools/jev-replay.cs on the author's Mac.
/// </summary>
/// <remarks>
/// The author's own rulings are the answer key: an answer they ruled wrong is wrong; one they
/// accepted with Accept… (noted in agreed-verdicts.json, since it's usually reworded) or that
/// the checker accepts now is right; and one they agreed with counts as Jev had it then. Each
/// verdict is held to the bar for the kind its question was when Jev judged it, which an
/// accepted answer added since can change. The report holds counts and dates only, never a
/// typed answer or a question, so it can be pasted anywhere.
/// </remarks>
public static class JevReplay
{
    private const string TeasersFile = "teasers.json";

    /// <summary>The lower edges of the bands chances are counted in.</summary>
    public static readonly double[] BandEdges = [0, 0.5, 0.6, 0.65, 0.7, 0.75, 0.8, 0.85, 0.9];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// Reads teasers.json, judged-answers.json and agreed-verdicts.json from an App_Data folder,
    /// and only reads: nothing there is written, created or moved. A missing verdicts file reads
    /// as none.
    /// </summary>
    public static (List<BrainTeaser> Teasers, List<JudgedAnswer> Judged, List<AgreedVerdict> Agreed) Load(string appData)
    {
        var teasersPath = Path.Combine(appData, TeasersFile);
        if (!File.Exists(teasersPath))
        {
            throw new FileNotFoundException($"No {TeasersFile} in {appData}.");
        }
        return (Read<BrainTeaser>(teasersPath),
                Read<JudgedAnswer>(Path.Combine(appData, JudgedAnswerStore.FileName)),
                Read<AgreedVerdict>(Path.Combine(appData, AgreedVerdictStore.FileName)));
    }

    private static List<T> Read<T>(string path) =>
        File.Exists(path) ? JsonSerializer.Deserialize<List<T>>(File.ReadAllText(path), JsonOptions) ?? [] : [];

    public static ReplayReport Run(
        IReadOnlyList<BrainTeaser> teasers, IReadOnlyList<JudgedAnswer> judged, IReadOnlyList<AgreedVerdict> agreed,
        JevOptions shipped, IReadOnlyList<ReplayScheme> schemes)
    {
        var byId = teasers.GroupBy(t => t.Id).ToDictionary(g => g.Key, g => g.First());
        var agreedBy = agreed
            .GroupBy(a => (a.TeaserId, BrainTeaser.AnswerKey(a.Submission), a.Against))
            .ToDictionary(g => g.Key, g => g.First());

        var rows = new List<(JudgedAnswer Verdict, JevQuestionKind Kind, bool Standing, bool InUse, bool? AuthorSaysRight)>();
        int skipped = 0, kindGuessed = 0, agreedCount = 0, ruledWrong = 0, acceptedSince = 0;
        foreach (var verdict in judged)
        {
            if (!byId.TryGetValue(verdict.TeaserId, out var teaser))
            {
                skipped++;   // the question has been deleted
                continue;
            }

            agreedBy.TryGetValue((verdict.TeaserId, BrainTeaser.AnswerKey(verdict.Submission), verdict.Against), out var noted);

            // The author's latest word wins: a ruling or a new accepted answer comes after any
            // agreement with Jev.
            bool? authorSaysRight = null;
            var ruledOut = teaser.RulesOut(verdict.Submission);
            var acceptedNow = teaser.AcceptsAnswer(verdict.Submission);
            if (ruledOut)
            {
                authorSaysRight = false;
                ruledWrong++;
            }
            else if (acceptedNow || noted is { Accepted: true })
            {
                authorSaysRight = true;
                acceptedSince++;
            }
            else if (noted is not null)
            {
                authorSaysRight = noted.AuthorSaysRight;
                agreedCount++;
            }

            // A verdict still in force was made against the question as it is, so it takes the
            // kind it has now, as the live site does. One made before an edit takes the kind it
            // had then, if that was noted: an answer accepted since can have changed it.
            var standing = verdict.StillStandsFor(teaser);
            var kind = standing ? JevOptions.KindOf(teaser) : verdict.Kind ?? noted?.Kind;
            if (kind is null)
            {
                kindGuessed++;
                kind = JevOptions.KindOf(teaser);
            }

            // Only what the live site would still reuse can change for a visitor: a verdict in
            // force, on an answer the checker turns down, the author hasn't ruled wrong, and Jev
            // may be asked about. The rest never get as far as the bar.
            var inUse = standing && !ruledOut && !acceptedNow && teaser.AllowsSecondOpinion(verdict.Submission);

            rows.Add((verdict, kind.Value, standing, inUse, authorSaysRight));
        }

        var kinds = Enum.GetValues<JevQuestionKind>();
        var results = schemes.Select(scheme =>
        {
            int agrees = 0, passesWrong = 0, failsRight = 0, flips = 0;
            var passed = kinds.ToDictionary(k => k, _ => 0);
            foreach (var row in rows)
            {
                var passes = scheme.Bars.Passes(row.Verdict.Chance, row.Kind);
                if (passes)
                {
                    passed[row.Kind]++;
                }
                if (row.AuthorSaysRight is { } right)
                {
                    if (passes == right) agrees++;
                    else if (passes) passesWrong++;
                    else failsRight++;
                }
                if (row.InUse && passes != shipped.Passes(row.Verdict.Chance, row.Kind))
                {
                    flips++;
                }
            }
            return new ReplayResult(scheme, passed, agrees, passesWrong, failsRight, flips);
        }).ToList();

        var bands = kinds.ToDictionary(k => k, _ => new int[BandEdges.Length]);
        foreach (var row in rows)
        {
            bands[row.Kind][Array.FindLastIndex(BandEdges, edge => row.Verdict.Chance >= edge)]++;
        }

        return new ReplayReport(
            Verdicts: rows.Count,
            Questions: rows.Select(r => r.Verdict.TeaserId).Distinct().Count(),
            Skipped: skipped,
            From: rows.Count > 0 ? rows.Min(r => r.Verdict.JudgedAt) : null,
            To: rows.Count > 0 ? rows.Max(r => r.Verdict.JudgedAt) : null,
            ByKind: kinds.ToDictionary(k => k, k => rows.Count(r => r.Kind == k)),
            KindGuessed: kindGuessed,
            Standing: rows.Count(r => r.Standing),
            InUse: rows.Count(r => r.InUse),
            Agreed: agreedCount,
            RuledWrong: ruledWrong,
            AcceptedSince: acceptedSince,
            Bands: bands,
            Results: results);
    }

    /// <summary>The report as plain text: counts and dates, never what anyone typed.</summary>
    public static string Format(ReplayReport report)
    {
        var inv = CultureInfo.InvariantCulture;
        var text = new StringBuilder();
        var kinds = Enum.GetValues<JevQuestionKind>();

        text.AppendLine(report.Verdicts == 0
            ? "No kept verdicts to replay."
            : string.Format(inv, "{0} kept verdicts on {1} questions, judged {2:yyyy-MM-dd} to {3:yyyy-MM-dd}.",
                report.Verdicts, report.Questions, report.From, report.To));
        if (report.Skipped > 0)
        {
            text.AppendLine(inv, $"{report.Skipped} more left out: their questions are gone.");
        }
        text.AppendLine(string.Join(", ", kinds.Select(k => $"{k} questions {report.ByKind[k]}")) + ".");
        if (report.KindGuessed > 0)
        {
            text.AppendLine(inv, $"{report.KindGuessed} made before an edit, with no note of their kind then, take the kind their question has now.");
        }
        text.AppendLine(inv, $"Still in force (not made before an edit): {report.Standing}, of which a visitor can still be given {report.InUse}.");
        text.AppendLine(inv, $"Your rulings: {report.Rulings} (agreed with Jev {report.Agreed}, " +
                             $"ruled wrong {report.RuledWrong}, accepted since {report.AcceptedSince}).");
        text.AppendLine();

        text.AppendLine("Jev's chances, by kind of question:");
        var bandNames = BandEdges.Select((edge, i) => i == 0 ? "<0.50"
            : i == BandEdges.Length - 1 ? $">={edge.ToString("0.00", inv)}"
            : edge.ToString("0.00", inv)).ToList();
        text.AppendLine("  " + "".PadRight(12) + string.Concat(bandNames.Select(n => n.PadLeft(7))));
        foreach (var kind in kinds)
        {
            text.AppendLine("  " + kind.ToString().PadRight(12) +
                            string.Concat(report.Bands[kind].Select(n => n.ToString(inv).PadLeft(7))));
        }
        text.AppendLine("  (each column counts chances from its edge up to the next)");
        text.AppendLine();

        text.AppendLine("Bars are word / number / explanation. Pass counts are in the same order.");
        const string columns = "  {0,-24} {1,-20} {2,-14} {3,6} {4,13} {5,12} {6,6}";
        text.AppendLine(string.Format(inv, columns, "Scheme", "Bars", "Pass", "Agrees", "Passes wrong", "Fails right", "Flips"));
        foreach (var result in report.Results)
        {
            text.AppendLine(string.Format(inv, columns,
                result.Scheme.Name, ReplayScheme.Describe(result.Scheme.Bars),
                string.Join(" / ", kinds.Select(k => result.Passed[k])),
                $"{result.Agrees}/{report.Rulings}", result.PassesRuledWrong, result.FailsRuledRight, result.FlipsStanding));
        }
        text.AppendLine();
        text.AppendLine("Agrees: matches your ruling. Passes wrong: passes an answer you ruled wrong, or agreed was wrong.");
        text.AppendLine("Fails right: fails one you accepted since, or agreed was right. Flips: verdicts a visitor can");
        text.AppendLine("still be given that would change against the shipped bars.");
        return text.ToString();
    }
}
