using System.Text.Json;
using OneADay.Models;

namespace OneADay.Services;

/// <summary>Everything in one scoreboard's file.</summary>
public sealed class BoardData
{
    /// <summary>
    /// The Pacific Monday (or legacy date within that week) that <see cref="Today"/> belongs to.
    /// Property names <c>Day</c> and <c>Today</c> are kept for backward compatibility with live JSON files.
    /// </summary>
    public DateOnly? Day { get; set; }
    public List<BoardEntry> Today { get; set; } = [];
    public List<BoardEntry> AllTime { get; set; } = [];
}

/// <summary>
/// One Twenty Four scoreboard and its file: the ten best this week (resetting every Monday at
/// 12:00 AM Pacific) and, for Blitz, of all time, one row per player (PRD 07). The longest runs
/// are one; 24 Blitz's best scores are another, kept apart.
/// </summary>
/// <remarks>
/// <para>The weekly list starts empty every Monday at 12:00 AM Pacific. A run that spans Monday
/// midnight counts in full on the new week's list.</para>
///
/// <para>Made only by <see cref="TwentyFourBoard"/>, which gives out the players' numbers for
/// every board.</para>
/// </remarks>
public sealed class Scoreboard
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _filePath;
    private readonly object _lock = new();
    private readonly ILogger _log;
    private readonly Func<DateTime> _utcNow;
    private readonly bool _keepAllTime;
    private BoardData _data;

    internal Scoreboard(string filePath, ILogger log, Func<DateTime> utcNow, bool keepAllTime = true)
    {
        _filePath = filePath;
        _log = log;
        _utcNow = utcNow;
        _keepAllTime = keepAllTime;
        _data = Load();
    }

    /// <summary>The saved board, or an empty one if it can't be read, set aside rather than lost.</summary>
    private BoardData Load()
    {
        if (!File.Exists(_filePath))
        {
            return new();
        }
        try
        {
            return JsonSerializer.Deserialize<BoardData>(File.ReadAllText(_filePath), JsonOptions) ?? new();
        }
        catch (JsonException e)
        {
            // A board is a game's: better empty than the game down for everyone. The file is kept
            // beside it, so nothing is lost and the next save can't write over it.
            var aside = Path.ChangeExtension(_filePath, $".unreadable-{_utcNow():yyyyMMddHHmmss}.json");
            File.Move(_filePath, aside);
            _log.LogError("Couldn't read the Twenty Four board {File} ({Error}), so it starts empty. The old file is {Aside}.",
                Path.GetFileName(_filePath), e.Message, Path.GetFileName(aside));
            return new();
        }
    }

    /// <summary>The highest player number on either list, 0 when there's none.</summary>
    internal int HighestNumber
    {
        get
        {
            lock (_lock)
            {
                return _data.Today.Concat(_data.AllTime).Select(e => e.Player.Number).DefaultIfEmpty(0).Max();
            }
        }
    }

    /// <summary>This week's ten best (Monday 12:00 AM Pacific through Sunday 11:59 PM Pacific), best first.</summary>
    public IReadOnlyList<BoardEntry> ThisWeek
    {
        get
        {
            lock (_lock)
            {
                return IsSameWeek(_data.Day, AppTime.PacificWeekStart(_utcNow())) ? _data.Today : [];
            }
        }
    }

    /// <summary>The ten best ever, best first (empty on a weekly-only board).</summary>
    public IReadOnlyList<BoardEntry> AllTime
    {
        get
        {
            lock (_lock)
            {
                return _keepAllTime ? _data.AllTime : [];
            }
        }
    }

    /// <summary>
    /// The player's run (or Blitz score) has reached this. Goes on either list it earns a place
    /// on, and saves only when one changed. The game goes through <see cref="TwentyFourBoard"/>,
    /// which puts the player under the animal they chose.
    /// </summary>
    public void Record(TwentyFourPlayer player, int run, DateTime? reachedAtUtc = null)
    {
        lock (_lock)
        {
            var now = _utcNow();
            var reached = reachedAtUtc ?? now;
            var currentWeek = AppTime.PacificWeekStart(now);
            var entryWeek = AppTime.PacificWeekStart(reached);
            var entry = new BoardEntry(player, run, reached);
            var thisWeek = IsSameWeek(_data.Day, currentWeek) ? _data.Today : [];

            var newThisWeek = entryWeek == currentWeek ? RunBoard.With(thisWeek, entry) : null;
            var newAllTime = _keepAllTime ? RunBoard.With(_data.AllTime, entry) : null;
            if (newThisWeek is null && newAllTime is null)
            {
                return;
            }

            // A new object, never the old one changed, so a list handed out stays as it was.
            _data = new BoardData
            {
                Day = currentWeek,
                Today = newThisWeek ?? thisWeek,
                AllTime = _keepAllTime ? (newAllTime ?? _data.AllTime) : [],
            };
            SaveLocked();
        }
    }

    /// <summary>
    /// The animal this player's rows show they chose, or null when there's none: they haven't
    /// chosen, or have no row here. Any row counts, even one from a week that's over.
    /// </summary>
    internal string? ChosenAnimal(Guid player)
    {
        lock (_lock)
        {
            return _data.Today.Concat(_data.AllTime)
                .FirstOrDefault(e => e.Player.Id == player && e.Player.HasChosen)?.Player.Animal;
        }
    }

    /// <summary>
    /// The player has chosen their animal: their rows go under their new name, in place, and the
    /// board saves only when one changed.
    /// </summary>
    internal void Rename(TwentyFourPlayer player)
    {
        lock (_lock)
        {
            if (!_data.Today.Concat(_data.AllTime).Any(e => e.Player.Id == player.Id && e.Player != player))
            {
                return;
            }
            List<BoardEntry> Renamed(List<BoardEntry> rows) =>
                rows.Select(e => e.Player.Id == player.Id ? e with { Player = player } : e).ToList();

            // A new object, never the old one changed, so a list handed out stays as it was.
            _data = new BoardData
            {
                Day = _data.Day,
                Today = Renamed(_data.Today),
                AllTime = _keepAllTime ? Renamed(_data.AllTime) : [],
            };
            SaveLocked();
        }
    }

    /// <summary>
    /// Removes a specific entry (identified by player, score and timestamp) from the weekly list
    /// (stored in <c>Today</c> for live JSON compatibility) and AllTime, e.g. when a clean Blitz
    /// score is later rejected in /admin (OAD-33). Saves only if removed.
    /// </summary>
    internal bool Remove(Guid playerId, int run, DateTime reachedAtUtc)
    {
        lock (_lock)
        {
            bool Matches(BoardEntry e) => e.Player.Id == playerId && e.Run == run && e.ReachedAtUtc == reachedAtUtc;
            var nextToday = _data.Today.Where(e => !Matches(e)).ToList();
            var nextAllTime = _data.AllTime.Where(e => !Matches(e)).ToList();
            if (nextToday.Count == _data.Today.Count && nextAllTime.Count == _data.AllTime.Count)
            {
                return false;
            }

            _data = new BoardData { Day = _data.Day, Today = nextToday, AllTime = nextAllTime };
            SaveLocked();
            return true;
        }
    }

    /// <summary>Writes the board to its file. Called holding the lock.</summary>
    private void SaveLocked()
    {
        try
        {
            AtomicFile.WriteAllText(_filePath, JsonSerializer.Serialize(_data, JsonOptions));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A full disk, say. The board is a game's: the player's page carries on, and the
            // runs held in memory are saved with the next one that changes the board.
            _log.LogWarning("Couldn't save the Twenty Four board {File} ({Error}). It's kept until the next restart.",
                Path.GetFileName(_filePath), e.GetType().Name);
        }
    }

    private static bool IsSameWeek(DateOnly? savedDay, DateOnly weekStart) =>
        savedDay is { } day && AppTime.WeekStart(day) == weekStart;
}
