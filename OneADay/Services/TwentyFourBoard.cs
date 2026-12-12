using OneADay.Models;

namespace OneADay.Services;

/// <summary>
/// The Twenty Four scoreboards and their players (PRD 07): the ten longest runs today and of all
/// time (App_Data/twentyfour-board.json), 24 Blitz's ten best scores beside them
/// (twentyfour-blitz-board.json), one row per player on each, and the players' numbers.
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
    private readonly Scoreboard _runs;

    /// <summary>The last player number given out.</summary>
    private int _lastNumber;

    public TwentyFourBoard(IWebHostEnvironment env, ILogger<TwentyFourBoard> log, Func<DateTime>? utcNow = null)
    {
        _log = log;
        var now = utcNow ?? (() => DateTime.UtcNow);
        var dataDir = Path.Combine(env.ContentRootPath, "App_Data");
        Directory.CreateDirectory(dataDir);
        _numbersPath = Path.Combine(dataDir, NumbersFileName);
        _runs = new Scoreboard(Path.Combine(dataDir, FileName), log, now);
        Blitz = new Scoreboard(Path.Combine(dataDir, BlitzFileName), log, now);
        _lastNumber = LoadLastNumber();
    }

    /// <summary>
    /// 24 Blitz's board: each player's best score in a five-minute game, kept apart from the runs
    /// (issue 84). A score goes on when its game ends, through <see cref="RecordBlitz"/>.
    /// </summary>
    public Scoreboard Blitz { get; }

    /// <summary>Today's ten longest runs, longest first.</summary>
    public IReadOnlyList<BoardEntry> Today => _runs.Today;

    /// <summary>The ten longest runs ever, longest first.</summary>
    public IReadOnlyList<BoardEntry> AllTime => _runs.AllTime;

    /// <summary>
    /// The player's run has reached this length. Goes on either list it earns a place on, under the
    /// animal they chose (<see cref="Known"/>), and saves only when one changed.
    /// </summary>
    public void Record(TwentyFourPlayer player, int run) => _runs.Record(Known(player), run);

    /// <summary>A Blitz game has ended on this score: onto Blitz's board as <see cref="Record"/> puts a run on.</summary>
    public void RecordBlitz(TwentyFourPlayer player, int score) => Blitz.Record(Known(player), score);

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
        animal ??= _runs.ChosenAnimal(player.Id) ?? Blitz.ChosenAnimal(player.Id);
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
    }

    /// <summary>
    /// The last number given out. Never lower than any number on either board, so a counter that's
    /// missing, unreadable or restored from an older backup can't give out one that's on show.
    /// </summary>
    private int LoadLastNumber()
    {
        var onBoard = Math.Max(_runs.HighestNumber, Blitz.HighestNumber);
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
