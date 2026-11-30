namespace OneADay.Models;

/// <summary>How near a wrong number came, in the closeness meter's three steps (PRD 02).</summary>
public enum ClosenessBand
{
    Cold,
    Warm,
    Close,
}

/// <summary>
/// The closeness meter's rules (PRD 02; author's decisions, 2026-11-26). A wrong number on a
/// question whose answer is a single number gets a band, never the distance and never higher or
/// lower, so it says how near without saying which way.
/// </summary>
public static class Closeness
{
    /// <summary>
    /// The smallest answer that gets a meter. Below it there are so few candidates that "Close"
    /// would light up for nearly any guess, and guessing is quick anyway.
    /// </summary>
    public const decimal SmallestAnswer = 10;

    /// <summary>
    /// Distance is measured against the answer, or against this when the answer is smaller, so a
    /// small answer never gets a pinpoint reading: for 16, Close is anything from 11 to 21.
    /// </summary>
    public const decimal SmallestScale = 50;

    /// <summary>Within this share of the scale is Close: for 200, anything from 180 to 220.</summary>
    public const decimal CloseShare = 0.10m;

    /// <summary>Within this share is Warm; anything further is Cold.</summary>
    public const decimal WarmShare = 0.30m;

    /// <summary>
    /// Readings each visitor address gets on a question in a Pacific day. Bands have edges that
    /// depend on the answer, so each reading near an edge is a yes or no, and enough of them
    /// pin the answer down. With five, a guesser who knew the rules could narrow an answer
    /// under 50 to one or two numbers, and one under 1,000 to about 40; with two, to about 9
    /// and 280 (cold review of 2026-11-27; author's decision, two). The same number again costs
    /// nothing, and the second reading can still say warmer or colder.
    /// </summary>
    public const int ReadingsPerDay = 2;

    /// <summary>The band <paramref name="guess"/> falls in, for an answer of <paramref name="answer"/>.</summary>
    public static ClosenessBand Band(decimal answer, decimal guess)
    {
        var scale = Math.Max(Math.Abs(answer), SmallestScale);
        decimal distance;
        try
        {
            distance = Math.Abs(guess - answer);
        }
        catch (OverflowException)
        {
            // Two numbers near the largest a decimal holds, on opposite sides of zero: far apart.
            return ClosenessBand.Cold;
        }

        if (distance <= CloseShare * scale)
        {
            return ClosenessBand.Close;
        }
        return distance <= WarmShare * scale ? ClosenessBand.Warm : ClosenessBand.Cold;
    }
}

/// <summary>What <see cref="ClosenessReadings.Take"/> decided.</summary>
public enum ReadingAllowance
{
    /// <summary>A reading: a new number with room left, or a number already read today.</summary>
    Granted,

    /// <summary>This visitor has had today's readings on this question.</summary>
    UsedUp,

    /// <summary>Too many visitors tracked today to take on another; no meter for them.</summary>
    Unavailable,
}

/// <summary>
/// Each visitor address's readings of the closeness meter, per question, per Pacific day.
///
/// <para>Not locked: the caller holds the lock. The day is passed in, as for
/// <see cref="DailyAddressAllowance"/>, so tests don't wait for midnight. Kept in memory, so a
/// page refresh keeps the count and a restart clears it. Addresses come from
/// <see cref="VisitorAddress.Key"/>, and every unknown one shares a single allowance, for the
/// reason <see cref="DailyAddressAllowance"/> gives.</para>
///
/// <para>Only visitors who took a reading are tracked, and at most <paramref name="maxVisitors"/>
/// of them a day, so a flood of addresses can't fill the server's memory.</para>
/// </summary>
public sealed class ClosenessReadings(int maxVisitors = ClosenessReadings.MaxVisitorsPerDay)
{
    /// <summary>
    /// Far more visitors than the site sees in a day, at a few hundred bytes each: a few
    /// megabytes at most, on a machine with 512 MB.
    /// </summary>
    public const int MaxVisitorsPerDay = 20_000;

    private readonly Dictionary<(string Visitor, Guid Teaser), HashSet<decimal>> _read = [];

    /// <summary>The visitors tracked today, whatever questions they read: the limit counts people, not pairs.</summary>
    private readonly HashSet<string> _visitors = [];
    private DateOnly _day;

    /// <summary>Spends one of the visitor's readings on <paramref name="guess"/>, unless it was read already.</summary>
    public ReadingAllowance Take(string? visitor, Guid teaser, decimal guess, DateOnly today)
    {
        Roll(today);
        var who = VisitorAddress.OrUnknown(visitor);
        var key = (who, teaser);
        var number = Arithmetic.Round(guess);

        if (_read.TryGetValue(key, out var numbers))
        {
            if (numbers.Contains(number))
            {
                return ReadingAllowance.Granted;
            }
            if (numbers.Count >= Closeness.ReadingsPerDay)
            {
                return ReadingAllowance.UsedUp;
            }
            numbers.Add(number);
            return ReadingAllowance.Granted;
        }

        if (!_visitors.Contains(who) && _visitors.Count >= maxVisitors)
        {
            return ReadingAllowance.Unavailable;
        }
        _visitors.Add(who);
        _read[key] = [number];
        return ReadingAllowance.Granted;
    }

    /// <summary>Forward only, for the reason <see cref="DailySendBudget"/> gives.</summary>
    private void Roll(DateOnly today)
    {
        if (today > _day)
        {
            _day = today;
            _read.Clear();
            _visitors.Clear();
        }
    }
}
