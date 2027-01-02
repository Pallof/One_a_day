using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OneADay.Models;

namespace OneADay.Services;

/// <summary>
/// The Twenty Four scoreboards and their players (PRD 07): the ten longest runs this week
/// (App_Data/twentyfour-board.json), 24 Blitz's ten best scores this week and of all time beside
/// them (twentyfour-blitz-board.json), one row per player on each, and the players' numbers.
/// </summary>
/// <remarks>
/// <para>Written by the live site as visitors play, and read only there. Each row holds a
/// player's random id, their number, the animal they chose if they have, and their name
/// (<see cref="TwentyFourPlayer"/>), and their run or score; nothing about who they are.</para>
///
/// <para><b>Numbers</b> are given out here, in order, from twentyfour-players.txt, which holds the
/// last one given. A player is the same on both boards, under the same name. No number is given
/// twice: one that can't be saved isn't given at all.</para>
/// </remarks>
public sealed class TwentyFourBoard
{
    public const string FileName = "twentyfour-board.json";
    public const string BlitzFileName = "twentyfour-blitz-board.json";
    public const string NumbersFileName = "twentyfour-players.txt";

    private readonly string _numbersPath;
    private readonly object _lock = new();
    private readonly ILogger<TwentyFourBoard> _log;
    private readonly Func<DateTime> _utcNow;
    private readonly Scoreboard _runs;
    private readonly BlitzReviewStore _reviews;
    private readonly BlitzDecisionStore _decisions;
    private readonly AnticheatOptions _anticheat;

    /// <summary>The last player number given out.</summary>
    private int _lastNumber;

    [ActivatorUtilitiesConstructor]
    public TwentyFourBoard(
        IWebHostEnvironment env,
        ILogger<TwentyFourBoard> log,
        BlitzReviewStore reviews,
        BlitzDecisionStore decisions,
        IOptions<AnticheatOptions> anticheat,
        TimeProvider clock)
        : this(
            env,
            log,
            () => clock.GetUtcNow().UtcDateTime,
            reviews,
            decisions,
            anticheat.Value,
            applyDecisions: !AdminAccess.IsAvailable(env))
    {
    }

    public TwentyFourBoard(
        IWebHostEnvironment env,
        ILogger<TwentyFourBoard> log,
        Func<DateTime>? utcNow = null,
        BlitzReviewStore? reviews = null,
        BlitzDecisionStore? decisions = null,
        AnticheatOptions? anticheat = null,
        bool applyDecisions = true)
    {
        _log = log;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
        _anticheat = anticheat ?? new AnticheatOptions();
        var dataDir = Path.Combine(env.ContentRootPath, "App_Data");
        Directory.CreateDirectory(dataDir);
        _numbersPath = Path.Combine(dataDir, NumbersFileName);
        // Normal 24 runs have no timer, so the normal board is weekly only (resets Monday 12:00 AM Pacific).
        _runs = new Scoreboard(Path.Combine(dataDir, FileName), log, _utcNow, keepAllTime: false);
        Blitz = new Scoreboard(Path.Combine(dataDir, BlitzFileName), log, _utcNow, keepAllTime: true);
        _reviews = reviews ?? new BlitzReviewStore(env, NullLogger<BlitzReviewStore>.Instance, Options.Create(_anticheat), _utcNow);
        _decisions = decisions ?? new BlitzDecisionStore(env, NullLogger<BlitzDecisionStore>.Instance);
        _lastNumber = LoadLastNumber();

        // Only reconcile decisions on the live server (not on the author's Mac in Development, where
        // /admin edits twentyfour-blitz-decisions.json while reading pulled twentyfour-blitz-games.json;
        // PRD 10 one-writer-per-file).
        if (applyDecisions)
        {
            _reviews.ApplyDecisions(
                _decisions,
                promoteToBoard: entry => Blitz.Record(Known(entry.Player), entry.Run, entry.ReachedAtUtc),
                removeFromBoard: (playerId, run, at) => Blitz.Remove(playerId, run, at));
        }
    }

    /// <summary>
    /// 24 Blitz's board: each player's best score in a five-minute game, kept apart from the runs
    /// (issue 84). A score goes on when its game ends, through <see cref="RecordBlitz"/> or
    /// <see cref="RecordBlitzGame"/>.
    /// </summary>
    public Scoreboard Blitz { get; }

    /// <summary>The anticheat settings in force for 24 Blitz.</summary>
    public AnticheatOptions Anticheat => _anticheat;

    /// <summary>The board's authoritative UTC clock.</summary>
    internal DateTime NowUtc => _utcNow();

