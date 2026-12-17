using System.Globalization;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Components.Pages;

public partial class Admin
{
    /// <summary>
    /// Jev's verdicts still in force that the author hasn't agreed with or ruled on, each with
    /// its question. One made before the question was last edited no longer counts, so it isn't
    /// listed.
    /// </summary>
    private IReadOnlyList<(JudgedAnswer Judged, BrainTeaser Teaser)> _toReview = [];

    /// <summary>The verdict whose Accept box is open, if any: one at a time.</summary>
    private JudgedAnswer? _accepting;
    private string _acceptText = string.Empty;
    private string? _acceptWarning;   // why Add added nothing, shown in the box
    private string? _acceptedNote;    // what the last Add did, shown above the list

    private void RefreshJevReviews()
    {
        _toReview = Judged.GetAll()
            .Select(j => (Judged: j, Teaser: _all.FirstOrDefault(t => t.Id == j.TeaserId)))
            .Where(r => r.Teaser is not null && r.Judged.StillStandsFor(r.Teaser) && !Agreed.Contains(r.Judged) &&
                        !r.Teaser.AcceptsAnswer(r.Judged.Submission) && !r.Teaser.RulesOut(r.Judged.Submission))
            .Select(r => (r.Judged, r.Teaser!))
            .ToList();
    }

    /// <summary>
    /// Clears the row, remembered on this Mac only. What a visitor typed never goes into the
    /// accepted answers as it is: the author rewords it in the Accept box first (PRD 02).
    /// </summary>
    private void AgreeWithJev(JudgedAnswer judged)
    {
        // With what the row said, so a bar moved later can't change what was agreed with.
        if (Store.GetById(judged.TeaserId) is { } teaser)
        {
            var kind = JevOptions.KindOf(teaser);
            Agreed.Add(judged, JevSettings.Value.Passes(judged.Chance, kind), kind);
        }
        Refresh();
    }

    /// <summary>"Number question, 80% bar": the kind of question, and the bar it holds Jev to.</summary>
    private string BarLabel(JevQuestionKind kind) =>
        $"{kind} question, {JevSettings.Value.BarFor(kind).ToString("0.##%", CultureInfo.InvariantCulture)} bar";

    /// <summary>
    /// Jev's chance as a percentage, whole where that's clear, with decimals where the whole
    /// number would read as reaching the bar when it doesn't, or the other way round: 0.796 on
    /// an 80% bar is "79.6%", not an "80%" beside "Counts as wrong" (review of issue 75).
    /// </summary>
    public static string ChanceLabel(double chance, double bar)
    {
        var passes = chance >= bar;
        for (var places = 0; places <= 4; places++)
        {
            var shown = Math.Round(chance * 100, places, MidpointRounding.AwayFromZero);
            if ((shown >= bar * 100) == passes)
            {
                return shown.ToString("0.####", CultureInfo.InvariantCulture) + "%";
            }
        }
        // A hair either side of the bar, closer than four places can show.
        return (passes ? "just over " : "just under ") + (bar * 100).ToString("0.####", CultureInfo.InvariantCulture) + "%";
    }

    /// <summary>Rules the answer wrong, which beats Jev's verdict on it, whatever that was.</summary>
    private void RuleWrong(JudgedAnswer judged) =>
        Rule(judged, t => t.NotAccepted = string.IsNullOrWhiteSpace(t.NotAccepted)
            ? AsOneAnswer(judged.Submission)
            : $"{t.NotAccepted}; {AsOneAnswer(judged.Submission)}");

    /// <summary>
    /// Enough lines for the whole wording, at about 60 characters a line in the box's width,
    /// growing as the author types, up to the most a visitor can type to any question: 600
    /// characters on an explanation question, so 11 lines.
    /// </summary>
    private int AcceptBoxRows => Math.Clamp(_acceptText.Length / 60 + 1, 2, BrainTeaser.MaxExplanationLength / 60 + 1);

    private bool IsAccepting(JudgedAnswer judged) =>
        _accepting is { } open && open.TeaserId == judged.TeaserId && open.Submission == judged.Submission;

    /// <summary>Opens the Accept box on this row, filled in with what was typed, for the author to reword.</summary>
    private void OpenAccept(JudgedAnswer judged)
    {
        _accepting = judged;
        _acceptText = judged.Submission;
        _acceptWarning = null;
        _acceptedNote = null;
    }

    private void CloseAccept()
    {
        _accepting = null;
        _acceptText = string.Empty;
        _acceptWarning = null;
    }

