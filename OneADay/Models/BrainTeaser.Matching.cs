using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace OneADay.Models;

public partial class BrainTeaser
{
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

    /// <summary>A sum to work out, as "5*(5-(1/5))" is, rather than a number written down.</summary>
    private static bool IsFormula(string accepted) =>
        Arithmetic.TryEvaluate(accepted, out _) && !TryParseNumber(accepted, out _);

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
        return WithoutLeadIns(WithoutEnding(WithStandardSigns(submission))).Any(typed => accepted.Any(answer => Matches(answer, typed, questionUnits, symbolsCount, symbolOnOneSide)));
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
    /// <paramref name="text"/> without the punctuation that ends it: "is it 8.3?" is 8.3. Left on,
    /// "8.3?" wasn't read as a number, lost its point in the text check and passed for "83", and
    /// "2:1?" was refused for "2:1" (found 2026-12-19).
    /// </summary>
    private static string WithoutEnding(string text)
    {
        // Any space counts: the answer box takes several lines, so Enter leaves a line break at the end.
        var end = text.Length;
        while (end > 0 && (char.IsWhiteSpace(text[end - 1]) || "?!.…,".Contains(text[end - 1])))
        {
            end--;
        }
        return text[..end];
    }

    /// <summary>
    /// Words people type before the answer itself: "the answer is", "I think", "I'm pretty sure",
    /// "maybe", "it's", and the same asked as a question: "is it", "could it be". Only at the
    /// start, and as whole words, so "itself" keeps its "its". How sure they sound doesn't change
    /// the answer: a bare "a teapot" is as much a guess as "maybe a teapot" or "is it a teapot?".
    /// Left on, "I'm pretty sure it's" sent right answers to Jev, who read it as a guess and put
    /// them either side of the bar (found 2026-12-10). So did the questions, the hedges and a "hmm"
    /// before them: he failed 28 of 72 right answers typed as "is it ...?" (found 2026-12-19).
    /// Dots and other punctuation after one go with it, "hmm... 9", but not the point of ".5" or a minus.
    /// </summary>
    [GeneratedRegex(
        @"^\s*(?:(?:the|my)\s+answer\s+is|answer\s+is|answer|i\s+think(?:\s+that)?|i\s+believe(?:\s+that)?|i[’']?d\s+say|" +
        @"(?:i[’']?m\s+(?:(?:pretty|fairly|not)\s+)?|pretty\s+)sure(?:\s+that)?|i[’']?m\s+certain(?:\s+that)?|" +
        @"maybe|probably|perhaps|possibly|i\s+guess(?:\s+that)?|(?:it\s+)?(?:could|might|may)\s+be|" +
        @"is\s+it|are\s+they|is\s+the\s+answer|(?:could|would|might)\s+it\s+be|what\s+about|what\s+is|what[’']?s|" +
        @"h+m+|u+m+|so|wait|" +
        @"it[’']?s|it\s+is)\b(?:[\s:=,;!?…\u2013\u2014]|\.{2,}|\.(?!\d))*",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex LeadInRegex();

    /// <summary>
    /// What was typed, then the same with each lead-in taken off in turn: "I think it's 9", "it's
    /// 9", "9". The rest still has to be an accepted answer on its own, so a lead-in never makes
    /// a wrong answer right (PRD 02).
    /// </summary>
    private static IEnumerable<string> WithoutLeadIns(string submission)
    {
        yield return submission;
        var text = submission;
        for (var i = 0; i < 4; i++)   // "hmm, so I think it's 9" has four
        {
            var shorter = LeadInRegex().Replace(text, "");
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
    [GeneratedRegex(@"^\s*(\d+(?:\.\d+)?)\s*:\s*(\d+(?:\.\d+)?)\s*$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ColonPairRegex();

    /// <summary>
    /// "2:1" against "2 : 1", part by part, so "1:2" or "1:5" for "3:15" don't pass. A part too
    /// big to read, thirty nines say, is simply no match: a parse that threw would end the
    /// visitor's page (PR 74 review).
    /// </summary>
    private static bool SameColonPair(Match accepted, string submission)
    {
        var typed = ColonPairRegex().Match(submission);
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
        if (ColonPairRegex().Match(accepted) is { Success: true } pair)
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
            (ColonPairRegex().IsMatch(submission) || Arithmetic.TryEvaluate(submission, out _)))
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
        var sameText = (normalizedAccepted.Length > 0 && normalizedAccepted == Normalize(submission, symbolsCount)) ||
                       (symbolsCount && symbolOnOneSide && DegreeSignOnOneSideOnly(accepted, submission, questionUnits));
        return sameText && NamesTheSameNumbers(accepted, submission);
    }

    /// <summary>
    /// Whether the numbers in a submission that reads the same as an accepted answer are that
    /// answer's. The text check drops points, colons and minuses, so marks that keep a typed number
    /// from being read as one let a different one through: "8.3)" passed for "83" (cold review,
    /// 2026-12-19). A submission with no number read in it ("twentysix") is left to its words.
    /// </summary>
    private static bool NamesTheSameNumbers(string accepted, string submission)
    {
        var typed = SignedNumbersIn(submission);
        var stored = SignedNumbersIn(accepted);
        return typed.Count == 0 || (stored.Count != 1 && stored.Count != typed.Count) || stored.SequenceEqual(typed);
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
    [GeneratedRegex(@"^\s*-?\d{1,3}(?:[ \u00A0\u2009\u202F]\d{3})+(?![\d,])", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SpacedDigitGroupsRegex();

    /// <summary>
    /// <paramref name="submission"/> with a number written in spaced digit groups
    /// (<see cref="SpacedDigitGroupsRegex"/>) closed up, where that gives the accepted answer's number:
    /// "2 750 000" for 2750000. Read as 2 and then a unit, it was refused outright (found
    /// 2026-12-16). Only then, so a list keeps its spaces: "160 320 480" for "160, 320, 480". A
    /// different number is left as typed, and is wrong as before.
    /// </summary>
    private static string WithDigitGroupsJoined(string accepted, string submission)
    {
        var groups = SpacedDigitGroupsRegex().Match(submission);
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
