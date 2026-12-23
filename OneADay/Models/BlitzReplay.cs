using System.Text.Json.Serialization;
using OneADay.Services;

namespace OneADay.Models;

/// <summary>The author's ruling on a held Blitz score (OAD-33).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BlitzDecision>))]
public enum BlitzDecision
{
    /// <summary>Legitimate play: promote the held score onto the public Blitz board.</summary>
    Approved,

    /// <summary>Cheated play: keep off the public board permanently (still shown to the player alone).</summary>
    Rejected,
}

/// <summary>Per-hand telemetry recorded during a 24 Blitz game (OAD-33).</summary>
public sealed class BlitzHandRecord
{
    public int[] Hand { get; set; } = [];
    public HandDifficulty Difficulty { get; set; }
    public int RouteCount { get; set; }
    public bool RequiresFraction { get; set; }
    public BlitzMove Move { get; set; }
    public int DurationMs { get; set; }
    public bool ByCards { get; set; }
    public int WrongAttempts { get; set; }
    public int PasteJumps { get; set; }
    public bool TabLeft { get; set; }
    public int? ReturnedToSolveMs { get; set; }
    public string? Answer { get; set; }
}

/// <summary>
/// Full replay record of one completed 24 Blitz game (OAD-33), written only by the live server to
/// App_Data/twentyfour-blitz-games.json and pulled down read-only for /admin review.
/// </summary>
public sealed class BlitzGameRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public TwentyFourPlayer Player { get; set; } = new(Guid.Empty, 0);
    public int Score { get; set; }
    public int HandsPlayed { get; set; }
    public DateTime PlayedAtUtc { get; set; }
    public BlitzOutcome Outcome { get; set; }

    /// <summary>Whether the anticheat held this score off the public board pending review.</summary>
    public bool Held { get; set; }

    /// <summary>Whether an Approved decision has already promoted this score onto the public board.</summary>
    public bool Promoted { get; set; }

    /// <summary>Whether a Rejected decision has been applied to this score on the live server.</summary>
    public bool Rejected { get; set; }

    /// <summary>Number of times a submission matched the hidden decoy hand's numbers.</summary>
    public int HoneypotHits { get; set; }

    /// <summary>Total tab-leave events during the game.</summary>
    public int TabLeaves { get; set; }

    /// <summary>Tab-leaves that spent a pass and dealt a fresh hand.</summary>
    public int TabSwapPasses { get; set; }

    /// <summary>Total single-step oninput paste jumps across all hands in the game.</summary>
    public int PasteJumps { get; set; }

    /// <summary>Human-readable evidence flags raised by <see cref="BlitzAnticheat.Evaluate"/>.</summary>
    public List<string> Flags { get; set; } = [];

    /// <summary>Hand-by-hand timeline in play order.</summary>
    public List<BlitzHandRecord> Hands { get; set; } = [];
}

/// <summary>Result of evaluating a Blitz game against <see cref="AnticheatOptions"/>.</summary>
public sealed record BlitzEvaluation(bool Hold, bool HoneypotTriggered, IReadOnlyList<string> Flags);
