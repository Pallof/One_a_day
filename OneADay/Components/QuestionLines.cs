namespace OneADay.Components;

/// <summary>
/// About how many lines a question takes in the laptop layout's left column, on today's
/// challenge and on yesterday's solution (PRD 09, "Fitting on one screen"). A long question's
/// picture gives up that much height so the page still fits the window; the CSS reads the
/// count from <c>--q-lines</c>. On today's challenge a visitor's credit under the question
/// counts too, its smaller lines counted as if full size.
/// </summary>
public static class QuestionLines
{
    /// <summary>
    /// Longer than this, today's question is set smaller (issue 70, fix 3). The question is the
    /// page's headline at 1.6rem, but the longest in the bank ran to 15 lines at that size, too
    /// tall for a laptop's window even with the smallest picture, and a wall of big type besides.
    /// In the bank of 2026-12-01 nothing falls between 303 and 394 characters, so this splits
    /// the bank cleanly: 28 questions at the big size, 7 smaller.
    /// </summary>
    public const int LongQuestion = 350;

    /// <summary>
    /// Characters a line on today's challenge, at the big size (1.6rem) and the smaller one
    /// (1.25rem). The left column is the same width on every laptop. Measured over the bank of
    /// 2026-12-01, dividing by 43 and 58 never undercounts; these leave room for a question with
    /// wider words than any yet.
    /// </summary>
    public const int CharsPerLineOnChallenge = 40;

    /// <inheritdoc cref="CharsPerLineOnChallenge"/>
    public const int CharsPerLineOnChallengeLong = 54;

    /// <summary>
    /// Yesterday's solution, where the question is 1.15rem in a card. Measured the same way, over
    /// the bank of 2026-10-23.
    /// </summary>
    public const int CharsPerLineOnYesterday = 50;

    /// <summary>Whether today's question is set at the smaller size.</summary>
    public static bool IsLong(string question) => question.Length > LongQuestion;

    /// <summary>Today's question and any credit under it, counted at the question's size.</summary>
    public static int OnChallenge(string question, string? credit)
    {
        var perLine = IsLong(question) ? CharsPerLineOnChallengeLong : CharsPerLineOnChallenge;
        return Of(question, perLine) + (credit is null ? 0 : Of(credit, perLine));
    }

    public static int OnYesterday(string question) => Of(question, CharsPerLineOnYesterday);

    private static int Of(string text, int charsPerLine) =>
        Math.Max(1, (int)Math.Ceiling(text.Length / (double)charsPerLine));
}