    /// <summary>Evaluates a Blitz replay without persisting it (e.g. while waiting for a new player's browser save).</summary>
    public BlitzEvaluation PreviewBlitzEvaluation(Guid? playerId, BlitzGameRecord game)
    {
        var cleared = playerId is { } id && _decisions.IsPlayerCleared(id);
        return BlitzAnticheat.Evaluate(game, _anticheat, playerCleared: cleared);
    }

    /// <summary>This week's ten longest runs (resets Monday 12:00 AM Pacific), longest first.</summary>
    public IReadOnlyList<BoardEntry> ThisWeek => _runs.ThisWeek;

    /// <summary>Always empty for normal 24 (weekly only); kept for compatibility.</summary>
    public IReadOnlyList<BoardEntry> AllTime => _runs.AllTime;

    /// <summary>
    /// The player's run has reached this length. Goes on this week's list if it earns a place, under
    /// the animal they chose (<see cref="Known"/>), and saves only when it changed.
    /// </summary>
    public void Record(TwentyFourPlayer player, int run) => _runs.Record(Known(player), run);

    /// <summary>A Blitz game has ended on this score: onto Blitz's public board directly.</summary>
    public void RecordBlitz(TwentyFourPlayer player, int score) => Blitz.Record(Known(player), score);

    /// <summary>
    /// Evaluates a finished Blitz game's replay against <see cref="AnticheatOptions"/> (OAD-33).
    /// Suspicious scores are shadow-held in <see cref="BlitzReviewStore"/> (visible only to the
    /// player themselves) rather than placed on the public board; clean scores go straight onto the
    /// public board, with high clean scores also saved for calibration.
    /// </summary>
    public BlitzEvaluation RecordBlitzGame(TwentyFourPlayer player, BlitzGameRecord game)
    {
        var known = Known(player);
        game.Player = known;
        if (game.PlayedAtUtc == default)
        {
            game.PlayedAtUtc = _utcNow();
        }

        var cleared = _decisions.IsPlayerCleared(known.Id);
        var eval = BlitzAnticheat.Evaluate(game, _anticheat, playerCleared: cleared);
        game.Held = eval.Hold;
        game.Flags = [.. eval.Flags];

        if (eval.Hold)
        {
            _reviews.Add(game);
            return eval;
        }

        if (game.Score >= 1)
        {
            Blitz.Record(known, game.Score, game.PlayedAtUtc);
        }

        if (game.Score >= 1 && (game.Score >= _anticheat.RecordCleanScoresAtOrAbove || eval.Flags.Count > 0))
        {
            _reviews.Add(game);
        }

        return eval;
    }

    /// <summary>
    /// This week's Blitz board as <paramref name="viewerId"/> sees it: the public board, plus any
    /// shadow-held score of their own so a held player sees their score as normal (OAD-33).
    /// Resets every Monday at 12:00 AM Pacific.
    /// </summary>
    public IReadOnlyList<BoardEntry> BlitzThisWeekFor(Guid? viewerId)
    {
        var publicRows = Blitz.ThisWeek;
        if (viewerId is not { } id)
        {
            return publicRows;
        }
        var weekStart = AppTime.PacificWeekStart(_utcNow());
        var (bestThisWeek, _) = _reviews.HeldEntriesFor(id, weekStart);
        return bestThisWeek is null ? publicRows : WithShadow(publicRows, bestThisWeek);
    }

    /// <summary>
    /// All-time Blitz board as <paramref name="viewerId"/> sees it: the public board, plus any
    /// shadow-held score of their own (OAD-33).
    /// </summary>
    public IReadOnlyList<BoardEntry> BlitzAllTimeFor(Guid? viewerId)
    {
        var publicRows = Blitz.AllTime;
        if (viewerId is not { } id)
        {
            return publicRows;
        }
        var weekStart = AppTime.PacificWeekStart(_utcNow());
        var (_, bestAllTime) = _reviews.HeldEntriesFor(id, weekStart);
        return bestAllTime is null ? publicRows : WithShadow(publicRows, bestAllTime);
    }

    /// <summary>
    /// Merges a viewer's own shadow-held entry into a copy of <paramref name="publicRows"/>, preferring
    /// an earlier timestamp when the held score equals a later public score by the same player.
    /// </summary>
    private static IReadOnlyList<BoardEntry> WithShadow(IReadOnlyList<BoardEntry> publicRows, BoardEntry held)
    {
        if (held.Run < 1)
        {
            return publicRows;
        }
        var existing = publicRows.FirstOrDefault(e => e.Player.Id == held.Player.Id);
        if (existing is not null
            && (existing.Run > held.Run || (existing.Run == held.Run && existing.ReachedAtUtc <= held.ReachedAtUtc)))
        {
            return publicRows;
        }
        return publicRows
            .Where(e => e.Player.Id != held.Player.Id)
            .Append(held)
            .OrderByDescending(e => e.Run)
            .ThenBy(e => e.ReachedAtUtc)
            .Take(RunBoard.Size)
            .ToList();
    }

