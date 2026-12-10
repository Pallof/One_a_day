using System.Globalization;

namespace OneADay.Models;

/// <summary>
/// What the "Challenge a friend" buttons send (OAD-42): after the Challenge of the day (PRD 12) and
/// after a game of 24 Blitz (PRD 07). All of it is fixed wording or a score, so nothing from the
/// bank can get into it: never the question, the answer, a guess, a hint or a solution.
/// </summary>
public static class FriendChallenge
{
    /// <summary>After a solve (author's decision, 2026-12-09: the attempts only when it was one).</summary>
    public const string Solved = "I solved today's Stumpty challenge. Can you?";

    /// <summary>After a solve at the first answer.</summary>
    public const string SolvedFirstTry = "I solved today's Stumpty challenge on my first try. Can you?";

    /// <summary>After a wrong answer, for someone still trying: the softer one.</summary>
    public const string Stumped = "Today's Stumpty challenge has me stumped. Can you solve it?";

    /// <summary>
    /// Where the daily one sends a friend: the home page, site-relative. Never a page per day,
    /// which would bring back the archive PRD 04 took away (author's decision, 2026-12-09). A
    /// friend who opens it tomorrow gets tomorrow's challenge.
    /// </summary>
    public const string DailyPath = "";

    /// <summary>The highest score a Blitz link can carry. Far above any real game's: five minutes is 300 seconds.</summary>
    public const int HighestScoreToBeat = 999;

    /// <summary>The query key on a Blitz link that carries the score to beat.</summary>
    public const string ScoreToBeatKey = "beat";

    /// <summary>The daily line: <see cref="SolvedFirstTry"/> when it was, <see cref="Solved"/> otherwise.</summary>
    public static string SolvedLine(bool firstTry) => firstTry ? SolvedFirstTry : Solved;

    /// <summary>After a Blitz game of 1 or more.</summary>
    public static string Blitz(int score) =>
        $"I scored {score.ToString(CultureInfo.InvariantCulture)} in 24 Blitz. Can you beat it?";

    /// <summary>
    /// Where a Blitz challenge sends a friend, site-relative: the Blitz page, carrying the score so
    /// they see it before Go.
    /// </summary>
    public static string BlitzPath(int score) =>
        $"twentyfour/blitz?{ScoreToBeatKey}={score.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>Whether a Blitz game's score is one to challenge a friend with: 1 or more, as for the board.</summary>
    public static bool CanChallengeWith(int score) => score is >= 1 and <= HighestScoreToBeat;

    /// <summary>
    /// The score to beat from a link, or null. Anyone can edit a link, so only plain digits from 1
    /// to <see cref="HighestScoreToBeat"/> count; anything else is ignored, and the page is the
    /// plain Blitz page. It's only ever shown and compared with, never put on the board.
    /// NumberStyles.None takes only the digits 0 to 9: no sign, space, point or other script's digits.
    /// </summary>
    public static int? ScoreToBeat(string? fromLink) =>
        int.TryParse(fromLink, NumberStyles.None, CultureInfo.InvariantCulture, out var score)
        && score is >= 1 and <= HighestScoreToBeat
            ? score
            : null;

    /// <summary>
    /// The link preview's title for a Blitz link (PRD 09): what a chat app shows under the message,
    /// and all iMessage shows besides the picture, so the score to beat is in it.
    /// </summary>
    public static string BlitzCardTitle(int? toBeat) => toBeat is { } score
        ? $"Can you beat {score.ToString(CultureInfo.InvariantCulture)} in 24 Blitz?"
        : "Can you beat the clock in 24 Blitz?";

    /// <summary>The link preview's description for a Blitz link: short enough for WhatsApp's two lines.</summary>
    public const string BlitzCardDescription = "Make 24 from as many hands as you can in five minutes.";

    /// <summary>How a friend's game went against the score they were sent.</summary>
    public static string Verdict(int score, int toBeat)
    {
        var target = toBeat.ToString(CultureInfo.InvariantCulture);
        return score > toBeat ? $"You beat your friend's {target}!"
            : score == toBeat ? $"You tied your friend's {target}."
            : $"Your friend's {target} still stands.";
    }
}
