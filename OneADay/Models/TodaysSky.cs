namespace OneADay.Models;

/// <summary>The weather drawn faintly round the site for a day (PRD 09).</summary>
public enum Sky
{
    Sunny,
    Cloudy,
    Showers,
    Rain,
    Snow,
}

/// <summary>
/// Today's sky: one weather a day, the same for every visitor, picked from the date by the season
/// (author's decision, 2026-12-08). Not each visitor's real weather, which would need their
/// location, by a browser prompt or a lookup of their address, and a weather service. Mostly rain
/// and snow in winter, mostly sun with the odd shower in summer, by the site's own Pacific day,
/// so the northern hemisphere's seasons.
/// </summary>
public static class TodaysSky
{
    /// <summary>
    /// For each month, the chance out of 100 of each sky, in the order of <see cref="Sky"/>:
    /// sunny, cloudy, showers, rain, snow.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<int>> Chances => MonthChances;

    private static readonly int[][] MonthChances =
    [
        [10, 20, 0, 35, 35],    // January
        [10, 20, 0, 35, 35],    // February
        [20, 25, 10, 30, 15],   // March
        [30, 25, 20, 25, 0],    // April
        [45, 20, 25, 10, 0],    // May
        [65, 15, 20, 0, 0],     // June
        [70, 10, 20, 0, 0],     // July
        [65, 15, 20, 0, 0],     // August
        [50, 20, 20, 10, 0],    // September
        [30, 30, 10, 30, 0],    // October
        [15, 30, 0, 40, 15],    // November
        [10, 20, 0, 35, 35],    // December
    ];

    /// <summary>The sky on <paramref name="day"/>, a Pacific day as the rest of the site keeps them.</summary>
    public static Sky For(DateOnly day)
    {
        var roll = Roll(day);
        var chances = MonthChances[day.Month - 1];
        for (var sky = 0; sky < chances.Length; sky++)
        {
            roll -= chances[sky];
            if (roll < 0)
            {
                return (Sky)sky;
            }
        }
        throw new InvalidOperationException($"The chances for month {day.Month} don't add up to 100.");
    }

    /// <summary>
    /// A number from 0 to 99 for the day, the same on every server and after every restart, which
    /// <see cref="string.GetHashCode()"/> isn't, so every visitor sees one sky all day. Mixed, so
    /// one day's sky says nothing about the next.
    /// </summary>
    private static int Roll(DateOnly day)
    {
        var x = unchecked((uint)day.DayNumber * 2654435761u);
        x ^= x >> 16;
        x = unchecked(x * 0x45D9F3Bu);
        x ^= x >> 16;
        return (int)(x % 100);
    }
}
