using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// The Twenty Four scoreboard (PRD 07): ten longest runs this week (and Blitz all time), one row
/// per player, under a name made from their id.
/// </summary>
public class TwentyFourBoardTests : IDisposable
{
    private readonly TestEnvironment _env = new();

    // Noon Pacific on 29 Oct 2026 (UTC-7), well clear of midnight either way.
    private DateTime _now = new(2026, 10, 29, 19, 0, 0, DateTimeKind.Utc);

    private TwentyFourBoard NewBoard() => new(_env, NullLogger<TwentyFourBoard>.Instance, () => _now);

    private static readonly TwentyFourPlayer Ann = new(Guid.Parse("11111111-1111-4111-8111-111111111111"), 1);
    private static readonly TwentyFourPlayer Bo = new(Guid.Parse("22222222-2222-4222-8222-222222222222"), 2);
    private int _nextNumber = 3;

    private TwentyFourPlayer NewPlayer() => new(Guid.NewGuid(), _nextNumber++);

    private static (TwentyFourPlayer, int)[] Rows(IReadOnlyList<BoardEntry> board) =>
        board.Select(e => (e.Player, e.Run)).ToArray();

    // ---- ranking ---------------------------------------------------------------------

    [Fact]
    public void A_player_has_one_row_holding_their_best_run()
    {
        var board = NewBoard();
        board.Record(Ann, 1);
        board.Record(Ann, 2);
        board.Record(Ann, 3);
        board.Record(Ann, 2);   // a later, shorter run doesn't lower it

        Assert.Equal([(Ann, 3)], Rows(board.ThisWeek));
        Assert.Empty(board.AllTime);
    }

    [Fact]
    public void Longest_first_and_of_equal_runs_whoever_got_there_first()
    {
        var board = NewBoard();
        board.Record(Bo, 4);
        _now = _now.AddMinutes(1);
        board.Record(Ann, 4);
        _now = _now.AddMinutes(1);
        var cy = NewPlayer();
        board.Record(cy, 6);

        Assert.Equal([(cy, 6), (Bo, 4), (Ann, 4)], Rows(board.ThisWeek));
    }

    [Fact]
    public void Only_the_ten_longest_runs_stay_on()
    {
        var board = NewBoard();
        var players = Enumerable.Range(0, 10).Select(_ => NewPlayer()).ToArray();
        for (var i = 0; i < 10; i++)
        {
            board.Record(players[i], i + 2);   // runs 2 to 11
        }

        board.Record(Ann, 2);   // ties the shortest, but got there last
        Assert.DoesNotContain(board.ThisWeek, e => e.Player == Ann);
        Assert.Equal(10, board.ThisWeek.Count);

        board.Record(Ann, 3);   // beats the shortest, which goes
        Assert.Equal(10, board.ThisWeek.Count);
        Assert.Contains(board.ThisWeek, e => e.Player == Ann && e.Run == 3);
        Assert.DoesNotContain(board.ThisWeek, e => e.Player == players[0]);
    }

