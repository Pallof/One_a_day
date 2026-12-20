using System.Globalization;
using System.Text.RegularExpressions;

namespace OneADay.Models;

public partial class BrainTeaser
{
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

    [GeneratedRegex(@"(?<!\d),|,(?!\d)|;", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex MeterDelimiterRegex();

    [GeneratedRegex(@"(?:^|\W)(?:minus|negative)\s+$", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NegativeWordRegex();

    /// <summary>
    /// The numbers in a typed answer, for the closeness meter, with their signs: a minus joined
    /// to the number ("-38", "it's -38") or the word before it ("minus 35", "negative 35"). Split
    /// first at commas that don't sit between two digits, so "five, six" is two numbers, not 11.
    /// <see cref="NumbersIn"/> stays as it is: the rules for Jev read it.
    /// </summary>
    private static List<(decimal Value, bool Grouped)> MeterNumbersIn(string text)
    {
        var found = new List<(decimal, bool)>();
        foreach (var part in MeterDelimiterRegex().Split(text))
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
        return NegativeWordRegex().IsMatch(text[..at]);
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
    [GeneratedRegex(
        @"^(?:[$£€¥](?<n>-?\d[\d,]*(?:\.\d+)?)|(?<n>-?\d[\d,]*(?:\.\d+)?)(?<u>%|°[CF]?|[A-Za-z][A-Za-z/.]*))$",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex AmountInOneWordRegex();

    /// <summary>A unit that is really part of the number: "15 million", "3 thousand marbles".</summary>
    [GeneratedRegex(@"^(?:hundred|thousand|million|billion)s?\b", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ScaleWordRegex();

    /// <summary>A time of day after the number, "10am" or "7 p.m.": a time is a word answer, as "3:15" is.</summary>
    [GeneratedRegex(@"^(?:a\.?m|p\.?m)\.?$", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TimeOfDayRegex();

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
                if (AmountInOneWordRegex().Match(lead) is not { Success: true } stuck ||
                    TimeOfDayRegex().IsMatch(stuck.Groups["u"].Value) ||
                    !decimal.TryParse(stuck.Groups["n"].Value.Replace(",", ""), NumberStyles.Number | NumberStyles.AllowLeadingSign,
                        CultureInfo.InvariantCulture, out value))
                {
                    continue;
                }
            }
            var unit = string.Join(' ', words[take..]);
            var named = take == words.Length || (words.Length - take <= MostUnitWords &&
                                                 NumbersIn(unit).Count == 0 && !ScaleWordRegex().IsMatch(unit) && !TimeOfDayRegex().IsMatch(unit));
            return named ? value : null;
        }
        return null;
    }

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

    /// <summary><see cref="NumbersIn"/>, with a minus in front counted (<see cref="IsNegative"/>).</summary>
    private static List<decimal> SignedNumbersIn(string text) =>
        NumbersAt(text).Select(n => IsNegative(text, n.At) ? -n.Value : n.Value).ToList();

    [GeneratedRegex(@"\d[\d,]*(?:\.\d+)?", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex DigitRunRegex();

    [GeneratedRegex("[a-z]+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LetterWordRegex();

    /// <summary>
    /// <see cref="NumbersIn"/>, with where each number starts and whether it was written with
    /// commas between its digits ("1,000").
    /// </summary>
    private static List<(int At, decimal Value, bool Grouped)> NumbersAt(string text, bool loneOneCounts = true)
    {
        var found = new List<(int At, decimal Value, bool Grouped)>();
        foreach (Match digits in DigitRunRegex().Matches(text))
        {
            if (decimal.TryParse(digits.Value.Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture, out var value))
            {
                found.Add((digits.Index, value, digits.Value.TrimEnd(',').Contains(',')));
            }
        }

        // "and" stays in a run only after a scale word, "one hundred and one": "twelve and nineteen"
        // is two numbers (TryParseNumberWords).
        var run = new List<Match>();
        foreach (var word in LetterWordRegex().Matches(text.ToLowerInvariant()).Append(null))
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
    /// A number with its unit stuck on, as one word or the start of one: "48mph", "48-mph",
    /// "50%", "-3°C", "10kg", "3rd floor", or a currency sign before it, "$5". The unit starts
    /// with a letter or a symbol, so "2-1" and "3:15" aren't one.
    /// </summary>
    [GeneratedRegex(
        @"^(?:(?<u>[$£€¥])(?<n>\d[\d,]*(?:\.\d+)?)|(?<n>-?\d[\d,]*(?:\.\d+)?)-?(?<u>[A-Za-z%°].*))$",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex StuckUnitRegex();

    /// <summary>
    /// Rule 4's number and unit: <see cref="TrySplitNumberAndUnit"/>'s "80 degrees", or the same
    /// with the unit stuck on (<see cref="StuckUnitRegex"/>). For matching only: the rules on asking Jev
    /// read <see cref="NumberIn"/>, where "50%" is still a word answer, so "half" can be asked about.
    /// </summary>
    private static bool TrySplitAmount(string text, out decimal value, out string unit)
    {
        if (TrySplitNumberAndUnit(text, out value, out unit))
        {
            return true;
        }
        var stuck = StuckUnitRegex().Match(text.Trim());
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
    [GeneratedRegex(@"(?<=[A-Za-z])([%°])", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SymbolAfterWordRegex();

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
        var words = SymbolAfterWordRegex().Replace(text.Trim(), " $1").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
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
                    current = 1;    // "hundred" -> 100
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
                return false;   // any non-number word => not a spelled-out number
            }
        }

        if (!sawNumberWord)
        {
            return false;
        }
        value = total + current;
        return true;
    }
}
