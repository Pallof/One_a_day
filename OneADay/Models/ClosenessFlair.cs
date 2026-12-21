namespace OneADay.Models;

/// <summary>
/// Playful rotating copy for the closeness flair (PRD 02; OAD47). Each band and direction draws
/// from a small pool so returning solvers see variety while still telling Cold, Warm and Close
/// apart at a glance without relying on colour alone.
/// </summary>
public static class ClosenessFlair
{
    public static IReadOnlyList<string> ColdLines { get; } =
    [
        "Mamma mia bruh, that's way too far off.",
        "Nah, ice cold. Not even in the same zip code.",
        "Way off, fam. You're on a whole other planet.",
        "Oof, freezing. That guess ain't it.",
    ];

    public static IReadOnlyList<string> StillColdLines { get; } =
    [
        "Still ice cold, bruh. Not even close.",
        "You are in the wrong zip code, my friend.",
    ];

    public static IReadOnlyList<string> WarmLines { get; } =
    [
        "Warm! In the neighborhood, just the wrong door.",
        "Lowkey warm, but still a bit off.",
    ];

    public static IReadOnlyList<string> StillWarmLines { get; } =
    [
        "Still warm.",
    ];

    public static IReadOnlyList<string> CloseLines { get; } =
    [
        "Insane aura on that attempt.",
        "Actually wild how close that is. One tiny nudge!",
        "Oh, you're locked in! Right on the doorstep.",
    ];

    public static IReadOnlyList<string> StillCloseLines { get; } =
    [
        "Still red hot!",
    ];

    public static IReadOnlyList<string> WarmerLines { get; } =
    [
        "Hol up, let em cook!",
        "Big W! Getting warmer.",
        "We're so back! Moving closer.",
        "Ooh, hotter! Right direction.",
    ];

    public static IReadOnlyList<string> ColderLines { get; } =
    [
        "Lordy lordy, you're heading the wrong direction.",
        "Fumbled the bag! Heading the wrong way.",
        "Minus aura. Drifting further off.",
        "Oof! That's way colder.",
    ];

    /// <summary>The pool of lines for <paramref name="band"/>, with "Still..." wording when <paramref name="again"/> is true.</summary>
    public static IReadOnlyList<string> LinesFor(ClosenessBand band, bool again) => (band, again) switch
    {
        (ClosenessBand.Close, false) => CloseLines,
        (ClosenessBand.Close, true) => StillCloseLines,
        (ClosenessBand.Warm, false) => WarmLines,
        (ClosenessBand.Warm, true) => StillWarmLines,
        (_, false) => ColdLines,
        (_, true) => StillColdLines,
    };

    /// <summary>The pool of direction lines for moving closer (<paramref name="warmer"/> true) or further off.</summary>
    public static IReadOnlyList<string> DirectionLines(bool warmer) => warmer ? WarmerLines : ColderLines;

    /// <summary>Picks a band line, avoiding <paramref name="avoid"/> so consecutive readings on the same page don't repeat.</summary>
    public static string BandLine(ClosenessBand band, bool again, Random random, string? avoid = null) =>
        Pick(LinesFor(band, again), random, avoid);

    /// <summary>
    /// Picks a warmer or colder subline only when the band changed from <paramref name="previous"/> to
    /// <paramref name="current"/>; returns null on a first reading or when the band stayed the same.
    /// </summary>
    public static string? DirectionLine(ClosenessBand? previous, ClosenessBand current, Random random, string? avoid = null) =>
        previous is { } last && last != current
            ? Pick(DirectionLines(warmer: current > last), random, avoid)
            : null;

    private static string Pick(IReadOnlyList<string> pool, Random random, string? avoid)
    {
        if (pool.Count == 1)
        {
            return pool[0];
        }

        var skip = -1;
        if (avoid is not null)
        {
            for (var i = 0; i < pool.Count; i++)
            {
                if (pool[i] == avoid)
                {
                    skip = i;
                    break;
                }
            }
        }

        if (skip < 0)
        {
            return pool[random.Next(pool.Count)];
        }

        var pick = random.Next(pool.Count - 1);
        return pool[pick >= skip ? pick + 1 : pick];
    }
}