    [Fact]
    public void A_list_already_read_doesnt_change_under_the_reader()
    {
        // The page reads the lists while rendering; the next record mustn't rewrite them mid-loop.
        var board = NewBoard();
        board.Record(Ann, 1);
        var read = board.ThisWeek;

        board.Record(Bo, 5);

        Assert.Equal([(Ann, 1)], Rows(read));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-4)]
    public void A_score_below_one_never_goes_on_even_an_empty_board(int score)
    {
        // A Blitz game can end on nothing or less (author's decision, 2026-11-13).
        var board = NewBoard();

        board.Blitz.Record(Ann, score);
        board.Record(Bo, score);

        Assert.Empty(board.Blitz.AllTime);
        Assert.Empty(board.Blitz.ThisWeek);
        Assert.Empty(board.AllTime);
    }

    // ---- the Blitz board -------------------------------------------------------------

    [Fact]
    public void The_Blitz_board_is_kept_apart_in_its_own_file_by_the_same_rules()
    {
        var board = NewBoard();
        board.Record(Ann, 9);
        board.Blitz.Record(Bo, 4);
        _now = _now.AddMinutes(1);
        board.Blitz.Record(Ann, 4);   // ties Bo, but got there later
        board.Blitz.Record(Bo, 2);    // a worse game doesn't lower Bo's best

        Assert.Equal([(Ann, 9)], Rows(board.ThisWeek));
        Assert.Empty(board.AllTime);
        Assert.Equal([(Bo, 4), (Ann, 4)], Rows(board.Blitz.AllTime));
        Assert.Equal([(Bo, 4), (Ann, 4)], Rows(board.Blitz.ThisWeek));

        var reloaded = NewBoard();
        Assert.Equal([(Ann, 9)], Rows(reloaded.ThisWeek));
        Assert.Equal([(Bo, 4), (Ann, 4)], Rows(reloaded.Blitz.AllTime));
        Assert.Contains($"\"Number\": {Bo.Number}", _env.ReadDataFile(TwentyFourBoard.BlitzFileName));
        Assert.DoesNotContain(Bo.Id.ToString(), _env.ReadDataFile(TwentyFourBoard.FileName));
    }

    [Fact]
    public void A_lost_counter_goes_on_past_the_highest_number_on_either_board()
    {
        NewBoard().Blitz.Record(new TwentyFourPlayer(Guid.NewGuid(), 52), 3);
        NewBoard().Record(new TwentyFourPlayer(Guid.NewGuid(), 40), 2);
        File.Delete(NumbersPath);

        Assert.Equal(53, NewBoard().NewPlayer()!.Number);
    }

    [Fact]
    public void An_unreadable_Blitz_board_is_set_aside_on_its_own()
    {
        var log = new CapturingLogger<TwentyFourBoard>();
        NewBoard().Record(Ann, 5);
        _env.WriteDataFile(TwentyFourBoard.BlitzFileName, "{ \"Today\": [ ,");

        var board = new TwentyFourBoard(_env, log, () => _now);

        Assert.Empty(board.Blitz.AllTime);
        Assert.Equal([(Ann, 5)], Rows(board.ThisWeek));
        var aside = Assert.Single(Directory.GetFiles(Path.Combine(_env.ContentRootPath, "App_Data"), "twentyfour-*.unreadable-*.json"));
        Assert.StartsWith("twentyfour-blitz-board.unreadable-", Path.GetFileName(aside));
        Assert.Contains(log.Entries, e => e.Level == LogLevel.Error && e.Message.Contains(TwentyFourBoard.BlitzFileName));
    }

    // ---- weeks -----------------------------------------------------------------------

    [Fact]
    public void ThisWeek_keeps_scores_across_midweek_midnights_and_resets_Monday_at_midnight_Pacific()
    {
        // _now starts Thursday 2026-10-29 at noon Pacific (week of Monday 2026-10-26).
        var board = NewBoard();
        board.Record(Ann, 5);
        board.Blitz.Record(Ann, 8);

        // Mid-week midnight (Thursday -> Friday) keeps both weekly boards intact.
        _now = new DateTime(2026, 10, 30, 7, 1, 0, DateTimeKind.Utc);    // Fri 12:01am PDT
        Assert.Equal([(Ann, 5)], Rows(board.ThisWeek));
        Assert.Equal([(Ann, 8)], Rows(board.Blitz.ThisWeek));

        // Sunday 11:59pm PST (Nov 1 is DST fallback to UTC-8) is still the same week.
        _now = new DateTime(2026, 11, 2, 7, 59, 0, DateTimeKind.Utc);    // Sun Nov 1 11:59pm PST
        Assert.Equal([(Ann, 5)], Rows(board.ThisWeek));
        Assert.Equal([(Ann, 8)], Rows(board.Blitz.ThisWeek));

        // Monday 12:00am PST clears both weekly boards; Blitz AllTime keeps its scores.
        _now = new DateTime(2026, 11, 2, 8, 0, 0, DateTimeKind.Utc);     // Mon Nov 2 12:00am PST
        Assert.Empty(board.ThisWeek);
        Assert.Empty(board.AllTime);                                      // Normal 24 is weekly only
        Assert.Empty(board.Blitz.ThisWeek);
        Assert.Equal([(Ann, 8)], Rows(board.Blitz.AllTime));

        board.Record(Bo, 2);
        board.Blitz.Record(Bo, 3);
        Assert.Equal([(Bo, 2)], Rows(board.ThisWeek));
        Assert.Equal([(Bo, 3)], Rows(board.Blitz.ThisWeek));
        Assert.Equal([(Ann, 8), (Bo, 3)], Rows(board.Blitz.AllTime));
    }

    [Fact]
    public void ThisWeek_resets_at_Monday_midnight_across_DST_spring_forward()
    {
        // Friday Mar 6, 2026 noon PST (UTC-8, week of Monday Mar 2).
        _now = new DateTime(2026, 3, 6, 20, 0, 0, DateTimeKind.Utc);
        var board = NewBoard();
        board.Record(Ann, 6);
        board.Blitz.Record(Ann, 9);

        // Sunday Mar 8 springs forward at 2am PST -> PDT (UTC-7), so Sunday 11:59:59pm PDT is 06:59:59Z Mar 9.
        _now = new DateTime(2026, 3, 9, 6, 59, 59, DateTimeKind.Utc);
        Assert.Equal([(Ann, 6)], Rows(board.ThisWeek));
        Assert.Equal([(Ann, 9)], Rows(board.Blitz.ThisWeek));

        // Monday Mar 9 12:00:00am PDT is 07:00:00Z -> clears both weekly boards, keeps Blitz AllTime.
        _now = new DateTime(2026, 3, 9, 7, 0, 0, DateTimeKind.Utc);
        Assert.Empty(board.ThisWeek);
        Assert.Empty(board.Blitz.ThisWeek);
        Assert.Equal([(Ann, 9)], Rows(board.Blitz.AllTime));
    }

    [Fact]
    public void Legacy_board_file_with_midweek_Day_migrates_into_ThisWeek_until_Monday_midnight()
    {
        var row = $$"""{ "Player": { "Id": "{{Ann.Id}}", "Number": 1 }, "Run": 7, "ReachedAtUtc": "2026-10-29T18:00:00Z" }""";
        _env.WriteDataFile(TwentyFourBoard.FileName, $$"""{ "Day": "2026-10-29", "Today": [{{row}}], "AllTime": [] }""");

        // Friday Oct 30 is in the same Mon-Sun week as legacy Day 2026-10-29 -> scores stay visible.
        _now = new DateTime(2026, 10, 30, 19, 0, 0, DateTimeKind.Utc);
        var board = NewBoard();
        Assert.Equal([(Ann, 7)], Rows(board.ThisWeek));

        // Renaming and recording a new player on Friday must keep the legacy row AND normalize Day to Monday.
        var fox = board.Choose(Ann, "Fox")!;
        board.Rename(fox);
        Assert.Equal([(fox, 7)], Rows(board.ThisWeek));

        board.Record(Bo, 4);
        Assert.Equal([(fox, 7), (Bo, 4)], Rows(board.ThisWeek));
        Assert.Contains("\"Day\": \"2026-10-26\"", _env.ReadDataFile(TwentyFourBoard.FileName));

        // Monday Nov 2 at 12:00am PST clears it, and Rename on a stale prior-week file never resurrects it.
        _now = new DateTime(2026, 11, 2, 8, 0, 0, DateTimeKind.Utc);
        Assert.Empty(board.ThisWeek);
        board.Rename(board.Choose(Bo, "Owl")!);
        Assert.Empty(board.ThisWeek);
    }

    [Theory]
    [InlineData("2026-12-21", "2026-12-21")]   // Monday
    [InlineData("2026-12-22", "2026-12-21")]   // Tuesday
    [InlineData("2026-12-23", "2026-12-21")]   // Wednesday
    [InlineData("2026-12-24", "2026-12-21")]   // Thursday
    [InlineData("2026-12-25", "2026-12-21")]   // Friday
    [InlineData("2026-12-26", "2026-12-21")]   // Saturday
    [InlineData("2026-12-27", "2026-12-21")]   // Sunday
    [InlineData("2026-12-28", "2026-12-28")]   // Next Monday
    public void AppTime_WeekStart_maps_every_day_to_its_Monday(string date, string expectedMonday)
    {
        Assert.Equal(DateOnly.Parse(expectedMonday), AppTime.WeekStart(DateOnly.Parse(date)));
    }

    // ---- the file --------------------------------------------------------------------

    [Fact]
    public void Runs_survive_a_restart()
    {
        NewBoard().Record(Ann, 3);

        var reloaded = NewBoard();

        Assert.Equal([(Ann, 3)], Rows(reloaded.ThisWeek));
        Assert.Empty(reloaded.AllTime);
    }

    [Fact]
    public void A_run_that_changes_nothing_isnt_saved()
    {
        var board = NewBoard();
        board.Record(Ann, 3);
        var path = Path.Combine(_env.ContentRootPath, "App_Data", TwentyFourBoard.FileName);
        File.WriteAllText(path, File.ReadAllText(path) + " ");   // marks the file as written

        board.Record(Ann, 2);

        Assert.EndsWith(" ", File.ReadAllText(path));
    }

    [Fact]
    public void The_file_holds_each_players_id_number_name_and_run_and_nothing_else()
    {
        // The name is saved so the file can be read by eye. A field that stored anything else
        // about a player would fail here.
        NewBoard().Record(Ann, 3);

        var json = _env.ReadDataFile(TwentyFourBoard.FileName);
        var names = new HashSet<string>();
        void Walk(JsonElement e)
        {
            if (e.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in e.EnumerateObject()) { names.Add(p.Name); Walk(p.Value); }
            }
            else if (e.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in e.EnumerateArray()) { Walk(item); }
            }
        }
        Walk(JsonDocument.Parse(json).RootElement);

        Assert.Equal(["AllTime", "Day", "Id", "Name", "Number", "Player", "ReachedAtUtc", "Run", "Today"], names.Order());
        Assert.Contains($"\"Name\": \"{Ann.Name}\"", json);
    }

    // ---- numbers ---------------------------------------------------------------------

    private string NumbersPath => Path.Combine(_env.ContentRootPath, "App_Data", TwentyFourBoard.NumbersFileName);

    [Fact]
    public void Players_get_numbers_in_order_and_a_restart_goes_on_from_the_last()
    {
        var board = NewBoard();
        var first = board.NewPlayer()!;
        var second = board.NewPlayer()!;

        var third = NewBoard().NewPlayer()!;

        Assert.Equal([1, 2, 3], new[] { first.Number, second.Number, third.Number });
        Assert.Equal(3, new[] { first.Id, second.Id, third.Id }.Distinct().Count());
        Assert.Equal("3", File.ReadAllText(NumbersPath));
    }

    [Fact]
    public void A_missing_or_older_counter_never_gives_out_a_number_on_the_board()
    {
        // Lost, or put back from an older backup: numbers go on past the highest on show. A
        // number given since the backup to someone off the board can come round again; that's
        // the price, and PRD 07 says so.
        NewBoard().Record(new TwentyFourPlayer(Guid.NewGuid(), 40), 2);
        Assert.Equal(41, NewBoard().NewPlayer()!.Number);

        File.Delete(NumbersPath);
        Assert.Equal(41, NewBoard().NewPlayer()!.Number);
        File.WriteAllText(NumbersPath, "7");
        Assert.Equal(41, NewBoard().NewPlayer()!.Number);
        File.WriteAllText(NumbersPath, "60");
        Assert.Equal(61, NewBoard().NewPlayer()!.Number);   // a saved count above the board wins
    }

    [Fact]
    public void An_unreadable_counter_goes_on_from_the_board_and_says_so()
    {
        NewBoard().Record(new TwentyFourPlayer(Guid.NewGuid(), 12), 2);
        File.WriteAllText(NumbersPath, "twelve");
        var log = new CapturingLogger<TwentyFourBoard>();

        var board = new TwentyFourBoard(_env, log, () => _now);

        Assert.Equal(13, board.NewPlayer()!.Number);
        Assert.Contains(log.Entries, e => e.Level == LogLevel.Error && e.Message.Contains(TwentyFourBoard.NumbersFileName));
    }

    [Fact]
    public void A_number_that_cant_be_saved_isnt_given_out()
    {
        // Given anyway, a restart would give it again, and two players would share a name.
        var board = NewBoard();
        board.NewPlayer();
        var dataDir = Path.Combine(_env.ContentRootPath, "App_Data");
        Directory.Delete(dataDir, recursive: true);
        File.WriteAllText(dataDir, "a file where the folder was");

        Assert.Null(board.NewPlayer());

        File.Delete(dataDir);
        Directory.CreateDirectory(dataDir);
        Assert.Equal(2, board.NewPlayer()!.Number);   // the one that failed wasn't used up
    }

    [Fact]
    public void A_board_that_cant_be_saved_still_counts_until_a_restart()
    {
        var board = NewBoard();
        var dataDir = Path.Combine(_env.ContentRootPath, "App_Data");
        Directory.Delete(dataDir, recursive: true);
        File.WriteAllText(dataDir, "a file where the folder was");   // every save now fails

        board.Record(Ann, 3);   // throws if the failure escaped

        Assert.Equal([(Ann, 3)], Rows(board.ThisWeek));
    }

    [Fact]
    public void An_unreadable_board_is_set_aside_and_the_game_goes_on()
    {
        var log = new CapturingLogger<TwentyFourBoard>();
        _env.WriteDataFile(TwentyFourBoard.FileName, "{ \"Day\": \"2026-10-29\", \"Today\": [ ,");

        var board = new TwentyFourBoard(_env, log, () => _now);
        board.Record(Ann, 2);

        Assert.Equal([(Ann, 2)], Rows(board.ThisWeek));
        var aside = Assert.Single(Directory.GetFiles(Path.Combine(_env.ContentRootPath, "App_Data"), "twentyfour-board.unreadable-*.json"));
        Assert.Contains("\"Today\": [ ,", File.ReadAllText(aside));   // kept as it was, for mending
        Assert.Contains(log.Entries, e => e.Level == LogLevel.Error && e.Message.Contains(Path.GetFileName(aside)));
    }

    // ---- choosing an animal (author's decision, 2026-12-11) ----------------------------

    [Fact]
    public void Choosing_an_animal_renames_the_players_rows_on_both_boards_and_no_one_elses()
    {
        var board = NewBoard();
        board.Record(Ann, 5);
        board.Record(Bo, 3);
        board.Blitz.Record(Ann, 7);

        var fox = board.Choose(Ann, "Fox")!;
        board.Rename(fox);

        Assert.Equal("Fox 1", fox.Name);
        Assert.Empty(board.AllTime);
        Assert.Equal([(fox, 5), (Bo, 3)], Rows(board.ThisWeek));
        Assert.Equal([(fox, 7)], Rows(board.Blitz.AllTime));
        Assert.Equal([(fox, 7)], Rows(board.Blitz.ThisWeek));
        Assert.Contains("\"Name\": \"Fox 1\"", _env.ReadDataFile(TwentyFourBoard.FileName));
        Assert.Contains("\"Name\": \"Fox 1\"", _env.ReadDataFile(TwentyFourBoard.BlitzFileName));
    }

    [Fact]
    public void A_chosen_animal_survives_a_restart()
    {
        var board = NewBoard();
        board.Record(Ann, 5);
        board.Rename(board.Choose(Ann, "Fox")!);

        var reloaded = NewBoard();

        Assert.Equal("Fox 1", reloaded.ThisWeek.Single().Player.Name);
        Assert.Equal("Fox", reloaded.Known(Ann).Animal);
    }

    [Fact]
    public void Only_an_animal_on_the_list_can_be_chosen()
    {
        var board = NewBoard();

        Assert.Null(board.Choose(Ann, "Dragon"));
        Assert.Null(board.Choose(Ann, "fox"));     // spelled as on the list, or not at all
        Assert.Null(board.Choose(Ann, " Fox"));
        Assert.Null(board.Choose(Ann, ""));
        Assert.Null(board.Choose(Ann, null));
        Assert.Equal("Fox", board.Choose(Ann, "Fox")!.Animal);
    }

    [Fact]
    public void A_player_chooses_once_even_with_a_copy_kept_from_before()
    {
        var board = NewBoard();
        board.Record(Ann, 5);
        var fox = board.Choose(Ann, "Fox")!;
        board.Rename(fox);

        Assert.Null(board.Choose(fox, "Owl"));   // chosen, and they know it
        Assert.Null(board.Choose(Ann, "Owl"));   // their player from before they chose, kept and put back
        Assert.Equal(fox, board.Known(Ann));     // ... comes back under the animal they chose
        Assert.Equal(Bo, board.Known(Bo));       // someone who hasn't chosen is as they were
        Assert.Equal("Owl", board.Choose(Bo, "Owl")!.Animal);
    }

    [Fact]
    public void A_player_known_only_on_the_Blitz_board_has_chosen_too()
    {
        var board = NewBoard();
        board.Blitz.Record(Ann, 4);
        board.Rename(board.Choose(Ann, "Fox")!);

        var reloaded = NewBoard();   // after a restart only the rows remember

        Assert.Null(reloaded.Choose(Ann, "Owl"));
        Assert.Equal("Fox", reloaded.Known(Ann).Animal);
    }

    [Fact]
    public void After_a_restart_the_rows_alone_keep_a_player_to_one_choice()
    {
        var board = NewBoard();
        board.Record(Ann, 5);
        board.Rename(board.Choose(Ann, "Fox")!);

        var reloaded = NewBoard();

        Assert.Null(reloaded.Choose(Ann, "Owl"));              // a copy from before choosing, put back
        Assert.Equal("Fox", reloaded.Known(Ann).Animal);
        Assert.Equal("Hare", reloaded.Choose(Bo, "Hare")!.Animal);
    }

    [Fact]
    public void A_page_open_since_the_choice_doesnt_bring_the_old_name_back()
    {
        // A second tab still holds the player as they were before they chose, and scores.
        var board = NewBoard();
        board.Record(Ann, 2);
        board.Blitz.Record(Ann, 2);
        var fox = board.Choose(Ann, "Fox")!;
        board.Rename(fox);

        board.Record(Ann, 6);
        board.RecordBlitz(Ann, 9);

        Assert.Equal([(fox, 6)], Rows(board.ThisWeek));
        Assert.Equal([(fox, 9)], Rows(board.Blitz.AllTime));
    }

    [Fact]
    public void A_page_open_since_the_choice_keeps_the_chosen_name_on_a_board_they_werent_on()
    {
        // The site remembers the choice, not only the rows: a Blitz tab opened before Ann chose
        // ends a game, and she had no Blitz row to carry her animal (cold review, 2026-12-11).
        var board = NewBoard();
        board.Record(Ann, 2);
        var fox = board.Choose(Ann, "Fox")!;
        board.Rename(fox);
        var owl = board.Choose(Bo, "Owl")!;   // Bo is on no board at all when he chooses
        board.Rename(owl);

        board.RecordBlitz(Ann, 4);
        board.Record(Bo, 3);

        Assert.Equal([(fox, 4)], Rows(board.Blitz.AllTime));
        Assert.Equal([(Bo with { Animal = "Owl" }, 3), (fox, 2)], Rows(board.ThisWeek));
    }

    [Fact]
    public void One_choice_at_a_time_and_one_the_browser_didnt_keep_can_be_made_again()
    {
        // Two quick clicks, or two tabs, while the browser is still saving the first.
        var board = NewBoard();

        var fox = board.Choose(Ann, "Fox")!;
        Assert.Null(board.Choose(Ann, "Owl"));

        board.Abandon(fox);   // the browser didn't keep it
        var owl = board.Choose(Ann, "Owl")!;
        board.Rename(owl);

        Assert.Null(board.Choose(Ann, "Fox"));
        Assert.Equal(owl, board.Known(Ann));
        Assert.Equal("Hare", board.Choose(Bo, "Hare")!.Animal);   // someone else's choice is their own
    }

    [Fact]
    public void The_boards_choice_wins_over_another_kept_by_the_browser()
    {
        var board = NewBoard();
        board.Record(Ann, 5);
        board.Rename(board.Choose(Ann, "Fox")!);

        Assert.Equal("Fox", NewBoard().Known(Ann with { Animal = "Owl" }).Animal);   // the rows, after a restart
        Assert.Equal("Fox", board.Known(Ann with { Animal = "Owl" }).Animal);        // and the site, before one
    }

    [Fact]
    public void Renaming_a_player_who_hasnt_chosen_changes_nothing()
    {
        var board = NewBoard();
        board.Record(Ann, 5);

        board.Rename(Ann);

        Assert.Equal(Ann, board.Known(Ann));
        Assert.Equal("Bison", board.Choose(Ann, "Bison")!.Animal);
    }

    [Fact]
    public void A_board_file_from_before_choosing_reads_with_every_name_as_it_was()
    {
        // As the live boards were written before this change: no Animal anywhere.
        var id = Guid.Parse("3f2b8c1e-9d4a-4e6f-8a2b-5c7d9e1f3a4b");
        var row = $$"""{ "Player": { "Id": "{{id}}", "Number": 17, "Name": "Penguin 17" }, "Run": 6, "ReachedAtUtc": "2026-10-29T18:00:00Z" }""";
        _env.WriteDataFile(TwentyFourBoard.FileName, $$"""{ "Day": "2026-10-29", "Today": [{{row}}], "AllTime": [{{row}}] }""");

        var board = NewBoard();

        var player = board.ThisWeek.Single().Player;
        Assert.Equal((id, 17, (string?)null, "Penguin 17"), (player.Id, player.Number, player.Animal, player.Name));
    }

    [Theory]
    [InlineData("""{ "Id": "3f2b8c1e-9d4a-4e6f-8a2b-5c7d9e1f3a4b", "Number": 17 }""", false)]
    [InlineData("""{ "id": "3f2b8c1e-9d4a-4e6f-8a2b-5c7d9e1f3a4b", "number": 17 }""", true)]
    public void A_player_kept_by_a_browser_before_choosing_reads_with_no_animal(string json, bool web)
    {
        // The browser's own storage serialises the player; either casing of an old one must read.
        var options = web ? new JsonSerializerOptions(JsonSerializerDefaults.Web) : new JsonSerializerOptions();

        var player = JsonSerializer.Deserialize<TwentyFourPlayer>(json, options)!;

        Assert.Equal((17, (string?)null, false, "Penguin 17"), (player.Number, player.Animal, player.HasChosen, player.Name));
    }

    [Fact]
    public void A_choice_with_no_rows_to_rename_saves_nothing()
    {
        var board = NewBoard();
        board.Rename(board.Choose(Ann, "Fox")!);

        Assert.False(File.Exists(Path.Combine(_env.ContentRootPath, "App_Data", TwentyFourBoard.FileName)));
        Assert.False(File.Exists(Path.Combine(_env.ContentRootPath, "App_Data", TwentyFourBoard.BlitzFileName)));
    }

    [Fact]
    public void A_chosen_animal_is_saved_on_its_row_and_a_row_without_one_has_no_such_field()
    {
        var board = NewBoard();
        board.Record(Ann, 5);
        board.Record(Bo, 3);
        board.Rename(board.Choose(Ann, "Fox")!);

        var json = _env.ReadDataFile(TwentyFourBoard.FileName);

        Assert.Single(Regex.Matches(json, "\"Animal\": \"Fox\""));   // weekly row only (Normal 24 is weekly only)
        Assert.Single(Regex.Matches(json, "\"Animal\""));             // and Bo's row has none
    }

    public void Dispose() => _env.Dispose();
}

