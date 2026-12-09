using System.Globalization;

namespace OneADay.Models;

/// <summary>
/// Shared arithmetic for anything that has to judge a written expression —
/// teaser answers (<see cref="BrainTeaser"/>) and the Twenty Four game.
/// Keeping one implementation means the "compare at the thousandths place"
/// rule, and the hundredths for answers written to two places, can't drift between them.
/// </summary>
public static class Arithmetic
{
    // ---- Arithmetic expression evaluation -------------------------------------
    // Lets formula answers be compared by what they compute rather than how they
    // were typed. Grammar:
    //   expr   := term (('+' | '-') term)*
    //   term   := factor (('*' | '/') factor | '(' expr ')')*     ← implicit ×
    //   factor := ('+' | '-')? (number | '(' expr ')')

    private const int MaxExpressionDepth = 32;

    /// <summary>
    /// Evaluates a basic arithmetic expression (+ - * / and parentheses, with
    /// × ÷ accepted). Returns false for anything that isn't a well-formed
    /// expression, including division by zero.
    /// </summary>
    public static bool TryEvaluate(string text, out decimal value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var s = text.Replace(",", "").Replace('×', '*').Replace('÷', '/').Replace('−', '-');
        var i = 0;
        try
        {
            if (!TryParseExpr(s, ref i, 0, out value))
            {
                return false;
            }
        }
        catch (Exception e) when (e is OverflowException or DivideByZeroException)
        {
            return false;
        }

        SkipWhitespace(s, ref i);
        return i == s.Length;   // the whole string must be consumed
    }

    /// <summary>
    /// The numeric literals an expression is built from, sorted so two orderings
    /// of the same numbers compare equal. Used to enforce that a formula answer
    /// uses exactly the numbers the question provided.
    /// </summary>
    public static List<decimal> Operands(string text)
    {
        var s = text.Replace(",", "");
        var operands = new List<decimal>();
        var i = 0;
        while (i < s.Length)
        {
            if (!char.IsDigit(s[i]) && !(s[i] == '.' && i + 1 < s.Length && char.IsDigit(s[i + 1])))
            {
                i++;
                continue;
            }
            var start = i;
            while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.'))
            {
                i++;
            }
            if (decimal.TryParse(s[start..i], NumberStyles.Number, CultureInfo.InvariantCulture, out var n))
            {
                operands.Add(n);
            }
        }
        operands.Sort();
        return operands;
    }

    /// <summary>
    /// Numeric answers are compared at the thousandths place. Puzzle arithmetic
    /// rarely divides evenly, 1/3 run forever — so both sides are
    /// rounded to 3 decimals before comparing. That makes "1/3" match a stored
    /// "0.333" failing an answer that is plainly correct.
    /// </summary>
    public const int ComparisonDecimals = 3;

    public static decimal Round(decimal value) =>
        Math.Round(value, ComparisonDecimals, MidpointRounding.AwayFromZero);

    public static bool ValuesClose(decimal a, decimal b) =>
        Round(a) == Round(b);

    /// <summary>
    /// The places a question asks for an answer that isn't a whole number: the hundredths, so
    /// 8/3 is written 2.67 (author's decision, 2026-12-08, for questions written from then on).
    /// </summary>
    public const int RoundedAnswerDecimals = 2;

    /// <summary>
    /// Whether a number the solver gave is a stored answer's number. Compared at the thousandths,
    /// as <see cref="ValuesClose"/> is, except where the hundredths come into it, as questions now
    /// ask for. A stored number written to the hundredths takes the solver's rounded to them: 2.667,
    /// 2.6667 and 8/3 all give a stored 2.67. A stored number written to more places, before the
    /// rule, is rounded to them for a solver who typed no more: 0.33 gives a stored 0.333, and 2.7
    /// a stored 2.698, as 2.70 written short. Only to the
    /// hundredths: rounded to fewer places, a stored "37" would take 37.4, and "37.3" would take
    /// 37.25.
    /// </summary>
    /// <param name="stored">
    /// The number as the author wrote it, whose places say how it was rounded: 2 for "2.67", 0
    /// for "48" or "forty-eight". Not one worked out from a formula, whose places mean nothing.
    /// </param>
    /// <param name="given">The solver's number: as typed, or worked out from what they typed.</param>
    public static bool GivesStoredNumber(decimal stored, decimal given)
    {
        if (stored.Scale == RoundedAnswerDecimals)
        {
            return ToTheHundredths(given) == stored;
        }
        if (given.Scale <= RoundedAnswerDecimals && stored.Scale > RoundedAnswerDecimals)
        {
            return ToTheHundredths(stored) == given;
        }
        return ValuesClose(stored, given);
    }

    private static decimal ToTheHundredths(decimal value) =>
        Math.Round(value, RoundedAnswerDecimals, MidpointRounding.AwayFromZero);

    private static void SkipWhitespace(string s, ref int i)
    {
        while (i < s.Length && char.IsWhiteSpace(s[i]))
        {
            i++;
        }
    }

    private static bool TryParseExpr(string s, ref int i, int depth, out decimal value)
    {
        value = 0;
        if (depth > MaxExpressionDepth || !TryParseTerm(s, ref i, depth, out value))
        {
            return false;
        }
        while (true)
        {
            SkipWhitespace(s, ref i);
            if (i >= s.Length || (s[i] != '+' && s[i] != '-'))
            {
                return true;
            }
            var op = s[i++];
            if (!TryParseTerm(s, ref i, depth, out var rhs))
            {
                return false;
            }
            value = op == '+' ? value + rhs : value - rhs;
        }
    }

    private static bool TryParseTerm(string s, ref int i, int depth, out decimal value)
    {
        value = 0;
        if (!TryParseFactor(s, ref i, depth, out value))
        {
            return false;
        }
        while (true)
        {
            SkipWhitespace(s, ref i);
            if (i < s.Length && (s[i] == '*' || s[i] == '/'))
            {
                var op = s[i++];
                if (!TryParseFactor(s, ref i, depth, out var rhs))
                {
                    return false;
                }
                if (op == '/')
                {
                    if (rhs == 0)
                    {
                        return false;
                    }
                    value /= rhs;
                }
                else
                {
                    value *= rhs;
                }
            }
            else if (i < s.Length && s[i] == '(')
            {
                // Implicit multiplication, e.g. "5(5-1/5)".
                if (!TryParseFactor(s, ref i, depth, out var rhs))
                {
                    return false;
                }
                value *= rhs;
            }
            else
            {
                return true;
            }
        }
    }

    private static bool TryParseFactor(string s, ref int i, int depth, out decimal value)
    {
        value = 0;
        if (depth > MaxExpressionDepth)
        {
            return false;
        }
        SkipWhitespace(s, ref i);
        if (i >= s.Length)
        {
            return false;
        }

        if (s[i] == '+' || s[i] == '-')
        {
            var negate = s[i] == '-';
            i++;
            if (!TryParseFactor(s, ref i, depth + 1, out value))
            {
                return false;
            }
            if (negate)
            {
                value = -value;
            }
            return true;
        }

        if (s[i] == '(')
        {
            i++;
            if (!TryParseExpr(s, ref i, depth + 1, out value))
            {
                return false;
            }
            SkipWhitespace(s, ref i);
            if (i >= s.Length || s[i] != ')')
            {
                return false;
            }
            i++;
            return true;
        }

        var start = i;
        while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.'))
        {
            i++;
        }
        return i > start &&
               decimal.TryParse(s[start..i], NumberStyles.Number, CultureInfo.InvariantCulture, out value);
    }
}
