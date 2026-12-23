using System.Globalization;
using OneADay.Services;

namespace OneADay.Models;

/// <summary>
/// Pure evaluation rules for 24 Blitz anticheat (OAD-33). Decides whether a finished Blitz score
/// should be shadow-held off the public board and produces readable evidence flags for /admin.
/// </summary>
public static class BlitzAnticheat
{
    private static readonly char[] OperatorChars = ['+', '-', '*', '/', '×', '÷', '−'];

    /// <summary>Grace window after dealing the next Blitz hand to ignore a stray keystroke carrying the prior answer.</summary>
    public const int PostSolveCarryoverGraceMs = 600;

    /// <summary>
    /// Detects a single-event oninput jump adding at least <paramref name="minNonSpaceChars"/>
    /// non-space characters to produce an arithmetic expression (for example, pasting from a solver
    /// site or script injection, including after a 1-character prefix). Ignores a stray post-solve
    /// keystroke that carries the prior hand's answer right after a deal.
    /// </summary>
    public static bool IsPasteJump(
        string? previous,
        string? current,
        int minNonSpaceChars = 7,
        string? justSubmittedAnswer = null,
        int msSinceDeal = int.MaxValue)
    {
        if (string.IsNullOrWhiteSpace(current))
        {
            return false;
        }

        // Known 1-RTT Blitz carryover: a stray key or Backspace right after solving sends the
        // previous hand's answer (or a 1-char prefix of it) into the newly cleared box before Blazor updates.
        var prior = justSubmittedAnswer?.Trim();
        var currTrimmed = current.TrimStart();
        if (msSinceDeal < PostSolveCarryoverGraceMs
            && !string.IsNullOrEmpty(prior)
            && (currTrimmed.StartsWith(prior, StringComparison.Ordinal)
                || prior.StartsWith(currTrimmed, StringComparison.Ordinal)))
        {
            return false;
        }

        var prevNonSpace = CountNonSpace(previous);
        var currNonSpace = 0;
        var digits = 0;
        var hasOperator = false;
        foreach (var c in current)
        {
            if (char.IsWhiteSpace(c))
            {
                continue;
            }
            currNonSpace++;
            if (char.IsDigit(c))
            {
                digits++;
            }
            else if (OperatorChars.Contains(c))
            {
                hasOperator = true;
            }
        }

        var added = currNonSpace - prevNonSpace;
        return added >= minNonSpaceChars && digits >= 2 && hasOperator;
    }

