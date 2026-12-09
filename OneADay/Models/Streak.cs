using System.Globalization;
using System.Numerics;

namespace OneADay.Models;

/// <summary>How one day looks in the week of marks beside a streak (PRD 12).</summary>
public enum DayMark
{
    /// <summary>No answer sent that day.</summary>
    Missed,

    /// <summary>At least one answer sent, not solved.</summary>
    Tried,

    /// <summary>Solved after a wrong answer that day.</summary>
    Solved,

    /// <summary>Solved by the day's first answer: the gold star (author's request, 2026-12-07).</summary>
    FirstTry,
}

/// <summary>
/// One browser's streak (PRD 12): days in a row it sent an answer to the daily challenge, right or
/// wrong, its best run, how many days it has played and solved, and which of the last week's days
/// it tried, which it solved and which it solved at the first try. Kept encrypted in the browser's own storage, never on the server,
/// so it needs no account, and clearing the browser loses it.
/// </summary>
/// <remarks>
/// <para>Every rule is a pure method of the record and the day, so the rules are tested without a
/// browser, the way <see cref="BrowserNote"/> is.</para>
///
/// <para>The week is three sets of bits, so the record stays small and compares by value: bit n
/// is the day n days before <see cref="LastPlayed"/>.</para>
///
/// <para>It remembers the days played only to count days in a row. It must never be used to lock
/// the answer box or skip the celebration: solving again is intended (author's decision,
/// 2026-09-16; PRD 01).</para>
/// </remarks>
public sealed record Streak
{
    /// <summary>Days the week of marks shows, ending on the puzzle's day.</summary>
    public const int WeekDays = 7;

    private const int WeekBits = (1 << WeekDays) - 1;

    /// <summary>The last Pacific day this browser sent an answer to that day's challenge.</summary>
    public DateOnly? LastPlayed { get; init; }

    /// <summary>Days in a row played, ending on <see cref="LastPlayed"/>.</summary>
    public int Current { get; init; }

    public int Longest { get; init; }

    /// <summary>Days with at least one answer sent.</summary>
    public int DaysPlayed { get; init; }

    /// <summary>Days whose challenge was solved. Not shown yet: kept for a share button (PRD 12).</summary>
    public int TotalSolved { get; init; }

    /// <summary>Which of the last week's days were played: bit n is n days before <see cref="LastPlayed"/>.</summary>
    public int PlayedWeek { get; init; }

    /// <summary>Which of them were solved, the same way.</summary>
    public int SolvedWeek { get; init; }

    /// <summary>Which of them were solved by the day's first answer, the same way.</summary>
    public int FirstTryWeek { get; init; }

    /// <summary>
    /// An answer to <paramref name="day"/>'s challenge was sent, right or wrong: any answer plays the
    /// day (author's decision, 2026-12-07). The day after the last one played adds one; any later
    /// day starts again at one, and the longest run stays. Once a day: more answers that day add no
    /// day, though the first right one marks the day solved. A day before the last one played, as
    /// from a page left open overnight and answered after another tab played the next day's,
    /// counts for its own day while the week still holds it (see <see cref="PlayLate"/>); older
    /// than the week, it counts nothing. A right answer that is the day's first marks it first try
    /// as well; this browser's record decides that, not the page's count of attempts, so reloading
    /// after a wrong answer doesn't earn one.
    /// </summary>
    public Streak Answer(DateOnly day, bool correct)
    {
        var firstAnswer = !Played(day);
        var next = Play(day);
        if (!correct || Bit(next.LastPlayed, day) is not { } bit || (next.SolvedWeek & bit) != 0)
        {
            return next;
        }
        return next with
        {
            SolvedWeek = next.SolvedWeek | bit,
            FirstTryWeek = firstAnswer ? next.FirstTryWeek | bit : next.FirstTryWeek,
            TotalSolved = next.TotalSolved + 1,
        };
    }

    private Streak Play(DateOnly day)
    {
        if (LastPlayed is { } last && last >= day)
        {
            return Bit(last, day) is { } bit && (PlayedWeek & bit) == 0 ? PlayLate(bit) : this;
        }

        var shift = LastPlayed is { } previous ? day.DayNumber - previous.DayNumber : WeekDays;
        var current = shift == 1 ? Current + 1 : 1;
        return this with
        {
            LastPlayed = day,
            Current = current,
            Longest = Math.Max(Longest, current),
            DaysPlayed = DaysPlayed + 1,
            PlayedWeek = shift >= WeekDays ? 1 : ((PlayedWeek << shift) | 1) & WeekBits,
            SolvedWeek = shift >= WeekDays ? 0 : (SolvedWeek << shift) & WeekBits,
            FirstTryWeek = shift >= WeekDays ? 0 : (FirstTryWeek << shift) & WeekBits,
        };
    }

