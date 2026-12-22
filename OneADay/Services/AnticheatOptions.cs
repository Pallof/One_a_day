using System.Globalization;
using Microsoft.Extensions.Options;

namespace OneADay.Services;

/// <summary>
/// Thresholds for 24 Blitz anticheat (OAD-33). The repo is public, so production thresholds belong
/// in private server settings (<c>Anticheat__*</c> Fly secrets or local user-secrets) rather than
/// appsettings.json. Safe defaults apply when no overrides are set.
/// </summary>
public sealed class AnticheatOptions
{
    public const string Section = "Anticheat";

    /// <summary>Master switch. When false, games are still recorded for calibration but no score is held.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Minimum Blitz score eligible to be held for review (scores under 1 never make the board).</summary>
    public int HoldScoreFloor { get; set; } = 1;

    /// <summary>Minimum solved hands in a game before overall speed checks trigger.</summary>
    public int MinSolvesForSpeedCheck { get; set; } = 8;

    /// <summary>Suspiciously fast median solve time (ms) across all solved hands.</summary>
    public int FastMedianSolveMs { get; set; } = 2500;

    /// <summary>Minimum Hard-tier solved hands before the hard-hand speed check triggers.</summary>
    public int MinHardSolvesForSpeedCheck { get; set; } = 3;

    /// <summary>Suspiciously fast median solve time (ms) on Hard-tier hands (1-2 routes or fractions).</summary>
    public int HardHandFastMedianMs { get; set; } = 3500;

    /// <summary>Minimum Easy solves and Hard/Deceptive-Impossible hands required for the timing-flatness check.</summary>
    public int MinEasyHandsForFlatness { get; set; } = 3;
    public int MinHardHandsForFlatness { get; set; } = 3;

    /// <summary>
    /// If (median hard/deceptive-impossible ms) / (median easy ms) is at or below this ratio AND
    /// median hard time is at or below <see cref="FlatnessHardCeilingMs"/>, flags robotic flat timing.
    /// </summary>
    public double FlatnessMaxRatio { get; set; } = 1.25;

    /// <summary>Upper ceiling (ms) on median hard time for the flatness check, so a slow player taking 15s on everything isn't flagged.</summary>
    public int FlatnessHardCeilingMs { get; set; } = 7000;

    /// <summary>Single-step oninput jumps (empty to full expression) in one game that trigger a hold.</summary>
    public int MinPasteJumpsToFlag { get; set; } = 3;

    /// <summary>Minimum non-space characters in a single empty-to-expression jump to count as a paste jump.</summary>
    public int MinPasteJumpChars { get; set; } = 7;

    /// <summary>Max ms after returning from a tab-leave (when at 0 passes) for a solve to count as suspicious.</summary>
    public int TabLeaveSolveWindowMs { get; set; } = 5000;

    /// <summary>Suspicious rapid post-tab-leave solves in one game that trigger a hold.</summary>
    public int MinTabLeaveSolvesToFlag { get; set; } = 2;

    /// <summary>Max ms for a zero-wrong-attempt correct call on a deceptive impossible hand to count as fast.</summary>
    public int MaxDeceptiveImpossibleFastMs { get; set; } = 3500;

    /// <summary>Number of fast deceptive-impossible calls in one game that trigger a hold.</summary>
    public int MinFastDeceptiveImpossiblesToFlag { get; set; } = 3;

    /// <summary>
    /// Also persist replay telemetry for clean (unheld) Blitz games scoring at or above this value
    /// so the author can study real human pacing in /admin alongside held games.
    /// </summary>
    public int RecordCleanScoresAtOrAbove { get; set; } = 15;

    /// <summary>Maximum number of games kept in twentyfour-blitz-games.json (held games are kept ahead of old clean ones).</summary>
    public int MaxRecordedGames { get; set; } = 500;

    public static void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AnticheatOptions>(configuration.GetSection(Section));
        services.AddSingleton<IValidateOptions<AnticheatOptions>, AnticheatOptionsCheck>();
        services.AddOptions<AnticheatOptions>().ValidateOnStart();
    }
}

/// <summary>Refuses nonsensical negative thresholds or NaN ratios at startup.</summary>
public sealed class AnticheatOptionsCheck : IValidateOptions<AnticheatOptions>
{
    public ValidateOptionsResult Validate(string? name, AnticheatOptions o)
    {
        var errors = new List<string>();
        void CheckInt(string setting, int value, int min)
        {
            if (value < min)
            {
                errors.Add(string.Format(CultureInfo.InvariantCulture,
                    "{0}:{1} is {2}, but must be at least {3}.", AnticheatOptions.Section, setting, value, min));
            }
        }

        CheckInt(nameof(o.HoldScoreFloor), o.HoldScoreFloor, 1);
        CheckInt(nameof(o.MinSolvesForSpeedCheck), o.MinSolvesForSpeedCheck, 1);
        CheckInt(nameof(o.FastMedianSolveMs), o.FastMedianSolveMs, 0);
        CheckInt(nameof(o.MinHardSolvesForSpeedCheck), o.MinHardSolvesForSpeedCheck, 1);
        CheckInt(nameof(o.HardHandFastMedianMs), o.HardHandFastMedianMs, 0);
        CheckInt(nameof(o.MinEasyHandsForFlatness), o.MinEasyHandsForFlatness, 1);
        CheckInt(nameof(o.MinHardHandsForFlatness), o.MinHardHandsForFlatness, 1);
        CheckInt(nameof(o.FlatnessHardCeilingMs), o.FlatnessHardCeilingMs, 0);
        CheckInt(nameof(o.MinPasteJumpsToFlag), o.MinPasteJumpsToFlag, 1);
        CheckInt(nameof(o.MinPasteJumpChars), o.MinPasteJumpChars, 1);
        CheckInt(nameof(o.TabLeaveSolveWindowMs), o.TabLeaveSolveWindowMs, 0);
        CheckInt(nameof(o.MinTabLeaveSolvesToFlag), o.MinTabLeaveSolvesToFlag, 1);
        CheckInt(nameof(o.MaxDeceptiveImpossibleFastMs), o.MaxDeceptiveImpossibleFastMs, 0);
        CheckInt(nameof(o.MinFastDeceptiveImpossiblesToFlag), o.MinFastDeceptiveImpossiblesToFlag, 1);
        CheckInt(nameof(o.RecordCleanScoresAtOrAbove), o.RecordCleanScoresAtOrAbove, 1);
        CheckInt(nameof(o.MaxRecordedGames), o.MaxRecordedGames, 10);

        if (double.IsNaN(o.FlatnessMaxRatio) || double.IsInfinity(o.FlatnessMaxRatio) || o.FlatnessMaxRatio <= 0)
        {
            errors.Add(string.Format(CultureInfo.InvariantCulture,
                "{0}:{1} is {2}, but must be a positive finite number.", AnticheatOptions.Section, nameof(o.FlatnessMaxRatio), o.FlatnessMaxRatio));
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
