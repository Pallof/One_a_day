using OneADay.Models;

namespace OneADay.Services;

/// <summary>
/// A reading of the closeness meter (PRD 02): the band a wrong number fell in; that the number
/// itself is right, though the answer was graded wrong; or none when the visitor has had
/// today's readings on the question.
/// </summary>
public sealed record ClosenessReading(ClosenessBand? Band, bool IsRightNumber = false)
{
    /// <summary>Today's readings on this question are spent; the answer is still checked.</summary>
    public static readonly ClosenessReading UsedUp = new((ClosenessBand?)null);

    /// <summary>The number typed is the answer's: "about 533" for 533, graded wrong for its other words.</summary>
    public static readonly ClosenessReading RightNumber = new(null, IsRightNumber: true);

    public bool IsUsedUp => Band is null && !IsRightNumber;
}

/// <summary>
/// How close a wrong answer came (PRD 02), within each visitor address's
/// <see cref="Closeness.ReadingsPerDay"/> readings a question a day. Held in memory, like Jev's
/// daily caps: a page refresh keeps the count, a restart clears it.
/// </summary>
public sealed class ClosenessMeter(ILogger<ClosenessMeter> log, ClosenessReadings readings)
{
    private readonly object _lock = new();
    private DateOnly _warnedFullOn;

    public ClosenessMeter(ILogger<ClosenessMeter> log) : this(log, new ClosenessReadings())
    {
    }

    /// <summary>
    /// The reading for a wrong <paramref name="submission"/>, or null for no meter at all: the
    /// question doesn't show one, the submission doesn't name exactly one number, or too many
    /// visitors have taken readings today. Call it only for an answer already graded wrong.
    /// </summary>
    /// <param name="visitor">From <see cref="VisitorAddress.Key"/>; null when unknown.</param>
    public ClosenessReading? Read(BrainTeaser teaser, string submission, string? visitor)
    {
        if (teaser.ClosenessAnswer() is not { } answer || teaser.NumberForMeter(submission) is not { } guess)
        {
            return null;
        }

        // Free: they already have it, and "Close" would send them away from the answer.
        if (teaser.IsAcceptedNumber(guess))
        {
            return ClosenessReading.RightNumber;
        }

        lock (_lock)
        {
            var today = AppTime.Today;
            switch (readings.Take(visitor, teaser.Id, guess, today))
            {
                case ReadingAllowance.UsedUp:
                    return ClosenessReading.UsedUp;
                case ReadingAllowance.Unavailable:
                    if (_warnedFullOn != today)
                    {
                        // Not which address or number: the log is no place for either.
                        _warnedFullOn = today;
                        log.LogWarning("The closeness meter is tracking {Max} visitors today, its limit. New " +
                                       "visitors get no meter until midnight Pacific.", ClosenessReadings.MaxVisitorsPerDay);
                    }
                    return null;
            }
        }
        return new ClosenessReading(Closeness.Band(answer, guess));
    }
}
