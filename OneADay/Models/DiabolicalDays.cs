namespace OneADay.Models;

/// <summary>
/// The days a <see cref="Difficulty.Diabolical"/> question runs (PRD 08): every other Saturday,
/// for the players who find the regular questions too easy (author's decision, 2026-12-15: "some
/// days, labelled Diabolical", every two weeks).
/// </summary>
/// <remarks>
/// A fixed day of the week, so a player can learn when to come back for one. Saturday because the
/// hardest puzzle of the week traditionally comes at the weekend, when there's time for it.
/// </remarks>
public static class DiabolicalDays
{
    /// <summary>The first Diabolical day. Every one after it is <see cref="EveryDays"/> later.</summary>
    public static readonly DateOnly First = new(2026, 12, 19);

    /// <summary>Two weeks between Diabolical days.</summary>
    public const int EveryDays = 14;

    /// <summary>Whether <paramref name="day"/> is a Diabolical day.</summary>
    public static bool Includes(DateOnly day) =>
        day >= First && (day.DayNumber - First.DayNumber) % EveryDays == 0;

    /// <summary>Whether <paramref name="teaser"/> is one of the questions kept for those days.</summary>
    public static bool IsFor(BrainTeaser teaser) => teaser.Difficulty == Difficulty.Diabolical;
}