    /// <summary>
    /// Adds the author's wording from the Accept box to the question's accepted answers, made
    /// one answer the way a ruling is. The accepted answers are part of the question's
    /// fingerprint, so every verdict Jev made on it stops counting, this row's included, and
    /// they all leave the list. The verdicts file itself is never written here.
    /// </summary>
    private void Accept(JudgedAnswer judged)
    {
        if (Store.GetById(judged.TeaserId) is not { } teaser)
        {
            CloseAccept();
            return;
        }

        var answer = AsAcceptedAnswer(_acceptText);
        if (!answer.Any(char.IsLetterOrDigit))
        {
            // Matching looks only at letters and digits, so nothing else could ever match.
            _acceptWarning = "Nothing to add: an answer needs a letter or a digit.";
            return;
        }
        if (teaser.AcceptsAnswer(answer))
        {
            _acceptWarning = $"\"{answer}\" is already accepted, so nothing was added.";
            return;
        }
        // Accepted answers are checked first, so adding a ruled-out one would quietly undo the ruling.
        if (teaser.RulesOut(answer))
        {
            _acceptWarning = $"\"{answer}\" is ruled wrong, so nothing was added. Take it out of Ruled wrong with Edit first.";
            return;
        }

        var others = _toReview.Count(r => r.Teaser.Id == teaser.Id && r.Judged.Submission != judged.Submission);
        // Noted for the replay with the kind the question has before this answer changes it: the
        // wording is usually reworded, so the checker accepting it later can't be traced back
        // to what was typed (review of issue 75).
        var kind = JevOptions.KindOf(teaser);
        Agreed.AddAccepted(judged, JevSettings.Value.Passes(judged.Chance, kind), kind);
        Rule(judged, t => t.Answer = string.IsNullOrWhiteSpace(t.Answer) ? answer : $"{t.Answer}; {answer}");
        CloseAccept();
        _acceptedNote = $"Added \"{answer}\" to the accepted answers. Publish teasers.json afterwards." + others switch
        {
            0 => "",
            1 => " Jev's other verdict on that question no longer counts, so it has left the list too.",
            _ => $" Jev's {others} other verdicts on that question no longer count, so they have left the list too.",
        };
    }

    private void Rule(JudgedAnswer judged, Action<BrainTeaser> ruling)
    {
        if (Store.GetById(judged.TeaserId) is not { } teaser)
        {
            return;
        }
        ruling(teaser);
        Store.Save(teaser);
        // The same question open in the form would otherwise save its older answers back over this.
        if (_editingId == teaser.Id)
        {
            ruling(_form);
        }
        Refresh();
    }

    /// <summary>
    /// What was typed, as one answer. A ';' in it would split it into several, and one pair of
    /// brackets would rule out each side on its own too: "second place (or third)" would rule
    /// out a bare "second place" (PR 74 review). Matching ignores the punctuation either way.
    /// </summary>
    private static string AsOneAnswer(string typed) =>
        typed.Replace(';', ',').Replace('(', ' ').Replace(')', ' ').Trim();

    /// <summary>
    /// The Accept box's wording as it will be saved: one answer, with the gaps that brackets
    /// leave closed up ("second  or third").
    /// </summary>
    private static string AsAcceptedAnswer(string typed) =>
        string.Join(' ', AsOneAnswer(typed).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// Whether adding this wording would stop the question being one whose answers are all
    /// written-out methods (<see cref="BrainTeaser.IsExplanationQuestion"/>): one short answer is
    /// enough. Its number rules would then hold again, turning down right methods before Jev
    /// sees them, Jev would be asked for the same answer rather than the same reason
    /// (<see cref="JevInstructions"/>), so "no lol" could pass a yes-or-no question again, and
    /// the reveal would show the first answer above the solution.
    /// </summary>
    private static bool EndsMethodQuestion(BrainTeaser teaser, string typed) =>
        teaser.IsExplanationQuestion() &&
        !new BrainTeaser { Answer = $"{teaser.Answer}; {AsAcceptedAnswer(typed)}" }.IsExplanationQuestion();

    private static string MethodWarning(BrainTeaser teaser) =>
        $"Every accepted answer here is a method written out. One under {BrainTeaser.ExplanationWords} words changes that: " +
        "answers that name numbers then have to match an accepted answer's numbers before Jev sees them, " +
        "so some right methods will be marked wrong. Jev also stops requiring a reason, " +
        "so a bare conclusion padded with filler can pass." +
        (string.IsNullOrWhiteSpace(teaser.Solution)
            ? ""
            : " The reveal will also show the first accepted answer above the solution, so the method appears twice.");
}
