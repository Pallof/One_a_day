using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.JSInterop;
using OneADay.Models;

namespace OneADay.Services;

/// <summary>Where a browser's <see cref="Streak"/> is kept.</summary>
public interface IStreakStorage
{
    /// <summary>The stored streak, or null when there's none.</summary>
    ValueTask<Streak?> ReadAsync();
    ValueTask WriteAsync(Streak streak);
}

/// <summary>
/// The streak in the browser's own storage, encrypted by this server, so nobody can give
/// themselves a longer one (PRD 12).
/// </summary>
/// <remarks>
/// A key of its own, not a field of the metrics note (PRD 16), though both live in the browser:
/// the streak is shown to the solver, and showing it mustn't hang on counting, nor the counting
/// rules change with the streak's.
/// </remarks>
public sealed class ProtectedStreakStorage(ProtectedLocalStorage storage) : IStreakStorage
{
    public const string Key = "oad-streak";

    /// <summary>An unreadable streak reads as none: a new solver, never an error.</summary>
    public ValueTask<Streak?> ReadAsync() => storage.ReadOrDefaultAsync<Streak>(Key);

    public ValueTask WriteAsync(Streak streak) => storage.SetAsync(Key, streak);
}

/// <summary>Counts a browser's answers to the daily challenge into its streak (PRD 12).</summary>
/// <remarks>
/// <para><b>Only a streak that's kept is shown.</b> It's read and saved at each answer, then
/// returned; if either fails the page shows no streak, rather than a count that won't be there
/// tomorrow.</para>
///
/// <para><b>A streak never breaks a page.</b> Any failure is logged and skipped, the same rule as
/// the metrics (PRD 16) and email (PRD 14).</para>
///
/// <para>Read afresh at each answer, not when the page opens, so an answer in another tab since
/// then is counted on, not over.</para>
/// </remarks>
public sealed class StreakKeeper(IStreakStorage storage, ILogger<StreakKeeper> log)
{
    /// <summary>
    /// Counts an answer to <paramref name="day"/>'s challenge, right or wrong. The streak as saved,
    /// or null when it couldn't be read or saved.
    /// </summary>
    public async Task<Streak?> AnsweredAsync(DateOnly day, bool correct)
    {
        try
        {
            var before = await storage.ReadAsync() ?? new Streak();
            var after = before.Answer(day, correct);
            if (after != before)
            {
                await storage.WriteAsync(after);
            }
            return after;
        }
        catch (Exception ex) when (ex is JSDisconnectedException or TaskCanceledException or InvalidOperationException)
        {
            // The browser went away mid-answer. There's no page left to show a streak on.
            log.LogDebug(ex, "Streak skipped.");
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Streak not kept; the visitor's page is unaffected.");
        }
        return null;
    }
}
