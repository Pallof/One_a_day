using System.Security.Cryptography;
using System.Text;

namespace OneADay.Models;

public enum Difficulty
{
    Easy,
    Medium,
    Hard,

    /// <summary>
    /// A step above Hard, for players who find the rest too easy. Runs only on
    /// <see cref="DiabolicalDays"/>, every other Saturday (PRD 08).
    /// </summary>
    Diabolical,
}

/// <summary>
/// A daily brain teaser and its metadata. Answer matching lives in
/// <c>BrainTeaser.Matching.cs</c> and number/closeness parsing in <c>BrainTeaser.Numbers.cs</c>.
/// </summary>
public partial class BrainTeaser
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// Where a new teaser stands in the queue. New teasers run one a day, earliest date first,
    /// so a gap or a date already gone closes up (PRD 08). Only a <see cref="Pinned"/> teaser is
    /// held to its date.
    /// </summary>
    public DateOnly Date { get; set; }

    /// <summary>
    /// Runs on exactly <see cref="Date"/> and never before it, a holiday question say. Afterwards
    /// it recycles like any other (author's decision, 2026-11-04).
    /// </summary>
    public bool Pinned { get; set; }

    public Difficulty Difficulty { get; set; } = Difficulty.Medium;

    /// <summary>Classification labels (e.g. "logic", "wordplay", "math").</summary>
    public List<string> Tags { get; set; } = [];

    /// <summary>Filename of an optional support image, served from /teaser-images.</summary>
    public string? ImageFileName { get; set; }

    /// <summary>
    /// What the picture shows, in words (PRD 05): read out by screen readers, and shown by an
    /// email app that holds pictures back. A diagram's description carries every number on it.
    /// </summary>
    public string? ImageAlt { get; set; }

    /// <summary>The picture's description, or a plain stand-in for one written before there was a field for it.</summary>
    public string ImageDescription() =>
        string.IsNullOrWhiteSpace(ImageAlt) ? "A picture that goes with the question" : ImageAlt.Trim();

    public string Question { get; set; } = string.Empty;

    /// <summary>Accepted answer. Multiple accepted answers can be separated with ';'.</summary>
    public string Answer { get; set; } = string.Empty;

    public string? Hint { get; set; }

    /// <summary>Optional worked explanation, revealed on past questions.</summary>
    public string? Solution { get; set; }

    /// <summary>
    /// Answers the author has ruled wrong, separated with ';' (PRD 02). Checked before Jev is
    /// asked or an earlier verdict of Jev's is reused, so the author's ruling always wins.
    /// </summary>
    public string? NotAccepted { get; set; }

    /// <summary>
    /// The visitor who suggested this teaser, by the name they gave the Suggest a teaser form, so
    /// they can be credited (author's decision, 2026-10-30). Null for the author's own teasers,
    /// and for any saved before there was a field for it.
    /// </summary>
    public string? SuggestedBy { get; set; }

    /// <summary>
    /// Turns the closeness meter off for this question (PRD 02), for one whose classic wrong
    /// answer sits close to the right one, so Close would be a hint, or whose number isn't a
    /// quantity, like the next term of a sequence. Unticked by default, so a question that can
    /// have a meter has one (author's decision, 2026-11-26). Teasers saved before the field load
    /// unticked.
    /// </summary>
    public bool NoClosenessMeter { get; set; }

    /// <summary>Each accepted answer on its own, as written.</summary>
    public IReadOnlyList<string> AcceptedAnswers() =>
        Answer.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>
    /// A short fingerprint of what Jev is shown and asked: the question, its accepted answers and
    /// the instructions it judges them by (<see cref="JevInstructions.For"/>, left out while
    /// they're the original wording). A kept verdict stands only while this is unchanged, so
    /// editing the question or its answers, or rewording Jev's instructions, means Jev is asked
    /// again (PRD 02). The picture, solution, date and rulings don't count.
    /// </summary>
    public string Fingerprint() =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            Question + "\n" + string.Join("\n", AcceptedAnswers()) + JevInstructions.FingerprintPart(JevInstructions.For(this)))))[..16];

    /// <summary>
    /// The fewest words an accepted answer has when it's a method written out rather than a
    /// number or a name. The longest short answer in the bank is 8 words ("1 fish is worth 2
    /// bags of rice"), so 10 leaves room.
    /// </summary>
    public const int ExplanationWords = 10;

    /// <summary>
    /// Whether every accepted answer is a method written out, <see cref="ExplanationWords"/> words
    /// or more, as for "How can you find the heavy pill with one weighing?" The numbers in such an
    /// answer describe the method rather than give the answer: "every 0.1g over 325g is one heavy
    /// pill" names numbers no accepted wording has, in no set order. Held to the number rules,
    /// most right methods were wrong before Jev saw them (5 of 7 in the trial of 2026-11-03),
    /// so any answer may be asked about. Jev turned down every wrong method in that trial, at
    /// 0.12 or less. One short answer among them (a "325g", say) and the number rules hold.
    /// </summary>
    public bool IsExplanationQuestion()
    {
        var answers = AcceptedAnswers();
        return answers.Count > 0 && answers.All(a => WordCount(a) >= ExplanationWords);
    }

    /// <summary>
    /// The answer printed above the solution once it's revealed: the first accepted one. None
    /// on an explanation question with a solution: its first answer is the method the solution
    /// already walks through, so the page said it twice (review of 2026-11-03).
    /// </summary>
    public string? AnswerToShow() =>
        IsExplanationQuestion() && !string.IsNullOrWhiteSpace(Solution) ? null : AcceptedAnswers().FirstOrDefault();

    /// <summary>
    /// The most characters a visitor can type as an answer to most questions (PRD 01). The
    /// longest accepted answer outside the explanation questions is 30 characters, so this is
    /// room enough, and no more for Jev to be argued with or for its verdicts file to hold.
    /// </summary>
    public const int MaxAnswerLength = 300;

    /// <summary>
    /// The most on an explanation question, double the usual (author's decision, 2026-11-12).
    /// A whole method didn't fit in 300: a right one stopped mid-step at 298 characters, and Jev
    /// scored it 0.46. The longest solution the author has written to one is under 500.
    /// </summary>
    public const int MaxExplanationLength = 600;

    /// <summary>
    /// How many characters the answer box takes for this question: the box's limit in the
    /// browser and the server's cut behind it, so the two can't drift apart. One short accepted
    /// answer makes it an ordinary question again, back to <see cref="MaxAnswerLength"/>.
    /// </summary>
    public int MaxSubmissionLength() => IsExplanationQuestion() ? MaxExplanationLength : MaxAnswerLength;

    /// <summary>Words with a letter or digit in them, so a lone "-" or "..." isn't one.</summary>
    private static int WordCount(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Count(w => w.Any(char.IsLetterOrDigit));
}
