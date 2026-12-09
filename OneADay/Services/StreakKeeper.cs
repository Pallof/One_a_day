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
/// The streak in the browser's own storage, encrypted by this server, so it can't be edited into a
/// longer one (PRD 12).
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

/// <summary>
/// An answer counted into a browser's streak: the streak as saved, and whether this answer won the
/// day its gold star. The "First try!" badge and the star's pop are for that answer alone, not for
/// solving again later the same day (cold review, 2026-12-08).
/// </summary>
public sealed record AnswerCounted(Streak Streak, bool WonFirstTry);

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
public sealed class StreakKeeper(IStreakStorage storage, TimeProvider clock, ILogger<StreakKeeper> log)
{
    /// <summary>
    /// How long reading and saving may take, together, before the answer goes on without a streak.
    /// A browser whose connection dropped mid-call may never reply, and the answer button says
    /// "Checking" until this gives up (cold review, 2026-12-08).
    /// </summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Counts an answer to <paramref name="day"/>'s challenge, right or wrong. Null when the streak
    /// couldn't be read or saved in time, or the day is too old for the week to hold.
    /// </summary>
    public async Task<AnswerCounted?> AnsweredAsync(DateOnly day, bool correct)
    {
        try
        {
            using var giveUp = new CancellationTokenSource(Patience, clock);
            var before = await storage.ReadAsync().AsTask().WaitAsync(giveUp.Token) ?? new Streak();
            var after = before.Answer(day, correct);
            if (!after.Played(day))
            {
                // A page older than the week, answered after a later day was played: there's no
                // day left in the week to count it on, and any line about the streak would be wrong.
                log.LogDebug("Streak skipped: {Day} is older than the week.", day);
                return null;
            }
            if (after != before)
            {
                await storage.WriteAsync(after).AsTask().WaitAsync(giveUp.Token);
            }
            return new(after, after.SolvedFirstTry(day) && !before.SolvedFirstTry(day));
        }
        catch (Exception ex) when (ex is JSDisconnectedException or OperationCanceledException or InvalidOperationException)
        {
            // The browser went away mid-answer, or stopped replying. There's no page left to show
            // a streak on, or none worth holding the answer up for.
            log.LogDebug(ex, "Streak skipped.");
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Streak not kept; the visitor's page is unaffected.");
        }
        return null;
    }
}