/// <summary>The names players go by: an animal from their id, and their number.</summary>
public class PlayerNameTests
{
    [Fact]
    public void A_name_is_the_animal_from_the_id_and_the_number()
    {
        // Pinned, so a change to how animals are picked is a deliberate one: it changes everyone's.
        var id = Guid.Parse("3f2b8c1e-9d4a-4e6f-8a2b-5c7d9e1f3a4b");

        Assert.Equal("Penguin 17", PlayerName.For(id, 17));
        Assert.Equal("Penguin 17", new TwentyFourPlayer(id, 17).Name);
        Assert.Equal("Penguin 1", PlayerName.For(id, 1));
    }

    [Fact]
    public void Every_starting_animal_turns_up_and_only_those()
    {
        var animals = Enumerable.Range(0, 5000)
            .Select(_ => PlayerName.For(Guid.NewGuid(), 1).Split(' ')[0])
            .ToHashSet();

        Assert.Equal(PlayerName.Given.Order(), animals.Order());
    }

    [Fact]
    public void The_starting_animals_never_change()
    {
        // A player who hasn't chosen gets their animal from this list by their id: a word added,
        // taken off or moved would rename them. Choices go on the other list.
        Assert.Equal(
            [
                "Duck", "Otter", "Badger", "Heron", "Fox", "Owl", "Hare", "Wren",
                "Robin", "Finch", "Puffin", "Lynx", "Panda", "Koala", "Gecko", "Newt",
                "Llama", "Bison", "Crane", "Goose", "Swan", "Falcon", "Hedgehog", "Walrus",
                "Marmot", "Lemur", "Tapir", "Ibex", "Seal", "Moose", "Penguin", "Sparrow",
            ],
            PlayerName.Given);
    }