    // ---- choosing an animal (author's decision, 2026-12-11: one choice each) ----------

    private readonly object _choosing = new();

    /// <summary>
    /// The animal each player chose since the site started, kept once their browser has. A page
    /// open since then still holds them as they were, and a restart closes every page, so memory
    /// is enough; after a restart the boards' rows remember it.
    /// </summary>
    private readonly Dictionary<Guid, string> _chosen = [];

    /// <summary>Players choosing now, while their browser saves it: one choice at a time each.</summary>
    private readonly HashSet<Guid> _pending = [];

    /// <summary>
    /// The player as the boards know them. The animal they chose wins when the site or either
    /// board knows it, over what the page or the browser holds: a page open since the choice, or a
    /// copy of their player kept from before, mustn't choose again or put an old name back.
    /// Otherwise the player as given.
    /// </summary>
    public TwentyFourPlayer Known(TwentyFourPlayer player)
    {
        string? animal;
        lock (_choosing)
        {
            animal = _chosen.GetValueOrDefault(player.Id);
        }
        animal ??= _runs.ChosenAnimal(player.Id) ?? Blitz.ChosenAnimal(player.Id) ?? _reviews.ChosenAnimal(player.Id);
        return animal is null || animal == player.Animal ? player : player with { Animal = animal };
    }

    /// <summary>
    /// The player under the animal they've chosen, or null when they can't have it: it isn't on
    /// the list, they've chosen before, or they're choosing already, in another tab, say. Holds
    /// their one choice until <see cref="Rename"/> (the browser kept it) or <see cref="Abandon"/>
    /// (it didn't).
    /// </summary>
    public TwentyFourPlayer? Choose(TwentyFourPlayer player, string? animal)
    {
        if (!PlayerName.IsAnimal(animal) || Known(player).HasChosen)
        {
            return null;
        }
        lock (_choosing)
        {
            return !_chosen.ContainsKey(player.Id) && _pending.Add(player.Id) ? player with { Animal = animal } : null;
        }
    }

    /// <summary>The browser didn't keep the choice: it's the player's to make again.</summary>
    public void Abandon(TwentyFourPlayer player)
    {
        lock (_choosing)
        {
            _pending.Remove(player.Id);
        }
    }

    /// <summary>
    /// The player has chosen their animal, and their browser has kept it: the site remembers it,
    /// and their rows on both boards go under their new name. Changes nothing for a player who
    /// hasn't chosen.
    /// </summary>
    public void Rename(TwentyFourPlayer player)
    {
        if (player.Animal is not { } animal)
        {
            return;
        }
        lock (_choosing)
        {
            _pending.Remove(player.Id);
            _chosen[player.Id] = animal;
        }
        _runs.Rename(player);
        Blitz.Rename(player);
        _reviews.Rename(player);
    }

    /// <summary>
    /// The last number given out. Never lower than any number on either board, so a counter that's
    /// missing, unreadable or restored from an older backup can't give out one that's on show.
    /// </summary>
    private int LoadLastNumber()
    {
        var onBoard = Math.Max(Math.Max(_runs.HighestNumber, Blitz.HighestNumber), _reviews.HighestNumber);
        if (!File.Exists(_numbersPath))
        {
            return onBoard;
        }
        if (int.TryParse(File.ReadAllText(_numbersPath).Trim(), out var saved) && saved >= 0)
        {
            return Math.Max(saved, onBoard);
        }
        _log.LogError("Couldn't read {File}, so player numbers go on from the highest on the boards, {Number}. Players off the boards may share a number with a new one.",
            NumbersFileName, onBoard);
        return onBoard;
    }

    /// <summary>
    /// A new player, with the next number. Null when the number can't be saved: given anyway, a
    /// restart could give it again, and two players would share a name.
    /// </summary>
    public TwentyFourPlayer? NewPlayer()
    {
        lock (_lock)
        {
            var number = _lastNumber + 1;
            try
            {
                AtomicFile.WriteAllText(_numbersPath, number.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _log.LogWarning("Couldn't save {File} ({Error}), so no new player gets a name until it can be.",
                    NumbersFileName, e.GetType().Name);
                return null;
            }
            _lastNumber = number;
            return new TwentyFourPlayer(Guid.NewGuid(), number);
        }
    }
}
