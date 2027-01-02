using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Options;
using OneADay.Models;

namespace OneADay.Services;

/// <summary>
/// Recorded 24 Blitz game replays and shadow-held scores (App_Data/twentyfour-blitz-games.json; OAD-33).
/// </summary>
/// <remarks>
/// Written ONLY by the live server (and created empty at startup so <c>deploy/pull-live-data.sh</c>
/// always finds it). Pulled down read-only to the author's Mac for /admin review; rulings go into
/// <see cref="BlitzDecisionStore"/> so every file keeps a single writer (PRD 10).
/// </remarks>
public sealed class BlitzReviewStore
{
    public const string FileName = "twentyfour-blitz-games.json";

    /// <summary>Maximum unreviewed held games kept per player, preventing one bot from flooding the queue.</summary>
    public const int MaxUnreviewedHeldPerPlayer = 5;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly string _filePath;
    private readonly int _capacity;
    private readonly object _lock = new();
    private readonly ILogger<BlitzReviewStore> _log;
    private readonly Func<DateTime> _utcNow;
    private readonly List<BlitzGameRecord> _games;

    public BlitzReviewStore(
        IWebHostEnvironment env,
        ILogger<BlitzReviewStore> log,
        IOptions<AnticheatOptions>? options = null,
        Func<DateTime>? utcNow = null)
    {
        _log = log;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
        _capacity = Math.Max(10, options?.Value.MaxRecordedGames ?? new AnticheatOptions().MaxRecordedGames);
        var dataDir = Path.Combine(env.ContentRootPath, "App_Data");
        Directory.CreateDirectory(dataDir);
        _filePath = Path.Combine(dataDir, FileName);
        _games = Load();
    }

    private List<BlitzGameRecord> Load()
    {
        if (!File.Exists(_filePath))
        {
            // Written now, empty, so deploy/pull-live-data.sh finds it on a fresh deploy.
            AtomicFile.WriteAllText(_filePath, "[]");
            return [];
        }
        try
        {
            var loaded = JsonSerializer.Deserialize<List<BlitzGameRecord>>(File.ReadAllText(_filePath), JsonOptions) ?? [];
            foreach (var g in loaded)
            {
                g.Flags ??= [];
                g.Hands ??= [];
            }
            return loaded;
        }
        catch (JsonException e)
        {
            var aside = Path.ChangeExtension(_filePath, $".unreadable-{_utcNow():yyyyMMddHHmmss}.json");
            File.Move(_filePath, aside);
            _log.LogError("Couldn't read {File} ({Error}), so it starts empty. The old file is {Aside}.",
                FileName, e.Message, Path.GetFileName(aside));
            AtomicFile.WriteAllText(_filePath, "[]");
            return [];
        }
    }

    /// <summary>Highest player number seen in stored Blitz replays, 0 when empty.</summary>
    internal int HighestNumber
    {
        get
        {
            lock (_lock)
            {
                return _games.Select(g => g.Player.Number).DefaultIfEmpty(0).Max();
            }
        }
    }

    /// <summary>The animal a player chose, if any stored Blitz replay knows it.</summary>
    internal string? ChosenAnimal(Guid playerId)
    {
        lock (_lock)
        {
            return _games.FirstOrDefault(g => g.Player.Id == playerId && g.Player.HasChosen)?.Player.Animal;
        }
    }

    /// <summary>All recorded games, newest first.</summary>
    public IReadOnlyList<BlitzGameRecord> GetAll()
    {
        lock (_lock)
        {
            return _games.OrderByDescending(g => g.PlayedAtUtc).ToList();
        }
    }

    /// <summary>
    /// Records a finished Blitz game (held or clean calibration sample), capping per-player held
    /// floods and keeping reserved headroom for both unreviewed held games and clean calibration samples.
    /// </summary>
    public void Add(BlitzGameRecord game)
    {
        game.Flags ??= [];
        game.Hands ??= [];
        lock (_lock)
        {
            _games.Add(game);
            if (IsUnreviewedHeld(game))
            {
                TrimPlayerHeldLocked(game.Player.Id);
            }
            TrimLocked();
            SaveLocked();
        }
    }

