using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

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

public class BrainTeaser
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

    /// <summary>
    /// The number a closeness meter measures wrong answers from, whether or not
    /// <see cref="NoClosenessMeter"/> is ticked; null where the question can't have one (PRD 02).
    /// That's the first accepted answer, when it's one amount (<see cref="OneAmountIn"/>, the
    /// same test Jev's number bar uses) of at least <see cref="Closeness.SmallestAnswer"/>:
    /// "212", "35 mph", "50%". Never on an explanation or formula question, nor where another
    /// accepted answer gives a different number ("12; 15"). Other wordings naming the same number
    /// more exactly ("212.5") or with a second one beside it ("70 apples and 30 pears") don't
    /// stop it.
    /// </summary>
    public decimal? ClosenessAnswer()
    {
        var answers = AcceptedAnswers();
        if (answers.Count == 0 || IsExplanationQuestion())
        {
            return null;
        }

        var accepted = answers.SelectMany(Variants).ToList();
        if (accepted.Any(a => Arithmetic.TryEvaluate(a, out _) && !TryParseNumber(a, out _)))
        {
            return null;
        }

        if (OneAmountIn(answers[0]) is not { } target || Math.Abs(target) < Closeness.SmallestAnswer)
        {
            return null;
        }
        return accepted.Any(a => NumberGiven(a) is { } other && Math.Abs(other - target) >= 1) ? null : target;
    }

    /// <summary>
    /// The number an accepted answer gives, for the meter: its amount where it is one ("50%"
    /// gives 50), else the number it starts with ("70 apples and 30 pears" gives 70).
    /// </summary>
    private static decimal? NumberGiven(string accepted) => OneAmountIn(accepted) ?? NumberIn(accepted);

    /// <summary>
    /// Whether <paramref name="number"/> is the number one of the accepted answers gives: 533 for
    /// "533; 533 marbles". A typed "about 533" can be graded wrong (Jev off, unsure or out of
    /// today's share), and the meter then says the number is right instead of "Close" (author's
    /// decision, 2026-11-27). Held to the same places as a typed answer is: 12.667 is a stored
    /// 12.67's number (<see cref="Arithmetic.GivesStoredNumber"/>).
    /// </summary>
    public bool IsAcceptedNumber(decimal number) =>
        AcceptedAnswers().SelectMany(Variants).Any(a => NumberGiven(a) is { } value && Arithmetic.GivesStoredNumber(value, number));

    /// <summary>Whether a wrong number on this question gets a closeness reading.</summary>
    public bool ShowsClosenessMeter() => !NoClosenessMeter && ClosenessAnswer() is not null;

    /// <summary>
    /// What the answer box says on a question with a number answer (PRD 01). No example number:
    /// shown on every such question, one would be the answer itself on the day it was, as 2.67
    /// for 8/3, a classic.
    /// </summary>
    public const string RoundingNote = "Not a whole number? Round it to two decimal places.";

    /// <summary>
    /// Whether the answer box asks for an answer that isn't whole to be rounded to the hundredths
    /// (<see cref="RoundingNote"/>): on every question where an accepted answer is one amount
    /// (<see cref="OneAmountIn"/>), whole or not, so it never says which (author's decision,
    /// 2026-12-08). Not on a word, ratio, time or formula question, nor an explanation question,
    /// whose methods are too long to be one amount.
    /// </summary>
    public bool ShowsRoundingNote() =>
        AcceptedAnswers().SelectMany(Variants).Any(a => OneAmountIn(a) is not null);

    /// <summary>
    /// The number <paramref name="submission"/> gives, where this question shows a closeness
    /// meter and the submission names exactly one number ("500", "it's 500 marbles", "five
    /// hundred", "-38", "minus 35"). Null for words, or for "500 or 520" and "five, six", so one
    /// answer can't ask about two. A number with commas in it, "500,520", counts only where the
    /// answer is 1,000 or more: below that it's likelier two numbers than one.
    /// </summary>
    public decimal? NumberForMeter(string submission)
    {
        if (!ShowsClosenessMeter() || ClosenessAnswer() is not { } answer)
        {
            return null;
        }
        var numbers = MeterNumbersIn(submission);
        if (numbers.Select(n => n.Value).Distinct().ToList() is not [var guess])
        {
            return null;
        }
        return numbers.Any(n => n.Grouped) && Math.Abs(answer) < 1000 ? null : guess;
    }

    /// <summary>
    /// The numbers in a typed answer, for the closeness meter, with their signs: a minus joined
    /// to the number ("-38", "it's -38") or the word before it ("minus 35", "negative 35"). Split
    /// first at commas that don't sit between two digits, so "five, six" is two numbers, not 11.
    /// <see cref="NumbersIn"/> stays as it is: the rules for Jev read it.
    /// </summary>
    private static List<(decimal Value, bool Grouped)> MeterNumbersIn(string text)
    {
        var found = new List<(decimal, bool)>();
        foreach (var part in Regex.Split(text, @"(?<!\d),|,(?!\d)|;"))
        {
            // A lone "one" is far likelier "no one" than a guess: no answer the meter reads is under 10.
            foreach (var (at, value, grouped) in NumbersAt(part, loneOneCounts: false))
            {
                found.Add((IsNegative(part, at) ? -value : value, grouped));
            }
        }
        return found;
    }

    /// <summary>A minus joined to the number at <paramref name="at"/>, not between two numbers ("2-1"), or the word "minus" or "negative" before it.</summary>
    private static bool IsNegative(string text, int at)
    {
        if (at >= 1 && text[at - 1] is '-' or '\u2212')
        {
            return at == 1 || !char.IsLetterOrDigit(text[at - 2]);
        }
        return Regex.IsMatch(text[..at], @"(?:^|\W)(?:minus|negative)\s+$", RegexOptions.IgnoreCase);
    }

    public bool AcceptsAnswer(string submission)
    {
        var units = UnitKinds(Answer);
        if (Accepts(Answer, submission, units, symbolOnOneSide: false))
        {
            return true;
        }
        // A symbol on one side only (SymbolOnOneSideOnly) is a guess at what was meant, so the
        // author's ruling beats it: on a question answered "31" with "31 percent" ruled out, "31%"
        // passed by way of the bare "31" (found 2026-12-16).
        return Accepts(Answer, submission, units) && !Accepts(NotAccepted, submission, [], symbolOnOneSide: false);
    }

    /// <summary>
    /// Whether the author has ruled <paramref name="submission"/> wrong. A ruling catches every
    /// typing of the answer it rules out, so here a symbol may stand on one side only ("31" rules
    /// out "31%", <see cref="SymbolOnOneSideOnly"/>), "%" is "percent" ("34 percent" rules out
    /// "34%"), and a ruling still catches what it did when symbols didn't count ("26 walkers" rules
    /// out "26% walkers"), unless the checker accepts it: "26 cyclists" doesn't rule out "26%
    /// cyclists" where "26 percent cyclists" is accepted. The Jev replay reads a ruling before an accepted answer.
    /// </summary>
    public bool RulesOut(string submission) =>
        Accepts(NotAccepted, submission, [], symbolsCount: true) ||
        (Accepts(NotAccepted, submission, [], symbolsCount: false) && !AcceptsAnswer(submission));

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
    /// Whether Jev may give a second opinion on <paramref name="submission"/> (PRD 02).
    /// <list type="bullet">
    /// <item>Never on a formula question: the checker works formulas out, so it is right by definition.</item>
    /// <item>A submission that names numbers must name only one accepted answer's numbers, in
    /// its order: "it's 48" can be asked about, "50" and "50 or 48" can't, and for "2:1"
    /// neither "21" nor "1:2" can. So a wrong number rarely reaches Jev: only as part of an
    /// accepted answer naming two, the 4 of "6 red and 4 blue", which is what
    /// <see cref="NotAccepted"/> is for. Numbers inside an answer count too: the 3 of "3rd
    /// floor", both parts of "3:15".</item>
    /// <item>Where every accepted answer is a number, the submission must name one.</item>
    /// <item>Neither number rule holds on an explanation question (see <see cref="IsExplanationQuestion"/>).</item>
    /// <item>Never on a submission with no letters or digits ("?", "...", an emoji). Its
    /// <see cref="AnswerKey"/> would be empty, the same for every such submission, so one
    /// verdict would answer for them all.</item>
    /// </list>
    /// </summary>
    public bool AllowsSecondOpinion(string submission)
    {
        if (!submission.Any(char.IsLetterOrDigit))
        {
            return false;
        }

        var accepted = AcceptedAnswers().SelectMany(Variants).ToList();
        if (accepted.Any(IsFormula))
        {
            return false;
        }

        if (IsExplanationQuestion())
        {
            return true;
        }

        var acceptedNumbers = accepted.Select(a => NumbersIn(a)).Where(n => n.Count > 0).ToList();
        if (acceptedNumbers.Count == 0)
        {
            return true;
        }

        // A lone "one" is far likelier "the one on the left" than a number, so it counts only
        // where an accepted answer has a 1 in it.
        var oneCounts = acceptedNumbers.Any(n => n.Contains(1));
        var typedNumbers = NumbersIn(submission, loneOneCounts: oneCounts).Distinct().ToList();
        if (typedNumbers.Count == 0)
        {
            return accepted.Any(a => NumberIn(a) is null);
        }
        return acceptedNumbers.Any(numbers => InOrderWithin(typedNumbers, numbers));
    }

    /// <summary>
    /// Whether every accepted answer is one amount (<see cref="OneAmountIn"/>), so Jev's bar is
    /// higher on the question (PRD 02). Not where one of them isn't: a mix with a word answer
    /// ("2; twice", "12 (a dozen)"), a formula, or an explanation question.
    /// </summary>
    /// <remarks>
    /// Not the rule on whether a typed answer must name a number before Jev is asked
    /// (<see cref="AllowsSecondOpinion"/>), which is older, looser and unchanged: there "50%"
    /// is a word answer, so "half" can still be asked about.
    /// </remarks>
    public bool IsNumberQuestion()
    {
        var accepted = AcceptedAnswers().SelectMany(Variants).ToList();
        // A formula or a method written out is never one amount, so needs no rule of its own.
        return accepted.Count > 0 && accepted.All(a => OneAmountIn(a) is not null);
    }

    /// <summary>The most words after the number in an amount: "12 metres per second" (author's decision, 2026-11-27).</summary>
    public const int MostUnitWords = 3;

    /// <summary>
    /// "$5", "£3.50", "50%", "-3°C", "10kg", "30mph", "12th": an amount written as one word, its
    /// number in <c>n</c> and what's stuck on after it in <c>u</c>.
    /// </summary>
    private static readonly Regex AmountInOneWord = new(
        @"^(?:[$£€¥](?<n>-?\d[\d,]*(?:\.\d+)?)|(?<n>-?\d[\d,]*(?:\.\d+)?)(?<u>%|°[CF]?|[A-Za-z][A-Za-z/.]*))$");

    /// <summary>A unit that is really part of the number: "15 million", "3 thousand marbles".</summary>
    private static readonly Regex ScaleWord = new(@"^(?:hundred|thousand|million|billion)s?\b", RegexOptions.IgnoreCase);

    /// <summary>A time of day after the number, "10am" or "7 p.m.": a time is a word answer, as "3:15" is.</summary>
    private static readonly Regex TimeOfDay = new(@"^(?:a\.?m|p\.?m)\.?$", RegexOptions.IgnoreCase);

    /// <summary>
    /// The amount an accepted answer is, or null where it isn't one amount. The one test of it,
    /// for Jev's number bar (<see cref="IsNumberQuestion"/>) and the closeness meter
    /// (<see cref="ClosenessAnswer"/>), so neither calls an answer an amount the other doesn't.
    /// An amount is a number on its own ("48", "forty-eight"), with a symbol ("50%", "$5"),
    /// with letters stuck on ("10kg", "16th"), or followed by up to <see cref="MostUnitWords"/>
    /// words naming no other number ("30 mph", "12 metres per second", "24 legs", "12 (a dozen)").
    /// Not a ratio or two amounts ("2 : 1", "3 to 1", "15 and twenty", "6 red and 4 blue"), a
    /// number that goes on into a scale word ("15 million", which would read as 15), a time
    /// ("3:15", "10am"), a number after words ("Room 101") or a sentence (author's decision,
    /// 2026-11-27). "seven seas" counts, since nothing tells it from "seven days".
    /// </summary>
    private static decimal? OneAmountIn(string accepted)
    {
        var words = accepted.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        // The longest run of leading words that is a number: "one hundred and one" before "one".
        for (var take = words.Length; take >= 1; take--)
        {
            var lead = string.Join(' ', words[..take]);
            decimal value;
            if (!TryParseNumber(lead, out value))
            {
                if (AmountInOneWord.Match(lead) is not { Success: true } stuck ||
                    TimeOfDay.IsMatch(stuck.Groups["u"].Value) ||
                    !decimal.TryParse(stuck.Groups["n"].Value.Replace(",", ""), NumberStyles.Number | NumberStyles.AllowLeadingSign,
                        CultureInfo.InvariantCulture, out value))
                {
                    continue;
                }
            }
            var unit = string.Join(' ', words[take..]);
            var named = take == words.Length || (words.Length - take <= MostUnitWords &&
                                                 NumbersIn(unit).Count == 0 && !ScaleWord.IsMatch(unit) && !TimeOfDay.IsMatch(unit));
            return named ? value : null;
        }
        return null;
    }

    /// <summary>A sum to work out, as "5*(5-(1/5))" is, rather than a number written down.</summary>
    private static bool IsFormula(string accepted) =>
        Arithmetic.TryEvaluate(accepted, out _) && !TryParseNumber(accepted, out _);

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

    /// <summary>
    /// Whether every one of <paramref name="typed"/> is one of <paramref name="accepted"/>, in
    /// the same order: "2 to 1" for "2:1", "three" for "3:15", but not "1:2".
    /// </summary>
    private static bool InOrderWithin(IReadOnlyList<decimal> typed, IReadOnlyList<decimal> accepted)
    {
        var next = 0;
        foreach (var number in typed)
        {
            while (next < accepted.Count && !Arithmetic.GivesStoredNumber(accepted[next], number))
            {
                next++;
            }
            if (next == accepted.Count)
            {
                return false;
            }
            next++;
        }
        return true;
    }

    /// <summary>The number an accepted answer gives, as "48" or "48 mph" does; null for a word answer.</summary>
    private static decimal? NumberIn(string accepted) =>
        TryParseNumber(accepted, out var value) || TrySplitNumberAndUnit(accepted, out value, out _)
            ? value
            : null;

    /// <summary>
    /// Every number in free text, in the order written: in digits ("48", "1,000", the 2 of
    /// "2nd", both parts of "2:1") or in words ("forty-eight").
    /// </summary>
    private static List<decimal> NumbersIn(string text, bool loneOneCounts = true) =>
        NumbersAt(text, loneOneCounts).Select(n => n.Value).ToList();

    /// <summary>
    /// <see cref="NumbersIn"/>, with where each number starts and whether it was written with
    /// commas between its digits ("1,000").
    /// </summary>
    private static List<(int At, decimal Value, bool Grouped)> NumbersAt(string text, bool loneOneCounts = true)
    {
        var found = new List<(int At, decimal Value, bool Grouped)>();
        foreach (Match digits in Regex.Matches(text, @"\d[\d,]*(?:\.\d+)?"))
        {
            if (decimal.TryParse(digits.Value.Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture, out var value))
            {
                found.Add((digits.Index, value, digits.Value.TrimEnd(',').Contains(',')));
            }
        }

        // "and" stays in a run only after a scale word, "one hundred and one": "twelve and nineteen"
        // is two numbers (TryParseNumberWords).
        var run = new List<Match>();
        foreach (var word in Regex.Matches(text.ToLowerInvariant(), "[a-z]+").Append(null))
        {
            if (word is not null &&
                (SmallNumberWords.ContainsKey(word.Value) || MultiplierWords.ContainsKey(word.Value) ||
                 (word.Value == "and" && run.Count > 0 && MultiplierWords.ContainsKey(run[^1].Value))))
            {
                run.Add(word);
                continue;
            }
            var loneOne = run is [{ Value: "one" }];
            if (run.Count > 0 && (loneOneCounts || !loneOne) &&
                TryParseNumberWords(string.Join(' ', run.Select(w => w.Value)), out var value))
            {
                found.Add((run[0].Index, value, false));
            }
            run.Clear();
        }

        return found.OrderBy(f => f.At).ToList();
    }

    /// <summary>
    /// Whether <paramref name="submission"/> matches one of the ';'-separated <paramref name="answers"/>.
    /// <paramref name="questionUnits"/> are the kinds of unit the question's accepted answers give
    /// their number (<see cref="UnitKinds"/>), <paramref name="symbolsCount"/> says whether "%"
    /// and "°" count in the text (<see cref="Normalize"/>), and <paramref name="symbolOnOneSide"/>
    /// whether the same number may have a symbol on one side only (<see cref="SymbolOnOneSideOnly"/>).
    /// </summary>
    private static bool Accepts(string? answers, string submission, IReadOnlyCollection<string> questionUnits,
                                bool symbolsCount = true, bool symbolOnOneSide = true)
    {
        if (string.IsNullOrWhiteSpace(submission) || string.IsNullOrWhiteSpace(answers))
        {
            return false;
        }
        var accepted = WithStandardSigns(answers)
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .SelectMany(Variants)
            .ToList();
        return WithoutLeadIns(WithStandardSigns(submission)).Any(typed => accepted.Any(answer => Matches(answer, typed, questionUnits, symbolsCount, symbolOnOneSide)));
    }

    /// <summary>
    /// The kinds of unit, percent or degrees (<see cref="UnitKind"/>), that <paramref name="answers"/>
    /// give their numbers: "degrees" for "34; 34°; 34 degrees tilt".
    /// </summary>
    private static HashSet<string> UnitKinds(string? answers) =>
        WithStandardSigns(answers ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .SelectMany(Variants)
            .Select(a => TrySplitAmount(a, out _, out var unit) ? UnitKind(unit) : null)
            .OfType<string>()
            .ToHashSet();

    /// <summary>
    /// "percent" for a unit that is a percent ("%", "per cent", "% of them"), "degrees" for degrees
    /// ("°", "°C", "degrees wide"), else null. A temperature is in degrees too: on a question
    /// answered "34°C; 34", "34%" passed by way of the bare "34" (cold review, 2026-12-16).
    /// </summary>
    private static string? UnitKind(string unit) =>
        Normalize(unit).StartsWith("percent") ? "percent"
        : Normalize(unit).StartsWith("degree") ? "degrees"
        : null;

    /// <summary>
    /// <paramref name="text"/> with the other characters typed for a degree or percent sign made
    /// the usual ones: "˚" (a Mac's Option-K), "º", "％", "℃" and "℉". Left as they were, "34˚"
    /// was refused for "34°" once signs counted (cold review, 2026-12-16).
    /// </summary>
    private static string WithStandardSigns(string text) =>
        text.Replace('˚', '°').Replace('º', '°').Replace('％', '%').Replace("℃", "°C").Replace("℉", "°F");

    /// <summary>
    /// Words people type before the answer itself: "the answer is", "I think", "I'm pretty sure",
    /// "maybe", "it's". Only at the start, and as whole words, so "itself" keeps its "its". How
    /// sure they sound doesn't change the answer: a bare "a teapot" is as much a guess as
    /// "maybe a teapot". Left on, "I'm pretty sure it's" sent right answers to Jev, who read it
    /// as a guess and put them either side of the bar (found 2026-12-10).
    /// </summary>
    private static readonly Regex LeadIn = new(
        @"^\s*(?:(?:the|my)\s+answer\s+is|answer\s+is|answer|i\s+think(?:\s+that)?|i\s+believe(?:\s+that)?|i[’']?d\s+say|" +
        @"(?:i[’']?m\s+(?:(?:pretty|fairly|not)\s+)?|pretty\s+)sure(?:\s+that)?|i[’']?m\s+certain(?:\s+that)?|" +
        @"maybe|probably|i\s+guess(?:\s+that)?|could\s+be|" +
        @"it[’']?s|it\s+is)\b\s*[:=,]?\s*",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// What was typed, then the same with each lead-in taken off in turn: "I think it's 9", "it's
    /// 9", "9". The rest still has to be an accepted answer on its own, so a lead-in never makes
    /// a wrong answer right (PRD 02).
    /// </summary>
    private static IEnumerable<string> WithoutLeadIns(string submission)
    {
        yield return submission;
        var text = submission;
        for (var i = 0; i < 3; i++)
        {
            var shorter = LeadIn.Replace(text, "");
            if (shorter == text || string.IsNullOrWhiteSpace(shorter))
            {
                yield break;
            }
            yield return text = shorter;
        }
    }

    /// <summary>
    /// Two numbers either side of a colon: a ratio like "2:1", or a time like "3:15". Left to
    /// the text check, it would lose its colon and read "21", and accept a typed "21".
    /// </summary>
    private static readonly Regex ColonPair = new(@"^\s*(\d+(?:\.\d+)?)\s*:\s*(\d+(?:\.\d+)?)\s*$");

    /// <summary>
    /// "2:1" against "2 : 1", part by part, so "1:2" or "1:5" for "3:15" don't pass. A part too
    /// big to read, thirty nines say, is simply no match: a parse that threw would end the
    /// visitor's page (PR 74 review).
    /// </summary>
    private static bool SameColonPair(Match accepted, string submission)
    {
        var typed = ColonPair.Match(submission);
        return typed.Success &&
               Enumerable.Range(1, 2).All(g =>
                   decimal.TryParse(accepted.Groups[g].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var want) &&
                   decimal.TryParse(typed.Groups[g].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var got) &&
                   want == got);
    }

    /// <summary>
    /// An accepted answer like "12 (a dozen)" also accepts "12", "a dozen",
    /// and the full "12 (a dozen)". Only a single parenthetical group is split
    /// this way — formula answers such as "5*(5-(1/5))" have multiple/nested
    /// parentheses and are left intact so they aren't matched by a fragment. Nor is a method
    /// written out (<see cref="ExplanationWords"/> words or more): an aside in one, "(325 pills
    /// in all)", is part of the method, not an answer on its own (review of 2026-11-03). Nor is a
    /// formula with one pair: split, "2*(3+9)" was solved by "3+9", or a bare "2" (found
    /// 2026-12-12). A number with its working beside it, "24 (2*12)", still is, though it would
    /// work out as 24 times 24: the two parts come to the same number.
    /// </summary>
    private static IEnumerable<string> Variants(string accepted)
    {
        yield return accepted;

        if (accepted.Count(c => c == '(') != 1 || accepted.Count(c => c == ')') != 1 ||
            WordCount(accepted) >= ExplanationWords)
        {
            yield break;
        }

        var open = accepted.IndexOf('(');
        var close = accepted.IndexOf(')');
        if (close > open)
        {
            var outside = (accepted[..open] + accepted[(close + 1)..]).Trim();
            var inside = accepted[(open + 1)..close].Trim();
            if (outside.Length > 0 && IsFormula(accepted) && !IsNumberWithWorking(outside, inside))
            {
                yield break;
            }
            yield return outside;
            yield return inside;
        }
    }

    /// <summary>Whether a bracket holds the working for the number beside it: "24 (2*12)", "2.67 (8/3)".</summary>
    private static bool IsNumberWithWorking(string number, string working) =>
        TryParseNumber(number, out var value) && Arithmetic.TryEvaluate(working, out var result) &&
        Arithmetic.GivesStoredNumber(value, result);

    private static bool Matches(string accepted, string submission, IReadOnlyCollection<string> questionUnits,
                                bool symbolsCount, bool symbolOnOneSide)
    {
        if (ColonPair.Match(accepted) is { Success: true } pair)
        {
            return SameColonPair(pair, submission);
        }

        submission = WithDigitGroupsJoined(accepted, submission);

        // Numeric answers compare by value, so "9", "9.0", "1,000" vs "1000",
        // and spelled-out words like "eighty" all line up. One written to the hundredths takes
        // the typed number rounded to the hundredths: 2.667 for "2.67" (Arithmetic.GivesStoredNumber).
        var acceptedIsNumber = TryParseNumber(accepted, out var acceptedNumber);
        if (acceptedIsNumber && TryParseNumber(submission, out var submittedNumber))
        {
            return Arithmetic.GivesStoredNumber(acceptedNumber, submittedNumber);
        }

        // A formula answer is judged by its arithmetic and nothing else. The checks below compare
        // text with its symbols stripped, so they would pass "5+5+1+5" (16) or a bare "5515" for
        // a stored "5*(5-(1/5))" on its digits alone. Found by the test audit of 2026-09-28.
        var acceptedEvaluates = Arithmetic.TryEvaluate(accepted, out var acceptedResult);
        if (acceptedEvaluates && !acceptedIsNumber)
        {
            return SolvesFormula(accepted, acceptedResult, submission);
        }

        // Plain-number answer: any arithmetic reaching it counts as showing work, held to the
        // number as written, so "8/3" gives "2.67".
        if (acceptedEvaluates && Arithmetic.TryEvaluate(submission, out var submittedResult) &&
            Arithmetic.GivesStoredNumber(acceptedNumber, submittedResult))
        {
            return true;
        }

        // Nor is a plain-number answer matched by a sum or ratio that comes to something else,
        // just because their digits run together once the symbols go: "2:1", "2-1" or "2+1"
        // for "21", "2/5" for "2.5" (PR 74 review). The other way round is rule 9.
        if (TryParseNumber(accepted, out _) &&
            (ColonPair.IsMatch(submission) || Arithmetic.TryEvaluate(submission, out _)))
        {
            return false;
        }

        // Same, but for a number followed by a unit ("80 degrees" vs "eighty degrees"). A
        // different number is a wrong answer here and now: left to the text check below, it
        // loses its point or space and reads the same, so "4.8 mph" and "4 8 mph" passed for
        // "48 mph" and "53.3 bottles" for "533.33 bottles" (review of 2026-11-03).
        // A unit stuck to its number ("4.8mph", "50%", "$5") is split the same way: left whole, it
        // reached the text check too, and "4.8mph" passed for "48 mph" (2026-12-08).
        if (TrySplitAmount(accepted, out var acceptedValue, out var acceptedUnit) &&
            TrySplitAmount(submission, out var submittedValue, out var submittedUnit))
        {
            if (!Arithmetic.GivesStoredNumber(acceptedValue, submittedValue))
            {
                return false;
            }
            if (Normalize(acceptedUnit, symbolsCount) == Normalize(submittedUnit, symbolsCount))
            {
                return true;
            }
        }

        // The step above needs a unit on both sides. With a unit on one side only, or a space in
        // the typed number, a different number reached the text check and lost its point or space
        // there: "3.5%" passed for "35", "3.5" for "35%", "6.5" for "65°" and "7 0" for "70"
        // (2026-12-13). The same number with a symbol on one side passes: "35" and "35 %" for "35%".
        if (LeadingNumber(accepted) is { } acceptedLead && LeadingNumber(submission) is { } submittedLead)
        {
            if (!Arithmetic.GivesStoredNumber(acceptedLead, submittedLead))
            {
                return false;
            }
            if (symbolOnOneSide && SymbolOnOneSideOnly(accepted, submission, questionUnits))
            {
                return true;
            }
        }

        var normalizedAccepted = Normalize(accepted, symbolsCount);
        if (normalizedAccepted.Length > 0 && normalizedAccepted == Normalize(submission, symbolsCount))
        {
            return true;
        }
        return symbolsCount && symbolOnOneSide && DegreeSignOnOneSideOnly(accepted, submission, questionUnits);
    }

    /// <summary>
    /// The same answer with a degree sign on one side only: "34° tilt" and "34 tilt", "a 34° bend"
    /// and "a 34 bend". Left off, a degree sign rarely changes the meaning, as a percent sign does
    /// ("26 cyclists" isn't "26% cyclists"), so these match as they did before signs counted; they
    /// were refused for a while (cold review, 2026-12-16). Not on a question whose accepted answers
    /// give a percent: there "26°" isn't "26".
    /// </summary>
    private static bool DegreeSignOnOneSideOnly(string accepted, string submission, IReadOnlyCollection<string> questionUnits)
    {
        if (accepted.Contains('°') == submission.Contains('°') || questionUnits.Contains("percent"))
        {
            return false;
        }
        var withoutSign = Normalize(accepted.Replace("°", ""));
        return withoutSign.Length > 0 && withoutSign == Normalize(submission.Replace("°", ""));
    }

    /// <summary>
    /// A number at the start written in digit groups split by single spaces, "2 750 000", the
    /// way many countries write 2,750,000, or by the narrow and non-breaking spaces that French
    /// typing and pasted text use: 1 to 3 digits, then groups of exactly 3. So "7 34"
    /// and "1 0" aren't one. Nor is "7 340,5": where digits are grouped with spaces, the comma is
    /// the decimal point, so that is 7340.5.
    /// </summary>
    private static readonly Regex SpacedDigitGroups = new(@"^\s*-?\d{1,3}(?:[ \u00A0\u2009\u202F]\d{3})+(?![\d,])");

    /// <summary>
    /// <paramref name="submission"/> with a number written in spaced digit groups
    /// (<see cref="SpacedDigitGroups"/>) closed up, where that gives the accepted answer's number:
    /// "2 750 000" for 2750000. Read as 2 and then a unit, it was refused outright (found
    /// 2026-12-16). Only then, so a list keeps its spaces: "160 320 480" for "160, 320, 480". A
    /// different number is left as typed, and is wrong as before.
    /// </summary>
    private static string WithDigitGroupsJoined(string accepted, string submission)
    {
        var groups = SpacedDigitGroups.Match(submission);
        if (!groups.Success)
        {
            return submission;
        }
        var joined = string.Concat(groups.Value.Where(c => !char.IsWhiteSpace(c))) + submission[groups.Length..];
        return LeadingNumber(accepted) is { } want && LeadingNumber(joined) is { } got &&
               Arithmetic.GivesStoredNumber(want, got)
            ? joined
            : submission;
    }

    /// <summary>
    /// The same number bare on one side and with a symbol for its unit on the other: "35%" and
    /// "35", "65°" and "65", "$70" and "70" (PR 114). Not a percent or degrees typed on a question
    /// whose accepted answers give the number the other kind of unit: on one answered "34; 34°",
    /// "34 %" passed by way of the bare "34" (found 2026-12-16).
    /// </summary>
    private static bool SymbolOnOneSideOnly(string accepted, string submission, IReadOnlyCollection<string> questionUnits)
    {
        var acceptedBare = TryParseNumber(accepted, out _);
        if (acceptedBare == TryParseNumber(submission, out _) ||
            !TrySplitAmount(acceptedBare ? submission : accepted, out _, out var unit) ||
            unit.Any(char.IsLetterOrDigit))
        {
            return false;
        }
        return !acceptedBare || UnitKind(unit) is not { } typed || questionUnits.All(kind => kind == typed);
    }

    /// <summary>
    /// Whether <paramref name="submission"/> solves a formula puzzle ("make 24 from 5, 5, 5, 1"):
    /// it comes to the stored formula's value, from exactly its numbers, so any equivalent way of
    /// writing it counts ("(5-1/5)*5") but a bare "24" or an unrelated "12+12" doesn't. The letter
    /// x is times, and the total may be written after the formula ("2 x (3 + 9) = 24") where it is
    /// what the formula comes to. The total isn't one of the numbers used (found 2026-12-12).
    /// </summary>
    /// <remarks>
    /// Read here and not in <see cref="Arithmetic.TryEvaluate"/>, which also decides what an
    /// accepted answer is: there, a stored "4x4" would stop being a word and become a sum.
    /// </remarks>
    private static bool SolvesFormula(string accepted, decimal acceptedResult, string submission)
    {
        var equals = submission.IndexOf('=');
        var formula = (equals < 0 ? submission : submission[..equals]).Replace('x', '*').Replace('X', '*');
        if (TryParseNumber(formula, out _) ||
            !Arithmetic.TryEvaluate(formula, out var result) ||
            !Arithmetic.ValuesClose(acceptedResult, result) ||
            !Arithmetic.Operands(accepted).SequenceEqual(Arithmetic.Operands(formula)))
        {
            return false;
        }
        return equals < 0 ||
               (TryParseNumber(submission[(equals + 1)..], out var total) && Arithmetic.ValuesClose(result, total));
    }

    /// <summary>
    /// A number with its unit stuck on, as one word or the start of one: "48mph", "48-mph",
    /// "50%", "-3°C", "10kg", "3rd floor", or a currency sign before it, "$5". The unit starts
    /// with a letter or a symbol, so "2-1" and "3:15" aren't one.
    /// </summary>
    private static readonly Regex StuckUnit = new(
        @"^(?:(?<u>[$£€¥])(?<n>\d[\d,]*(?:\.\d+)?)|(?<n>-?\d[\d,]*(?:\.\d+)?)-?(?<u>[A-Za-z%°].*))$");

    /// <summary>
    /// Rule 4's number and unit: <see cref="TrySplitNumberAndUnit"/>'s "80 degrees", or the same
    /// with the unit stuck on (<see cref="StuckUnit"/>). For matching only: the rules on asking Jev
    /// read <see cref="NumberIn"/>, where "50%" is still a word answer, so "half" can be asked about.
    /// </summary>
    private static bool TrySplitAmount(string text, out decimal value, out string unit)
    {
        if (TrySplitNumberAndUnit(text, out value, out unit))
        {
            return true;
        }
        var stuck = StuckUnit.Match(text.Trim());
        unit = stuck.Groups["u"].Value;
        return stuck.Success &&
               decimal.TryParse(stuck.Groups["n"].Value.Replace(",", ""), NumberStyles.Number | NumberStyles.AllowLeadingSign,
                   CultureInfo.InvariantCulture, out value);
    }

    /// <summary>
    /// The number an answer is or starts with: "35", "35%", "65°", "48 mph". Null when it has none.
    /// </summary>
    private static decimal? LeadingNumber(string text) =>
        TryParseNumber(text, out var value) || TrySplitAmount(text, out value, out _) ? value : null;

    /// <summary>A percent or degree sign stuck to a word, "forty%" or "thirty°": split off, it is the unit.</summary>
    private static readonly Regex SymbolAfterWord = new(@"(?<=[A-Za-z])([%°])");

    /// <summary>
    /// Splits "80 degrees" / "eighty degrees" / "48 mph" into value + unit,
    /// taking the longest leading run of words that parses as a number. A percent or degree sign
    /// stuck to a number in words is its unit: "eighty°" is 80 and "°". Left on, "three hundred and
    /// forty°" read as "three hundred and" and "forty°" (found 2026-12-16).
    /// </summary>
    private static bool TrySplitNumberAndUnit(string text, out decimal value, out string unit)
    {
        value = 0;
        unit = string.Empty;

        // Any space splits words, a non-breaking one too: split only at plain spaces, "7 34" typed
        // with a non-breaking space was one word, so its leading number went unread and it passed
        // for 734 (cold review, 2026-12-16).
        var words = SymbolAfterWord.Replace(text.Trim(), " $1").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2)
        {
            return false;
        }

        for (var take = words.Length - 1; take >= 1; take--)
        {
            if (TryParseNumber(string.Join(' ', words[..take]), out var parsed))
            {
                value = parsed;
                unit = string.Join(' ', words[take..]);
                return unit.Length > 0;
            }
        }
        return false;
    }

    /// <summary>
    /// Parses a number written as digits ("80", "1,000", "-5.5") or as English
    /// words ("eighty", "forty-eight", "five thousand", "one hundred and one").
    /// </summary>
    private static bool TryParseNumber(string text, out decimal value)
    {
        if (decimal.TryParse(
                text.Trim().TrimEnd('.').Replace(",", ""),
                NumberStyles.Number | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture,
                out value))
        {
            return true;
        }
        return TryParseNumberWords(text, out value);
    }

    private static readonly Dictionary<string, long> SmallNumberWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["zero"] = 0, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4,
        ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9,
        ["ten"] = 10, ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13,
        ["fourteen"] = 14, ["fifteen"] = 15, ["sixteen"] = 16, ["seventeen"] = 17,
        ["eighteen"] = 18, ["nineteen"] = 19, ["twenty"] = 20, ["thirty"] = 30,
        ["forty"] = 40, ["fourty"] = 40, ["fifty"] = 50, ["sixty"] = 60,
        ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90,
    };

    private static readonly Dictionary<string, long> MultiplierWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["hundred"] = 100, ["thousand"] = 1_000, ["million"] = 1_000_000, ["billion"] = 1_000_000_000,
    };

    /// <summary>
    /// A number in words. "and" joins only after a scale word, as in "one hundred and one" or
    /// "two thousand and five": between two smaller numbers it lists them, so "twelve and nineteen"
    /// is two numbers, not 31. Read as 31, it was refused outright for an accepted "12 and 19"
    /// (found 2026-12-16).
    /// </summary>
    private static bool TryParseNumberWords(string text, out decimal value)
    {
        value = 0;
        var words = text.ToLowerInvariant()
            .Replace('-', ' ')
            .Split([' ', '\t', ',', '.'], StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w is not "a")
            .ToArray();

        if (words.Length == 0)
        {
            return false;
        }

        long total = 0, current = 0;
        var sawNumberWord = false;
        string? previous = null;

        foreach (var word in words)
        {
            if (word == "and")
            {
                if (previous is null || !MultiplierWords.ContainsKey(previous))
                {
                    return false;
                }
                previous = word;
                continue;
            }
            previous = word;

            if (SmallNumberWords.TryGetValue(word, out var small))
            {
                current += small;
                sawNumberWord = true;
            }
            else if (MultiplierWords.TryGetValue(word, out var multiplier))
            {
                if (!sawNumberWord && multiplier >= 1000)
                {
                    return false;   // "thousand" alone isn't a number
                }
                if (current == 0)
                {
                    current = 1;    // "hundred" → 100
                }
                if (multiplier == 100)
                {
                    current *= multiplier;
                }
                else
                {
                    total += current * multiplier;
                    current = 0;
                }
                sawNumberWord = true;
            }
            else
            {
                return false;   // any non-number word ⇒ not a spelled-out number
            }
        }

        if (!sawNumberWord)
        {
            return false;
        }
        value = total + current;
        return true;
    }

    /// <summary>
    /// An answer reduced for telling two typings of it apart: lower case, letters and digits, and
    /// what is part of a number: the symbols in "2.5", "2:1", "2-1", "-3" or "1/2", and the
    /// space in "2 1". So "Right behind the leader!" and "right behind the leader" share a key,
    /// but "2-1" and "21" don't: stripped like the rest, they would, and a verdict on one would
    /// be reused for the other (PR 74 review). A percent or degree sign is kept too, so "34%",
    /// "34°" and "34" are three answers.
    /// </summary>
    public static string AnswerKey(string text)
    {
        var compact = new StringBuilder(text.Length);
        var afterSpace = false;
        foreach (var c in WithStandardSigns(text).ToLowerInvariant())
        {
            if (char.IsWhiteSpace(c))
            {
                afterSpace = true;
                continue;
            }
            if (afterSpace && compact.Length > 0 && char.IsDigit(compact[^1]) && char.IsDigit(c))
            {
                compact.Append(' ');
            }
            afterSpace = false;
            compact.Append(c);
        }

        var key = new StringBuilder(compact.Length);
        for (var i = 0; i < compact.Length; i++)
        {
            var c = compact[i];
            var startsOrJoinsNumber = i + 1 < compact.Length && char.IsDigit(compact[i + 1]) &&
                                      (i == 0 || !char.IsLetter(compact[i - 1]));
            // A percent or degree sign is kept: the checker tells "34%" from "34°" and "34", so a
            // verdict on one mustn't be reused for another (cold review, 2026-12-16).
            if (char.IsLetterOrDigit(c) || startsOrJoinsNumber || c is '%' or '°')
            {
                key.Append(c);
            }
        }
        return key.ToString();
    }

    /// <summary>
    /// Text reduced for comparing: lower case, letters and digits. A percent sign reads "percent"
    /// and a degree sign "degrees", so they still tell two units apart: dropped like the rest, "34%"
    /// passed for "34°", and "26% cyclists" was a ruled-out "26 cyclists" (found 2026-12-16). A degree
    /// sign left off still matches by another rule (<see cref="DegreeSignOnOneSideOnly"/>), so "-3 C"
    /// matches "-3°C". With <paramref name="symbolsCount"/> false they are dropped like the rest, as
    /// before, for the author's rulings (<see cref="RulesOut"/>).
    /// </summary>
    private static string Normalize(string text, bool symbolsCount = true) =>
        new((symbolsCount ? text.Replace("%", " percent ").Replace("°", " degrees ") : text)
            .ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
}