    [Fact]
    public void The_animals_to_choose_from_are_plain_words_in_order_and_include_every_starting_one()
    {
        var animals = PlayerName.Animals;

        Assert.Equal(animals.Order(StringComparer.Ordinal), animals);   // in order, for finding one
        Assert.Equal(animals.Length, animals.Distinct().Count());
        Assert.Empty(PlayerName.Given.Except(animals));
        Assert.True(animals.Length >= 4 * PlayerName.Given.Length, $"only {animals.Length} animals");
        Assert.All(animals, a => Assert.Matches("^[A-Z][a-z]{1,10}$", a));   // one word, short enough for a board row
    }

    [Fact]
    public void A_chosen_animal_names_the_player_and_their_number_stays()
    {
        var id = Guid.Parse("3f2b8c1e-9d4a-4e6f-8a2b-5c7d9e1f3a4b");

        Assert.Equal("Fox 17", new TwentyFourPlayer(id, 17, "Fox").Name);
        Assert.True(new TwentyFourPlayer(id, 17, "Fox").HasChosen);
        Assert.False(new TwentyFourPlayer(id, 17).HasChosen);
    }

    [Fact]
    public void An_animal_taken_off_the_list_goes_back_to_the_starting_one()
    {
        // So a word found to be a poor choice can be taken off the board. The choice stays used.
        var id = Guid.Parse("3f2b8c1e-9d4a-4e6f-8a2b-5c7d9e1f3a4b");
        var player = new TwentyFourPlayer(id, 17, "Dragon");

        Assert.Equal("Penguin 17", player.Name);
        Assert.True(player.HasChosen);
    }
}
