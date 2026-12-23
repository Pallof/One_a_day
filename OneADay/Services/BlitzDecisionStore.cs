using System.Text.Json;
using OneADay.Models;

namespace OneADay.Services;

/// <summary>Everything persisted in App_Data/twentyfour-blitz-decisions.json (OAD-33).</summary>
public sealed class BlitzDecisionsData
{
    public Dictionary<Guid, BlitzDecision> Decisions { get; set; } = [];
    public HashSet<Guid> ClearedPlayers { get; set; } = [];
}

/// <summary>
/// The author's rulings on held 24 Blitz scores (App_Data/twentyfour-blitz-decisions.json; OAD-33).
/// </summary>
/// <remarks>
/// Keeps PRD 10's one-writer-per-file rule intact: written ONLY by the author's Mac through /admin
/// and copied up with <c>deploy/publish-decisions.sh</c>. The live server only reads this file at
/// startup and never writes to it.
/// </remarks>
public sealed class BlitzDecisionStore
{
    public const string FileName = "twentyfour-blitz-decisions.json";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _filePath;
    private readonly object _lock = new();
    private readonly ILogger<BlitzDecisionStore> _log;
    private BlitzDecisionsData _data;

    public BlitzDecisionStore(IWebHostEnvironment env, ILogger<BlitzDecisionStore> log)
    {
        _log = log;
        var dataDir = Path.Combine(env.ContentRootPath, "App_Data");
        Directory.CreateDirectory(dataDir);
        _filePath = Path.Combine(dataDir, FileName);
        _data = Load();
    }

    private BlitzDecisionsData Load()
    {
        if (!File.Exists(_filePath))
        {
            return new();
        }
        try
        {
            var loaded = JsonSerializer.Deserialize<BlitzDecisionsData>(File.ReadAllText(_filePath), JsonOptions) ?? new();
            loaded.Decisions ??= [];
            loaded.ClearedPlayers ??= [];
            return loaded;
        }
        catch (JsonException e)
        {
            _log.LogError("Couldn't read {File} ({Error}); starting with no Blitz decisions.", FileName, e.Message);
            return new();
        }
    }

    public BlitzDecision? GetDecision(Guid gameId)
    {
        lock (_lock)
        {
            return _data.Decisions.TryGetValue(gameId, out var decision) ? decision : null;
        }
    }

    public bool IsPlayerCleared(Guid playerId)
    {
        lock (_lock)
        {
            return _data.ClearedPlayers.Contains(playerId);
        }
    }

    public IReadOnlyDictionary<Guid, BlitzDecision> AllDecisions()
    {
        lock (_lock)
        {
            return new Dictionary<Guid, BlitzDecision>(_data.Decisions);
        }
    }

    public IReadOnlySet<Guid> AllClearedPlayers()
    {
        lock (_lock)
        {
            return new HashSet<Guid>(_data.ClearedPlayers);
        }
    }

    public void SetDecision(Guid gameId, BlitzDecision decision)
    {
        lock (_lock)
        {
            _data.Decisions[gameId] = decision;
            SaveLocked();
        }
    }

    public void ClearDecision(Guid gameId)
    {
        lock (_lock)
        {
            if (_data.Decisions.Remove(gameId))
            {
                SaveLocked();
            }
        }
    }

    public void SetPlayerCleared(Guid playerId, bool cleared)
    {
        lock (_lock)
        {
            var changed = cleared ? _data.ClearedPlayers.Add(playerId) : _data.ClearedPlayers.Remove(playerId);
            if (changed)
            {
                SaveLocked();
            }
        }
    }

    private void SaveLocked()
    {
        AtomicFile.WriteAllText(_filePath, JsonSerializer.Serialize(_data, JsonOptions));
    }
}
