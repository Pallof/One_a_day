using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using OneADay.Models;

namespace OneADay.Services;

/// <summary>
/// A verdict of Jev's the author dealt with from the review list in admin: agreed with, or
/// accepted in their own words with Accept…, and what it counted as when they did.
/// </summary>
public sealed class AgreedVerdict
{
    public Guid TeaserId { get; set; }

    public string Submission { get; set; } = string.Empty;

    public double Chance { get; set; }

    public string? Against { get; set; }

    public DateTime JudgedAt { get; set; }

    /// <summary>
    /// Whether the verdict counted as right at its question's bar when the author agreed, so
    /// tools/jev-replay.cs knows what they agreed with after a bar has moved (PRD 02). Null on an
    /// agreement made before the bars were split by question (2026-11-26), when every question
    /// had the one 70% bar.
    /// </summary>
    public bool? CountedAsRight { get; set; }

    /// <summary>
    /// Accepted with Accept… rather than agreed with: the author says it's right, whatever it
    /// counted as. Noted because what they add is usually reworded, so the checker accepting
    /// it now can't link it back to what was typed (review of issue 75). False on everything
    /// noted before then, when only agreements were.
    /// </summary>
    public bool Accepted { get; set; }

    /// <summary>
    /// The kind of question it was when the author dealt with it, which is when Jev judged it:
    /// the list shows only verdicts still in force. For the replay, on verdicts made before
    /// <see cref="JudgedAnswer.Kind"/> was kept. Null on anything noted before then.
    /// </summary>
    public JevQuestionKind? Kind { get; set; }

    /// <summary>The author's ruling on the answer: right or wrong. Worked out, never saved.</summary>
    [JsonIgnore]
    public bool AuthorSaysRight => Accepted || (CountedAsRight ?? Chance >= OneBarBefore);

    /// <summary>The bar every question had until 2026-11-26.</summary>
    public const double OneBarBefore = 0.7;
}

/// <summary>
/// The verdicts of Jev's the author has agreed with in admin (App_Data/agreed-verdicts.json),
/// so they leave the review list, and those they accepted from it, for the replay (PRD 02).
/// </summary>
/// <remarks>
/// Written by admin on the author's Mac and read only there: it decides what the review list
/// shows and what tools/jev-replay.cs takes as the author's rulings, and nothing else, so it is
/// never uploaded or pulled. Agreeing changes no grading, and
/// puts nothing a visitor typed into teasers.json: the author keeps the accepted answers in
/// their own words (author's decision, 2026-10-28).
/// </remarks>
public sealed class AgreedVerdictStore
{
    public const string FileName = "agreed-verdicts.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly string _filePath;
    private readonly object _lock = new();
    private readonly List<AgreedVerdict> _agreed;
    private readonly HashSet<(Guid, string, string?)> _keys = [];

    public AgreedVerdictStore(IWebHostEnvironment env)
    {
        var dataDir = Path.Combine(env.ContentRootPath, "App_Data");
        Directory.CreateDirectory(dataDir);
        _filePath = Path.Combine(dataDir, FileName);
        _agreed = File.Exists(_filePath)
            ? JsonSerializer.Deserialize<List<AgreedVerdict>>(File.ReadAllText(_filePath), JsonOptions) ?? []
            : [];
        foreach (var verdict in _agreed)
        {
            _keys.Add(Key(verdict.TeaserId, verdict.Submission, verdict.Against));
        }
    }

    /// <summary>
    /// Whether the author agreed with this verdict. One made again after the question was edited
    /// is a new verdict, and comes back for review.
    /// </summary>
    public bool Contains(JudgedAnswer verdict)
    {
        lock (_lock)
        {
            return _keys.Contains(Key(verdict.TeaserId, verdict.Submission, verdict.Against));
        }
    }

    /// <summary>Notes that the author agreed with the verdict, so it leaves the list.</summary>
    /// <param name="countedAsRight">Whether the verdict counted as right at its question's bar
    /// as the author saw it, which is what they agreed with.</param>
    /// <param name="kind">The kind of question it is.</param>
    public void Add(JudgedAnswer verdict, bool countedAsRight, JevQuestionKind kind) =>
        Note(verdict, countedAsRight, kind, accepted: false);

    /// <summary>
    /// Notes that the author accepted the answer with Accept…, in their own words. Its row has
    /// left the list already, since the new accepted answer retires it; this is for the replay.
    /// </summary>
    /// <param name="kind">The kind of question it was before the answer was added.</param>
    public void AddAccepted(JudgedAnswer verdict, bool countedAsRight, JevQuestionKind kind) =>
        Note(verdict, countedAsRight, kind, accepted: true);

    private void Note(JudgedAnswer verdict, bool countedAsRight, JevQuestionKind kind, bool accepted)
    {
        lock (_lock)
        {
            if (!_keys.Add(Key(verdict.TeaserId, verdict.Submission, verdict.Against)))
            {
                return;
            }
            _agreed.Add(new AgreedVerdict
            {
                TeaserId = verdict.TeaserId,
                Submission = verdict.Submission,
                Chance = verdict.Chance,
                Against = verdict.Against,
                JudgedAt = verdict.JudgedAt,
                CountedAsRight = countedAsRight,
                Accepted = accepted,
                Kind = kind,
            });
            AtomicFile.WriteAllText(_filePath, JsonSerializer.Serialize(_agreed, JsonOptions));
        }
    }

    private static (Guid, string, string?) Key(Guid teaserId, string submission, string? against) =>
        (teaserId, BrainTeaser.AnswerKey(submission), against);
}
