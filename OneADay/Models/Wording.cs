using System.Globalization;

namespace OneADay.Models;

/// <summary>
/// Small helpers for display text, so markup can stay readable.
/// </summary>
public static class Wording
{
    /// <summary>
    /// Picks singular or plural wording for a count.
    /// </summary>
    /// <remarks>
    /// This exists to keep pluralisation out of markup. Written inline, the idiom is
    /// <c>submission@(count == 1 ? "" : "s")</c> — which splits a word across a
    /// conditional and reads as neither the word nor the logic. Pass irregular plurals
    /// explicitly: <c>Plural(n, "mind has", "minds have")</c>.
    /// </remarks>
    public static string Plural(int count, string singular, string? plural = null)
    {
        if (count == 1)
        {
            return singular;
        }
        return plural ?? singular + "s";
    }

    /// <summary>
    /// A day as the site's pages write it: "Wednesday, December 16" (PRD 09). Today's challenge and
    /// yesterday's solution both use this, so a visitor never sees the same day written two ways
    /// (first-visitor review, 2026-12-16: yesterday's page said "Tuesday 15 December 2026"). In
    /// English whatever the server's language, like the rest of the site. No year, as no page needs
    /// one; a page that does would add it as "Wednesday, December 16, 2026".
    /// </summary>
    public static string Day(DateOnly day) => day.ToString("dddd, MMMM d", CultureInfo.InvariantCulture);
}