    /// <summary>
    /// An earlier day of the week, answered late on a page left open while another tab played a
    /// later one. It counts for its own day (author's decision, 2026-12-07), so the order the tabs
    /// were answered in makes no difference, and it joins the run if it fills a gap in it. The week
    /// holds only seven days, so a run it joins is counted back as far as the week goes: fewer days
    /// than it may truly have, never more.
    /// </summary>
    private Streak PlayLate(int bit)
    {
        var played = PlayedWeek | bit;
        var current = BitOperations.TrailingZeroCount(~played);   // days in a row back from the last
        return this with
        {
            Current = current,
            Longest = Math.Max(Longest, LongestRun(played)),
            DaysPlayed = DaysPlayed + 1,
            PlayedWeek = played,
        };
    }

    /// <summary>The most days in a row among <paramref name="played"/>'s.</summary>
    private static int LongestRun(int played)
    {
        var (longest, run) = (0, 0);
        for (var n = 0; n < WeekDays; n++)
        {
            run = (played & (1 << n)) != 0 ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }
        return longest;
    }

    /// <summary>The bit for <paramref name="day"/> in the week ending <paramref name="last"/>; null outside it.</summary>
    private static int? Bit(DateOnly? last, DateOnly day) =>
        last is { } end && end.DayNumber - day.DayNumber is var back && back is >= 0 and < WeekDays
            ? 1 << back
            : null;

    /// <summary>The <see cref="WeekDays"/> days ending on <paramref name="day"/>, oldest first.</summary>
    public IReadOnlyList<(DateOnly Day, DayMark Mark)> Week(DateOnly day) =>
        Enumerable.Range(0, WeekDays)
            .Select(i => day.AddDays(i - (WeekDays - 1)))
            .Select(d => (d, MarkFor(d)))
            .ToList();

    private DayMark MarkFor(DateOnly day) => Bit(LastPlayed, day) switch
    {
        { } bit when (FirstTryWeek & bit) != 0 => DayMark.FirstTry,
        { } bit when (SolvedWeek & bit) != 0 => DayMark.Solved,
        { } bit when (PlayedWeek & bit) != 0 => DayMark.Tried,
        _ => DayMark.Missed,
    };

    /// <summary>Whether an answer to <paramref name="day"/> is in the week's record.</summary>
    public bool Played(DateOnly day) => MarkFor(day) != DayMark.Missed;

    /// <summary>Whether <paramref name="day"/> was solved by its first answer.</summary>
    public bool SolvedFirstTry(DateOnly day) => MarkFor(day) == DayMark.FirstTry;

    /// <summary>
    /// What the Correct dialog, and the block that stays, say after a solve. A first day gets a
    /// welcome rather than "1 day in a row", and a run that starts again is welcomed back, with no
    /// word about the day missed: a streak should never read as a duty (PRD 12).
    /// </summary>
    public string SolvedLine()
    {
        if (DaysPlayed <= 1)
        {
            return "Your first one solved! Come back tomorrow and that's a streak.";
        }
        if (Current <= 1)
        {
            return Longest > 1
                ? $"{WelcomeBack} Your best run is {Count(Longest)} days in a row."
                : $"{WelcomeBack} Come back tomorrow and that's a streak.";
        }
        return Current < Longest
            ? $"{Count(Current)} days in a row. Your best is {Count(Longest)}."
            : $"{Count(Current)} days in a row, your best yet!";
    }

    /// <summary>What shows under the answer box once an answer is sent and the puzzle isn't solved yet.</summary>
    public string KeptLine()
    {
        if (DaysPlayed <= 1)
        {
            return "That's day one. Come back tomorrow and that's a streak.";
        }
        return Current <= 1 ? WelcomeBack : $"Streak kept: {Count(Current)} days in a row.";
    }

    /// <summary>
    /// What a screen reader hears for the week of marks ending on <paramref name="day"/>. Days
    /// without an answer aren't counted out loud, as they aren't named on screen.
    /// </summary>
    public string WeekSummary(DateOnly day)
    {
        var week = Week(day);
        var counts = new[] { (DayMark.FirstTry, "solved first try"), (DayMark.Solved, "solved"), (DayMark.Tried, "tried") }
            .Select(k => (Count: week.Count(d => d.Mark == k.Item1), Word: k.Item2))
            .Where(k => k.Count > 0)
            .Select(k => $"{k.Count} {k.Word}");
        return $"Last {WeekDays} days: {string.Join(", ", counts)}.";
    }

    private string WelcomeBack => $"Welcome back! That's {Count(DaysPlayed)} days played.";

    private static string Count(int n) => n.ToString("N0", CultureInfo.InvariantCulture);
}