    /// <summary>
    /// Best shadow-held score(s) for <paramref name="playerId"/> so they see their own score on
    /// the Blitz board without anyone else seeing it. Returns null when the player has none.
    /// </summary>
    public (BoardEntry? BestThisWeek, BoardEntry? BestAllTime) HeldEntriesFor(Guid playerId, DateOnly weekStartPacific)
    {
        var weekStart = AppTime.WeekStart(weekStartPacific);
        lock (_lock)
        {
            BoardEntry? bestThisWeek = null;
            BoardEntry? bestAllTime = null;

            foreach (var g in _games)
            {
                if (!g.Held || g.Promoted || g.Score < 1 || g.Player.Id != playerId)
                {
                    continue;
                }

                var entry = new BoardEntry(g.Player, g.Score, g.PlayedAtUtc);
                if (IsBetter(entry, bestAllTime))
                {
                    bestAllTime = entry;
                }

                if (AppTime.PacificWeekStart(g.PlayedAtUtc) == weekStart && IsBetter(entry, bestThisWeek))
                {
                    bestThisWeek = entry;
                }
            }

            return (bestThisWeek, bestAllTime);
        }
    }

    /// <summary>
    /// Applies the author's published decisions (startup-only on the live server):
    /// <list type="bullet">
    /// <item>Held games marked <see cref="BlitzDecision.Approved"/> are promoted onto the public Blitz board.</item>
    /// <item>Clean or previously promoted games marked <see cref="BlitzDecision.Rejected"/> are removed from
    /// the public Blitz board and moved into shadow-held state, and all remaining non-rejected clean games
    /// are replayed onto the board so earlier legitimate scores (including bumped players) are restored.</item>
    /// <item>Held games marked <see cref="BlitzDecision.Rejected"/> are flagged as reviewed-rejected so
    /// capacity trimming prefers evicting old rejected games ahead of unreviewed held games.</item>
    /// </list>
    /// Board callbacks run outside <c>_lock</c> to avoid AB-BA lock-ordering hazards.
    /// </summary>
    public int ApplyDecisions(
        BlitzDecisionStore decisions,
        Action<BoardEntry> promoteToBoard,
        Action<Guid, int, DateTime>? removeFromBoard = null)
    {
        var toApprove = new List<BlitzGameRecord>();
        var toDemote = new List<BlitzGameRecord>();
        var toMarkRejected = new List<BlitzGameRecord>();
        var toPromote = new List<BoardEntry>();
        var toRemove = new List<(Guid PlayerId, int Score, DateTime PlayedAtUtc)>();

        lock (_lock)
        {
            foreach (var g in _games)
            {
                var decision = decisions.GetDecision(g.Id);
                if (g.Held && !g.Promoted && decision == BlitzDecision.Approved)
                {
                    toApprove.Add(g);
                    toPromote.Add(new BoardEntry(g.Player, g.Score, g.PlayedAtUtc));
                }
                else if ((!g.Held || g.Promoted) && decision == BlitzDecision.Rejected)
                {
                    toDemote.Add(g);
                    toRemove.Add((g.Player.Id, g.Score, g.PlayedAtUtc));
                }
                else if (g.Held && !g.Promoted && !g.Rejected && decision == BlitzDecision.Rejected)
                {
                    toMarkRejected.Add(g);
                }
            }

            // When any public score is being demoted, replay all remaining clean/promoted games so
            // both that player's earlier legitimate score and any bumped 11th-place player are restored.
            if (toDemote.Count > 0)
            {
                var demotedSet = toDemote.ToHashSet();
                foreach (var g in _games)
                {
                    if (!demotedSet.Contains(g)
                        && !g.Held
                        && !g.Rejected
                        && g.Score >= 1
                        && decisions.GetDecision(g.Id) != BlitzDecision.Rejected)
                    {
                        toPromote.Add(new BoardEntry(g.Player, g.Score, g.PlayedAtUtc));
                    }
                }
            }
        }

        // Apply board updates outside _lock and BEFORE persisting state to twentyfour-blitz-games.json
        // so a transient failure updating the board is retried cleanly on the next startup.
        foreach (var (playerId, score, playedAtUtc) in toRemove)
        {
            removeFromBoard?.Invoke(playerId, score, playedAtUtc);
        }
        foreach (var entry in toPromote)
        {
            promoteToBoard(entry);
        }

        var changed = toApprove.Count + toDemote.Count + toMarkRejected.Count;
        if (changed == 0)
        {
            return 0;
        }

        lock (_lock)
        {
            foreach (var g in toApprove)
            {
                g.Promoted = true;
                g.Held = false;
                g.Rejected = false;
            }
            foreach (var g in toDemote)
            {
                g.Held = true;
                g.Promoted = false;
                g.Rejected = true;
            }
            foreach (var g in toMarkRejected)
            {
                g.Rejected = true;
            }
            SaveLocked();
        }

        return changed;
    }