    private static int CountNonSpace(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }
        var count = 0;
        foreach (var c in text)
        {
            if (!char.IsWhiteSpace(c))
            {
                count++;
            }
        }
        return count;
    }

    /// <summary>
    /// Evaluates <paramref name="game"/> against <paramref name="options"/>.
    /// <para>A player in the author's cleared list (<paramref name="playerCleared"/>) bypasses speed,
    /// flatness, and deceptive-impossible pacing holds so verified strong humans are not repeatedly
    /// held. Hard signals (honeypot hits, paste jumps, rapid post-tab-leave solves) always hold.</para>
    /// </summary>
    public static BlitzEvaluation Evaluate(BlitzGameRecord game, AnticheatOptions options, bool playerCleared = false)
    {
        var honeypot = game.HoneypotHits > 0;
        var flags = new List<string>();
        var hardSignal = honeypot;

        if (honeypot)
        {
            flags.Add(string.Format(CultureInfo.InvariantCulture,
                "Honeypot hand played ({0} {1})", game.HoneypotHits, Wording.Plural(game.HoneypotHits, "hit")));
        }

        if (game.PasteJumps >= options.MinPasteJumpsToFlag)
        {
            hardSignal = true;
            flags.Add(string.Format(CultureInfo.InvariantCulture,
                "{0} single-step paste {1}", game.PasteJumps, Wording.Plural(game.PasteJumps, "jump")));
        }

        var hands = game.Hands ?? [];

        var solveTimes = hands
            .Where(h => h.Move == BlitzMove.Solved && h.DurationMs >= 0)
            .Select(h => (double)h.DurationMs)
            .ToList();

        if (solveTimes.Count >= options.MinSolvesForSpeedCheck)
        {
            var medianSolve = Median(solveTimes);
            if (medianSolve <= options.FastMedianSolveMs)
            {
                flags.Add(string.Format(CultureInfo.InvariantCulture,
                    "Fast overall median solve ({0:0.0}s across {1} solves)", medianSolve / 1000.0, solveTimes.Count));
            }
        }

        var hardSolveTimes = hands
            .Where(h => h.Move == BlitzMove.Solved && h.Difficulty == HandDifficulty.Hard && h.DurationMs >= 0)
            .Select(h => (double)h.DurationMs)
            .ToList();

        if (hardSolveTimes.Count >= options.MinHardSolvesForSpeedCheck)
        {
            var medianHard = Median(hardSolveTimes);
            if (medianHard <= options.HardHandFastMedianMs)
            {
                flags.Add(string.Format(CultureInfo.InvariantCulture,
                    "Fast hard-hand median ({0:0.0}s across {1} hard solves)", medianHard / 1000.0, hardSolveTimes.Count));
            }
        }

        var easyTimes = hands
            .Where(h => h.Move == BlitzMove.Solved && h.Difficulty == HandDifficulty.Easy && h.DurationMs >= 0)
            .Select(h => (double)h.DurationMs)
            .ToList();

        var hardOrDeceptiveTimes = hands
            .Where(h => h.DurationMs >= 0 && (
                (h.Move == BlitzMove.Solved && h.Difficulty == HandDifficulty.Hard) ||
                (h.Move == BlitzMove.CalledRight && h.Difficulty == HandDifficulty.DeceptiveImpossible)))
            .Select(h => (double)h.DurationMs)
            .ToList();

        if (easyTimes.Count >= options.MinEasyHandsForFlatness && hardOrDeceptiveTimes.Count >= options.MinHardHandsForFlatness)
        {
            var medianEasy = Median(easyTimes);
            var medianHard = Median(hardOrDeceptiveTimes);
            var ratio = medianHard / Math.Max(1.0, medianEasy);
            if (medianHard <= options.FlatnessHardCeilingMs && ratio <= options.FlatnessMaxRatio)
            {
                flags.Add(string.Format(CultureInfo.InvariantCulture,
                    "Flat timing across difficulty (easy {0:0.0}s vs hard {1:0.0}s, ratio {2:0.00})",
                    medianEasy / 1000.0, medianHard / 1000.0, ratio));
            }
        }

        var fastDeceptiveImpossibles = hands.Count(h =>
            h.Move == BlitzMove.CalledRight
            && h.Difficulty == HandDifficulty.DeceptiveImpossible
            && h.WrongAttempts == 0
            && h.DurationMs >= 0
            && h.DurationMs <= options.MaxDeceptiveImpossibleFastMs);

        if (fastDeceptiveImpossibles >= options.MinFastDeceptiveImpossiblesToFlag)
        {
            flags.Add(string.Format(CultureInfo.InvariantCulture,
                "{0} fast deceptive-impossible {1} with 0 wrong tries",
                fastDeceptiveImpossibles, Wording.Plural(fastDeceptiveImpossibles, "call")));
        }

        var fastPostTabSolves = hands.Count(h =>
            h.TabLeft
            && h.Move == BlitzMove.Solved
            && h.ReturnedToSolveMs is { } ms
            && ms >= 0
            && ms <= options.TabLeaveSolveWindowMs);

        if (fastPostTabSolves >= options.MinTabLeaveSolvesToFlag)
        {
            hardSignal = true;
            flags.Add(string.Format(CultureInfo.InvariantCulture,
                "{0} rapid {1} right after leaving the tab",
                fastPostTabSolves, Wording.Plural(fastPostTabSolves, "solve")));
        }

        if (!options.Enabled || game.Score < options.HoldScoreFloor)
        {
            return new BlitzEvaluation(Hold: false, HoneypotTriggered: honeypot, Flags: flags);
        }

        var hold = hardSignal || (!playerCleared && flags.Count > 0);
        return new BlitzEvaluation(hold, honeypot, flags);
    }

    /// <summary>Median of a non-empty list of values.</summary>
    public static double Median(IReadOnlyList<double> values)
    {
        if (values.Count == 0)
        {
            throw new ArgumentException("Values must not be empty.", nameof(values));
        }
        var sorted = values.OrderBy(v => v).ToArray();
        var mid = sorted.Length / 2;
        return sorted.Length % 2 == 1
            ? sorted[mid]
            : (sorted[mid - 1] + sorted[mid]) / 2.0;
    }
}