    /// <summary>Updates stored records when a player chooses their animal, keeping shadow rows in step.</summary>
    public void Rename(TwentyFourPlayer player)
    {
        lock (_lock)
        {
            var changed = false;
            foreach (var g in _games)
            {
                if (g.Player.Id == player.Id && g.Player != player)
                {
                    g.Player = player;
                    changed = true;
                }
            }
            if (changed)
            {
                SaveLocked();
            }
        }
    }

    private static bool IsCleanOrPromoted(BlitzGameRecord g) => !g.Held || g.Promoted;

    private static bool IsUnreviewedHeld(BlitzGameRecord g) => g.Held && !g.Promoted && !g.Rejected;

    private void TrimPlayerHeldLocked(Guid playerId)
    {
        var playerHeld = new List<int>();
        for (var i = 0; i < _games.Count; i++)
        {
            if (_games[i].Player.Id == playerId && IsUnreviewedHeld(_games[i]))
            {
                playerHeld.Add(i);
            }
        }

        while (playerHeld.Count > MaxUnreviewedHeldPerPlayer)
        {
            // Keep the player's highest-scoring (and newest on tie) held games; drop lowest/oldest.
            var dropIdx = playerHeld
                .OrderBy(i => _games[i].Score)
                .ThenBy(i => _games[i].PlayedAtUtc)
                .First();
            _games.RemoveAt(dropIdx);
            playerHeld.Remove(dropIdx);
            for (var j = 0; j < playerHeld.Count; j++)
            {
                if (playerHeld[j] > dropIdx)
                {
                    playerHeld[j]--;
                }
            }
        }
    }

    private void TrimLocked()
    {
        var cleanReserve = Math.Max(5, _capacity / 5);
        while (_games.Count > _capacity)
        {
            var cleanCount = _games.Count(IsCleanOrPromoted);
            var index = -1;

            // 1. Trim clean/promoted games only past the reserved calibration headroom.
            if (cleanCount > cleanReserve)
            {
                index = _games.FindIndex(IsCleanOrPromoted);
            }

            // 2. Next evict oldest already-rejected game (keep unreviewed held and reserved clean games).
            if (index < 0)
            {
                index = _games.FindIndex(g => g.Rejected);
            }

            // 3. Next evict oldest clean/promoted game if still over capacity.
            if (index < 0)
            {
                index = _games.FindIndex(IsCleanOrPromoted);
            }

            // 4. Last resort: oldest record.
            if (index < 0)
            {
                index = 0;
            }

            _games.RemoveAt(index);
        }
    }

    private void SaveLocked()
    {
        try
        {
            AtomicFile.WriteAllText(_filePath, JsonSerializer.Serialize(_games, JsonOptions));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning("Couldn't save {File} ({Error}). Kept in memory until the next save.",
                FileName, e.GetType().Name);
        }
    }

    private static bool IsBetter(BoardEntry candidate, BoardEntry? current) =>
        current is null
        || candidate.Run > current.Run
        || (candidate.Run == current.Run && candidate.ReachedAtUtc < current.ReachedAtUtc);
}
