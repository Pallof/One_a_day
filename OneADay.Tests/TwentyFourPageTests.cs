using System.Reflection;
using System.Text.RegularExpressions;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using OneADay.Components.Pages;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// The Twenty Four page (PRD 07): what its rules tell the player, its keypad — the dealt
/// numbers and the symbols as buttons, so a phone player never swaps keyboards — the Impossible
/// button, and the run and its scoreboard. The keypad only types; every answer is still judged
/// by the one check.
/// </summary>
public class TwentyFourPageTests : BunitContext
{
    private readonly TestEnvironment _env = new();
    private readonly InMemoryPlayerStorage _player = new();
    private readonly TwentyFourBoard _board;

    public TwentyFourPageTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMetrics(_env);
        Services.AddScoped<CurrentTeaserContext>();
        _board = Services.AddTwentyFour(_env, _player);
    }

    /// <summary>The page with this hand on the table, as if it were the one dealt.</summary>
    private IRenderedComponent<TwentyFour> Dealt(params int[] hand)
    {
        var page = Render<TwentyFour>();
        Deal(page, hand);
        return page;
    }

    /// <summary>Puts this hand on the table, as if it were the one dealt.</summary>
    private static void Deal(IRenderedComponent<TwentyFour> page, params int[] hand)
    {
        typeof(TwentyFour).GetField("_hand", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(page.Instance, hand);
        page.Render();
    }

    private static void Solve(IRenderedComponent<TwentyFour> page, string answer)
    {
        page.Find("input.tf-input").Input(answer);
        page.Find("button.oad-btn-green").Click();
    }

    private static string Message(IRenderedComponent<TwentyFour> page) => page.Find(".tf-message").TextContent.Trim();

    private static string Run(IRenderedComponent<TwentyFour> page) => page.Find(".tf-run strong").TextContent.Trim();

    /// <summary>Taps the first key showing this, among those that can still be tapped.</summary>
    private static void Tap(IRenderedComponent<TwentyFour> page, string key) =>
        page.FindAll("button.tf-key")
            .First(b => (b.GetAttribute("aria-label") == key || b.TextContent.Trim() == key)
                        && !b.HasAttribute("disabled"))
            .Click();

    private static void TapAll(IRenderedComponent<TwentyFour> page, string keys)
    {
        foreach (var key in keys.Split(' '))
        {
            Tap(page, key);
        }
    }

    private static string Answer(IRenderedComponent<TwentyFour> page) =>
        page.Find("input.tf-input").GetAttribute("value") ?? "";

    private static bool[] NumberKeysOut(IRenderedComponent<TwentyFour> page) =>
        page.FindAll("button.tf-key-number").Select(b => b.HasAttribute("disabled")).ToArray();

    /// <summary>
    /// Calls a handler the way a forged event would, then renders — a direct call alone
    /// doesn't, and an unchanged page would hide a handler that did change something.
    /// </summary>
    private static async Task CallAnyway(IRenderedComponent<TwentyFour> page, string method, params object[] args)
    {
        var handler = typeof(TwentyFour).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException($"'{method}' not found on TwentyFour — was it renamed?");
        await page.InvokeAsync(() => { handler.Invoke(page.Instance, args); });
        page.Render();
    }

    // ---- the rules -------------------------------------------------------------------

    [Fact]
    public void The_rules_say_not_every_hand_can_make_24_and_nothing_about_how()
    {
        // Players took every hand to be possible and got frustrated. The note is about the
        // deck, so it may say that much — and nothing that points at a method.
        var rules = Render<TwentyFour>().FindAll(".oad-box")[0].TextContent;

        Assert.Contains("Not every hand can make 24.", rules);
        Assert.DoesNotContain("fraction", rules, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_rules_say_what_adds_to_a_run_and_what_ends_it()
    {
        var rules = Regex.Replace(Render<TwentyFour>().FindAll(".oad-box")[0].TextContent, @"\s+", " ");

        Assert.Contains("If you think yours can't, press Impossible.", rules);
        Assert.Contains("Each hand you solve, or correctly call impossible, adds +1 to your run.", rules);
        Assert.Contains("Pass deals a fresh hand but ends your run, and so does calling a hand impossible when it can be done.", rules);
    }

    // ---- the answer box --------------------------------------------------------------

    [Fact]
    public void The_answer_box_is_a_text_box_named_by_its_heading()
    {
        // app.css styles every box by input[type="text"]; without the type this one was a bare
        // browser box (cold review, 2026-10-15). The heading names it for screen readers.
        var page = Render<TwentyFour>();
        var box = page.Find("input.tf-input");

        Assert.Equal("text", box.GetAttribute("type"));
        var label = page.Find($"#{box.GetAttribute("aria-labelledby")}");
        Assert.Equal("Your answer:", label.TextContent.Trim());
    }

    // ---- the keypad ------------------------------------------------------------------

    [Fact]
    public void The_keys_are_the_hand_as_dealt_then_the_symbols()
    {
        var page = Dealt(3, 10, 1, 7);

        Assert.Equal(["3", "10", "1", "7"],
            page.FindAll("button.tf-key-number").Select(b => b.TextContent.Trim()));
        Assert.Equal(["+", "−", "×", "÷", "(", ")"],
            page.FindAll("button.tf-key-symbol").Select(b => b.TextContent.Trim()));
        Assert.Single(page.FindAll("button.tf-key-delete"));
    }

    [Theory]
    [InlineData(new[] { 6, 6, 6, 6 }, "6 + 6 + 6 + 6", "6 + 6 + 6 + 6")]
    [InlineData(new[] { 10, 4, 2, 2 }, "( 10 − 4 ) × 2 × 2", "(10 − 4) × 2 × 2")]
    [InlineData(new[] { 8, 3, 2, 2 }, "8 × 3 ÷ 2 × 2", "8 × 3 ÷ 2 × 2")]
    public void A_tapped_answer_reads_as_written_and_is_judged_like_a_typed_one(int[] hand, string taps, string shown)
    {
        var page = Dealt(hand);

        TapAll(page, taps);

        Assert.Equal(shown, Answer(page));
        page.Find("button.oad-btn-green").Click();
        Assert.Contains("tf-correct", page.Find(".tf-message").ClassList);
    }

    [Fact]
    public void Two_numbers_tapped_in_a_row_stay_two_numbers()
    {
        // Run together they'd be 38, a number the player never tapped. Kept apart, the check
        // names the real mistake: a missing symbol.
        var page = Dealt(3, 8, 1, 1);

        TapAll(page, "3 8");

        Assert.Equal("3 8", Answer(page));
        page.Find("button.oad-btn-green").Click();
        Assert.Contains("isn't a complete answer", page.Find(".tf-message").TextContent);
    }

    [Fact]
    public void Delete_takes_back_one_tap_at_a_time()
    {
        var page = Dealt(10, 4, 2, 2);
        TapAll(page, "10 × (");

        Tap(page, "Delete");
        Assert.Equal("10 ×", Answer(page));
        Tap(page, "Delete");
        Assert.Equal("10", Answer(page));
        Tap(page, "Delete");               // the 10 went in with one tap, and goes with one
        Assert.Equal("", Answer(page));

        Assert.True(page.Find("button.tf-key-delete").HasAttribute("disabled"));
    }

    [Fact]
    public void A_number_key_goes_out_with_its_card_and_comes_back_with_it()
    {
        // Duplicates spend left to right, like the cards — and from typed text as well as taps.
        var page = Dealt(9, 4, 9, 2);

        Tap(page, "9");
        Assert.Equal([true, false, false, false], NumberKeysOut(page));
        TapAll(page, "+ 9");
        Assert.Equal([true, false, true, false], NumberKeysOut(page));
        Tap(page, "Delete");
        Assert.Equal([true, false, false, false], NumberKeysOut(page));

        page.Find("input.tf-input").Input("9 + 9 + 4");
        Assert.Equal([true, true, true, false], NumberKeysOut(page));
        Assert.Equal(3, page.FindAll(".tf-card.tf-card-used").Count);
    }

    [Fact]
    public async Task After_a_solve_the_keypad_is_locked_on_the_server_too()
    {
        var page = Dealt(6, 6, 6, 6);
        TapAll(page, "6 + 6 + 6 + 6");
        page.Find("button.oad-btn-green").Click();

        Assert.All(page.FindAll("button.tf-key"), key => Assert.True(key.HasAttribute("disabled")));

        // What a client driving the live connection could still send.
        await CallAnyway(page, "Tap", "+");
        await CallAnyway(page, "DeleteLast");
        Assert.Equal("6 + 6 + 6 + 6", Answer(page));
    }

    [Fact]
    public void The_keypad_stops_at_the_answer_length_limit()
    {
        var page = Dealt(6, 6, 6, 6);
        page.Find("input.tf-input").Input(new string('(', TwentyFourGame.MaxExpressionLength - 1));

        Tap(page, "open bracket");
        Assert.Equal(TwentyFourGame.MaxExpressionLength, Answer(page).Length);   // the last that fits
        Tap(page, "open bracket");
        Assert.Equal(TwentyFourGame.MaxExpressionLength, Answer(page).Length);
    }

    // ---- Impossible ------------------------------------------------------------------

    [Fact]
    public void Calling_an_impossible_hand_impossible_counts_like_a_solve()
    {
        var page = Dealt(1, 1, 1, 1);

        page.Find("button.tf-call").Click();

        Assert.Equal("Right, these four can't make 24. That starts a run.", Message(page));
        Assert.Contains("tf-correct", page.Find(".tf-message").ClassList);
        Assert.Equal("1", Run(page));
        // Twice: in the answer box for a laptop, and in a box of its own for a phone.
        Assert.Equal(2, page.FindAll("button.tf-next").Count);
    }

    [Fact]
    public void Calling_a_possible_hand_impossible_ends_the_run_and_says_only_that_it_could_be_done()
    {
        // The author's decision, 2026-10-29: whether it could be done, never how. 3 3 8 8 has one
        // answer, through a fraction, and nothing of it may show.
        var page = Dealt(6, 6, 6, 6);
        Solve(page, "6 + 6 + 6 + 6");
        page.Find("button.tf-next").Click();
        Deal(page, 3, 3, 8, 8);

        page.Find("button.tf-call").Click();

        Assert.Equal("It could be done. Your run of 1 ends here.", Message(page));
        Assert.Contains("tf-wrong", page.Find(".tf-message").ClassList);
        Assert.Equal("0", Run(page));
        var text = page.Find(".tf-page").TextContent;
        Assert.DoesNotContain(TwentyFourGame.FindSolution([3, 3, 8, 8])!, text);
        Assert.DoesNotContain("/", text);   // no division anywhere: no worked answer
    }

    [Fact]
    public void A_wrong_call_with_no_run_going_just_says_it_could_be_done()
    {
        var page = Dealt(6, 6, 6, 6);

        page.Find("button.tf-call").Click();

        Assert.Equal("It could be done.", Message(page));
    }

    [Fact]
    public async Task A_called_hand_is_over_on_the_server_too()
    {
        // The buttons go out with the round, but only in the browser. These are what a client
        // driving the live connection could still send.
        var page = Dealt(1, 1, 1, 1);
        page.Find("button.tf-call").Click();

        Assert.True(page.Find("input.tf-input").HasAttribute("disabled"));
        Assert.True(page.Find("button.tf-call").HasAttribute("disabled"));
        Assert.True(page.Find("button.tf-pass").HasAttribute("disabled"));
        Assert.All(page.FindAll("button.tf-key"), key => Assert.True(key.HasAttribute("disabled")));

        await CallAnyway(page, "CallImpossible");
        await CallAnyway(page, "Pass");
        await CallAnyway(page, "Tap", "1");
        Assert.Equal("1", Run(page));
        Assert.Equal("", Answer(page));
        Assert.Equal([1, 1, 1, 1], HandOnTable(page));
    }

    [Fact]
    public void A_called_hand_shows_every_card_lit()
    {
        // As after a solve: the round is over, and half-dimmed cards would read as a hand in play.
        var page = Dealt(1, 1, 1, 1);
        page.Find("input.tf-input").Input("1 + 1");
        Assert.Equal(2, page.FindAll(".tf-card.tf-card-used").Count);

        page.Find("button.tf-call").Click();

        Assert.Empty(page.FindAll(".tf-card.tf-card-used"));
    }

    [Fact]
    public async Task The_space_bar_deals_after_a_call_as_after_a_solve()
    {
        var page = Dealt(6, 6, 6, 6);
        page.Find("button.tf-call").Click();

        await page.InvokeAsync(() => page.Instance.DealFromSpaceBar());

        Assert.Empty(page.FindAll(".tf-message"));
        Assert.False(page.Find("button.tf-call").HasAttribute("disabled"));
    }

    [Fact]
    public async Task Deal_a_new_hand_does_nothing_while_a_hand_is_in_play()
    {
        // A double tap, or a click sent again before the browser confirms the redraw, reaches
        // the server after the new hand is out. Dealing again then would be a free Pass that
        // keeps the run.
        var page = Dealt(6, 6, 6, 6);
        Solve(page, "6 + 6 + 6 + 6");
        page.Find("button.tf-next").Click();
        Deal(page, 3, 3, 8, 8);

        await CallAnyway(page, "NewHand", new object?[] { null }!);

        Assert.Equal([3, 3, 8, 8], HandOnTable(page));
        Assert.Equal("1", Run(page));
    }

    private static int[] HandOnTable(IRenderedComponent<TwentyFour> page) =>
        (int[])typeof(TwentyFour).GetField("_hand", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(page.Instance)!;

    // ---- the run ---------------------------------------------------------------------

    [Fact]
    public void Solves_in_a_row_make_a_run_and_a_wrong_answer_leaves_it_alone()
    {
        var page = Dealt(6, 6, 6, 6);
        Solve(page, "6 + 6 + 6 + 6");
        Assert.Equal("Correct! 6 + 6 + 6 + 6 = 24. That starts a run.", Message(page));

        page.Find("button.tf-next").Click();
        Deal(page, 6, 6, 6, 6);
        Solve(page, "6 + 6 + 6");                // wrong: try again as often as you like
        Assert.Equal("1", Run(page));
        Solve(page, "6 * 6 - 6 - 6");

        Assert.Equal("Correct! 6 * 6 - 6 - 6 = 24. That's 2 in a row.", Message(page));
        Assert.Equal("2", Run(page));
    }

    [Fact]
    public void Pass_ends_the_run_and_still_says_nothing_about_the_hand()
    {
        var page = Dealt(1, 1, 1, 1);
        page.Find("button.tf-call").Click();
        page.Find("button.tf-next").Click();

        page.Find("button.tf-pass").Click();

        Assert.Equal("Passed, ending your run of 1. Here's a fresh hand.", Message(page));
        Assert.Equal("0", Run(page));

        page.Find("button.tf-pass").Click();
        Assert.Equal("Passed. Here's a fresh hand.", Message(page));
    }

    [Fact]
    public void Enter_submits_on_a_hand_that_pass_dealt()
    {
        // Until 2026-10-29 Enter did nothing on a passed hand until Submit had been clicked once.
        var page = Dealt(1, 1, 1, 1);
        page.Find("button.tf-pass").Click();
        Deal(page, 6, 6, 6, 6);

        page.Find("input.tf-input").Input("6 + 6 + 6 + 6");
        page.Find("input.tf-input").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Enter" });

        Assert.Contains("tf-correct", page.Find(".tf-message").ClassList);
    }

    // ---- the board -------------------------------------------------------------------

    private string Note(IRenderedComponent<TwentyFour> page) => page.Find(".tf-board-note").TextContent.Trim();

    [Fact]
    public void A_new_player_gets_the_next_number_at_their_first_hand_right_and_keeps_it()
    {
        // Numbers count people who've scored: opening the page, passing or a wrong call gives none.
        var page = Dealt(6, 6, 6, 6);
        Assert.Equal("Get a hand right and you'll get a name on the board.", Note(page));
        page.Find("button.tf-call").Click();          // wrong
        page.Find("button.tf-next").Click();
        page.Find("button.tf-pass").Click();
        Assert.Null(_player.Player);

        Deal(page, 1, 1, 1, 1);
        page.Find("button.tf-call").Click();          // right
        var me = _player.Player!;
        Assert.Equal(1, me.Number);
        Assert.Equal($"You play as {me.Name}.", Note(page));

        page.Find("button.tf-next").Click();
        SolveAndDeal(page);
        Assert.Equal(me, _player.Player);
        Assert.Equal(2, _board.NewPlayer()!.Number);   // one number used, not one per hand
    }

    [Fact]
    public void A_returning_player_keeps_their_name_and_their_runs_go_on_the_board()
    {
        var me = new TwentyFourPlayer(Guid.NewGuid(), 9);
        _player.Player = me;
        var page = Dealt(1, 1, 1, 1);

        page.Find("button.tf-call").Click();

        Assert.Equal(me, _player.Player);
        Assert.Equal((me, 1), (_board.AllTime.Single().Player, _board.AllTime.Single().Run));
        Assert.Equal((me, 1), (_board.Today[0].Player, _board.Today[0].Run));
        Assert.Equal(1, _board.NewPlayer()!.Number);   // no number given out for them
    }

    [Fact]
    public void The_board_names_each_player_and_marks_your_own_row()
    {
        var other = new TwentyFourPlayer(Guid.NewGuid(), 4);
        _board.Record(other, 7);
        var me = new TwentyFourPlayer(Guid.NewGuid(), 5);
        _player.Player = me;
        _board.Record(me, 3);

        var rows = Render<TwentyFour>().FindAll(".tf-board-list")[1].QuerySelectorAll("li");

        Assert.Equal(
            [$"1 {other.Name} 7", $"2 {me.Name} (you) 3"],
            rows.Select(r => Regex.Replace(r.TextContent, @"\s+", " ").Trim()));
        Assert.Equal([false, true], rows.Select(r => r.ClassList.Contains("tf-row-you")));
    }

    [Fact]
    public void An_empty_board_says_how_to_get_on_it()
    {
        var lists = Render<TwentyFour>().FindAll(".tf-board-list");

        Assert.Equal("No runs yet today. Solve a hand to get on the board.", lists[0].QuerySelector(".tf-board-empty")!.TextContent);
        Assert.Equal("No runs yet.", lists[1].QuerySelector(".tf-board-empty")!.TextContent);
    }

    [Fact]
    public void A_browser_that_stores_nothing_still_plays_but_stays_off_the_board()
    {
        _player.FailWith = new Microsoft.JSInterop.JSException("localStorage is blocked");
        var page = Dealt(1, 1, 1, 1);

        page.Find("button.tf-call").Click();

        Assert.Equal("1", Run(page));
        Assert.Empty(_board.AllTime);
        Assert.Empty(page.FindAll(".tf-board-note"));
    }

    // ---- choosing an animal (author's decision, 2026-12-11) ----------------------------

    /// <summary>Opens the picker, picks this animal and keeps it.</summary>
    private static void ChooseAnimal(IRenderedComponent<TwentyFour> page, string animal)
    {
        page.Find("button.tf-choose-open").Click();
        page.Find("#tf-animal").Change(animal);
        page.Find("button.tf-choose-keep").Click();
    }

    private static string ChoiceNote(IRenderedComponent<TwentyFour> page) => page.Find(".tf-choose-note").TextContent.Trim();

    [Fact]
    public void A_returning_player_can_choose_their_animal_once_and_their_rows_follow()
    {
        var me = new TwentyFourPlayer(Guid.NewGuid(), 9);
        _player.Player = me;
        _board.Record(me, 4);
        _board.Blitz.Record(me, 6);
        var page = Render<TwentyFour>();

        ChooseAnimal(page, "Fox");

        var fox = me with { Animal = "Fox" };
        Assert.Equal(fox, _player.Player);
        Assert.Equal("You play as Fox 9.", Note(page));
        Assert.Equal(fox, _board.AllTime.Single().Player);
        Assert.Equal(fox, _board.Blitz.AllTime.Single().Player);
        Assert.Empty(page.FindAll("button.tf-choose-open"));   // once only
        Assert.Empty(page.FindAll(".tf-choose"));
        Assert.Equal("", ChoiceNote(page));
    }

    [Fact]
    public void A_new_player_can_choose_their_animal_as_soon_as_they_have_a_name()
    {
        var page = Dealt(1, 1, 1, 1);
        Assert.Empty(page.FindAll("button.tf-choose-open"));   // no name yet, so nothing to choose

        page.Find("button.tf-call").Click();
        ChooseAnimal(page, "Quokka");

        Assert.Equal("Quokka", _player.Player!.Animal);
        Assert.Equal("You play as Quokka 1.", Note(page));
        Assert.Equal("Quokka 1", _board.AllTime.Single().Player.Name);
    }

    [Fact]
    public void A_player_who_has_chosen_has_no_way_to_choose_again()
    {
        _player.Player = new TwentyFourPlayer(Guid.NewGuid(), 9, "Owl");

        var page = Render<TwentyFour>();

        Assert.Equal("You play as Owl 9.", Note(page));
        Assert.Empty(page.FindAll("button.tf-choose-open"));
    }

    [Fact]
    public void A_copy_kept_from_before_choosing_comes_back_under_the_chosen_animal()
    {
        // The player put back their browser's player from before they chose, to choose again.
        var me = new TwentyFourPlayer(Guid.NewGuid(), 9);
        _board.Record(me with { Animal = "Owl" }, 4);
        _player.Player = me;

        var page = Render<TwentyFour>();

        Assert.Equal("You play as Owl 9.", Note(page));
        Assert.Empty(page.FindAll("button.tf-choose-open"));
        Assert.Equal(me with { Animal = "Owl" }, _player.Player);   // and the browser gets the boards' choice back
    }

    [Fact]
    public void Keep_waits_for_an_animal_and_says_the_name_it_gives()
    {
        _player.Player = new TwentyFourPlayer(Guid.NewGuid(), 9);
        var page = Render<TwentyFour>();
        page.Find("button.tf-choose-open").Click();

        Assert.True(page.Find("button.tf-choose-keep").HasAttribute("disabled"));
        Assert.Equal("Once you pick an animal, you can't change it. Your number stays 9.", page.Find(".tf-choose-once").TextContent.Trim());
        var parts = page.Find(".tf-choose").Children.Select(c => c.ClassName ?? c.TagName.ToLowerInvariant()).ToList();
        Assert.True(parts.IndexOf("tf-choose-once") < parts.IndexOf("tf-choose-row"), "said before the list, not after it");
        Assert.Equal("tf-choose-once", page.Find("#tf-animal").GetAttribute("aria-describedby"));
        Assert.Equal(PlayerName.Animals.Length + 1, page.FindAll("#tf-animal option").Count);

        page.Find("#tf-animal").Change("Narwhal");

        Assert.False(page.Find("button.tf-choose-keep").HasAttribute("disabled"));
        Assert.Equal("Play as Narwhal 9", page.Find("button.tf-choose-keep").TextContent.Trim());
    }

    [Fact]
    public void Cancel_chooses_nothing()
    {
        var me = new TwentyFourPlayer(Guid.NewGuid(), 9);
        _player.Player = me;
        var page = Render<TwentyFour>();
        page.Find("button.tf-choose-open").Click();
        page.Find("#tf-animal").Change("Fox");

        page.Find("button.tf-choose-cancel").Click();

        Assert.Equal(me, _player.Player);
        Assert.Empty(page.FindAll(".tf-choose"));
        Assert.Single(page.FindAll("button.tf-choose-open"));
    }

    [Fact]
    public void An_animal_not_on_the_list_isnt_kept_even_if_the_page_is_sent_one()
    {
        // The picker only offers the list, but a browser can send any value.
        var me = new TwentyFourPlayer(Guid.NewGuid(), 9);
        _player.Player = me;
        _board.Record(me, 4);
        var page = Render<TwentyFour>();
        page.Find("button.tf-choose-open").Click();
        page.Find("#tf-animal").Change("Dragon");

        Assert.True(page.Find("button.tf-choose-keep").HasAttribute("disabled"));
        page.Find("button.tf-choose-keep").Click(new MouseEventArgs());   // as a browser could, regardless

        Assert.Equal(me, _player.Player);
        Assert.Equal(me, _board.AllTime.Single().Player);
    }

    [Fact]
    public void Another_tab_that_chose_first_keeps_its_choice()
    {
        var me = new TwentyFourPlayer(Guid.NewGuid(), 9);
        _player.Player = me;
        var page = Render<TwentyFour>();
        page.Find("button.tf-choose-open").Click();
        page.Find("#tf-animal").Change("Fox");
        _player.Player = me with { Animal = "Owl" };   // chosen in another tab meanwhile

        page.Find("button.tf-choose-keep").Click();

        Assert.Equal("Owl", _player.Player!.Animal);
        Assert.Equal("You play as Owl 9.", Note(page));
        Assert.Equal("You've already chosen your animal.", ChoiceNote(page));
        Assert.Empty(page.FindAll(".tf-choose"));
    }

    [Fact]
    public void A_choice_the_browser_wont_keep_changes_nothing_and_says_so()
    {
        var me = new TwentyFourPlayer(Guid.NewGuid(), 9);
        _player.Player = me;
        _board.Record(me, 4);
        var page = Render<TwentyFour>();
        _player.FailWritesWith = new Microsoft.JSInterop.JSException("storage is full");

        ChooseAnimal(page, "Fox");

        Assert.Equal(me, _player.Player);
        Assert.Equal(me, _board.AllTime.Single().Player);   // or their next visit would bring the old name back
        Assert.Equal($"You play as {me.Name}.", Note(page));
        Assert.Equal("Your browser didn't save that, so your animal hasn't changed. Try again later.", ChoiceNote(page));
        Assert.Single(page.FindAll(".tf-choose"));            // still open, to try again

        _player.FailWritesWith = null;                        // and trying again works
        page.Find("button.tf-choose-keep").Click();

        Assert.Equal("Fox", _player.Player!.Animal);
        Assert.Equal("Fox 9", _board.AllTime.Single().Player.Name);
    }

    [Fact]
    public void A_browser_that_has_another_player_now_isnt_written_over()
    {
        var me = new TwentyFourPlayer(Guid.NewGuid(), 9);
        _player.Player = me;
        var page = Render<TwentyFour>();
        page.Find("button.tf-choose-open").Click();
        page.Find("#tf-animal").Change("Fox");
        var other = new TwentyFourPlayer(Guid.NewGuid(), 12);
        _player.Player = other;   // storage cleared in another tab, which then got a new player

        page.Find("button.tf-choose-keep").Click();

        Assert.Equal(other, _player.Player);
        Assert.Equal("This browser plays as someone else now. Reload the page to see who.", ChoiceNote(page));
    }

    [Fact]
    public void A_second_click_while_the_choice_is_saving_makes_no_second_choice()
    {
        var me = new TwentyFourPlayer(Guid.NewGuid(), 9);
        _player.Player = me;
        var page = Render<TwentyFour>();
        var saving = new TaskCompletionSource();
        _player.HoldWrites = saving;

        ChooseAnimal(page, "Fox");                   // the browser is still saving it
        Assert.True(page.Find("button.tf-choose-keep").HasAttribute("disabled"));
        page.Find("#tf-animal").Change("Owl");
        page.Find("button.tf-choose-keep").Click(new MouseEventArgs());   // as a quick second click could
        page.InvokeAsync(saving.SetResult);

        page.WaitForAssertion(() => Assert.Equal("You play as Fox 9.", Note(page)));
        Assert.Equal("Fox", _player.Player!.Animal);
        Assert.Equal("", ChoiceNote(page));   // the second click was let be, not turned away as another tab's
    }

    [Fact]
    public void A_choice_being_made_in_another_tab_holds_it()
    {
        var me = new TwentyFourPlayer(Guid.NewGuid(), 9);
        _player.Player = me;
        var page = Render<TwentyFour>();
        Assert.NotNull(_board.Choose(me, "Owl"));   // the other tab's, its browser still saving

        ChooseAnimal(page, "Fox");

        Assert.Equal(me, _player.Player);
        Assert.Equal("Your animal is being chosen in another tab.", ChoiceNote(page));
    }

    [Fact]
    public void A_choice_whose_reply_was_lost_reaches_the_board_when_tried_again()
    {
        // The browser kept it, but the page never heard (cold review, 2026-12-11).
        var me = new TwentyFourPlayer(Guid.NewGuid(), 9);
        _player.Player = me;
        _board.Record(me, 4);
        var page = Render<TwentyFour>();
        _player.LoseWriteRepliesWith = new Microsoft.JSInterop.JSException("the reply was lost");

        ChooseAnimal(page, "Fox");
        Assert.Equal("Your browser didn't save that, so your animal hasn't changed. Try again later.", ChoiceNote(page));
        Assert.Equal(me, _board.AllTime.Single().Player);

        _player.LoseWriteRepliesWith = null;
        page.Find("#tf-animal").Change("Owl");
        page.Find("button.tf-choose-keep").Click();

        var fox = me with { Animal = "Fox" };
        Assert.Equal(fox, _player.Player);                     // the one the browser kept
        Assert.Equal(fox, _board.AllTime.Single().Player);
        Assert.Equal("You play as Fox 9.", Note(page));
        Assert.Equal("You've already chosen your animal.", ChoiceNote(page));
    }

    [Fact]
    public void A_choice_whose_reply_was_lost_reaches_the_board_on_the_next_visit()
    {
        var me = new TwentyFourPlayer(Guid.NewGuid(), 9);
        _player.Player = me;
        _board.Record(me, 4);
        _board.Blitz.Record(me, 6);
        _player.LoseWriteRepliesWith = new Microsoft.JSInterop.JSException("the reply was lost");
        ChooseAnimal(Render<TwentyFour>(), "Fox");
        _player.LoseWriteRepliesWith = null;

        var page = Render<TwentyFour>();

        var fox = me with { Animal = "Fox" };
        Assert.Equal("You play as Fox 9.", Note(page));
        Assert.Equal(fox, _board.AllTime.Single().Player);
        Assert.Equal(fox, _board.Blitz.AllTime.Single().Player);
    }

    [Fact]
    public void A_player_can_choose_on_the_Blitz_page_too()
    {
        var me = new TwentyFourPlayer(Guid.NewGuid(), 9);
        _player.Player = me;
        _board.Blitz.Record(me, 6);
        var page = Render<TwentyFour>(p => p.Add(c => c.Blitz, true));

        ChooseAnimal(page, "Fox");

        Assert.Equal("Fox 9", _board.Blitz.AllTime.Single().Player.Name);
        Assert.Equal("You play as Fox 9.", Note(page));
    }

    /// <summary>Solves 6 6 6 6 and deals the next hand.</summary>
    private static void SolveAndDeal(IRenderedComponent<TwentyFour> page)
    {
        Deal(page, 6, 6, 6, 6);
        Solve(page, "6 + 6 + 6 + 6");
        page.Find("button.tf-next").Click();
    }

    [Fact]
    public async Task A_returning_player_who_scores_before_the_browser_answers_keeps_their_name()
    {
        // No new player is made while the browser is still saying whether it has one: that would
        // replace the player it has.
        var me = new TwentyFourPlayer(Guid.NewGuid(), 4);
        _player.Player = me;
        _player.Hold = new TaskCompletionSource();
        var page = Render<TwentyFour>();

        SolveAndDeal(page);
        SolveAndDeal(page);
        await page.InvokeAsync(() => _player.Hold.SetResult());

        Assert.Equal(me, _player.Player);
        Assert.Equal((me, 2), (_board.AllTime[0].Player, _board.AllTime[0].Run));
    }

    [Fact]
    public async Task A_new_player_who_scores_before_the_browser_answers_gets_a_name_once_it_does()
    {
        _player.Hold = new TaskCompletionSource();
        var page = Render<TwentyFour>();

        SolveAndDeal(page);
        Assert.Null(_player.Player);   // not yet: the browser may have one already
        await page.InvokeAsync(() => _player.Hold.SetResult());

        var me = _player.Player!;
        Assert.Equal(1, me.Number);
        Assert.Equal((me, 1), (_board.AllTime[0].Player, _board.AllTime[0].Run));
    }

    [Fact]
    public void A_browser_that_wont_save_its_player_plays_on_but_stays_off_the_board()
    {
        // It can read, so it isn't caught by the storage-failure case: it says it has no player,
        // then can't keep the one it's given. On the board, each visit would be a new name. It's
        // asked once a visit, so it doesn't use up a number on every hand.
        _player.FailWritesWith = new Microsoft.JSInterop.JSException("QuotaExceededError");
        var page = Dealt(1, 1, 1, 1);

        page.Find("button.tf-call").Click();
        page.Find("button.tf-next").Click();
        SolveAndDeal(page);

        Assert.Equal("2", Run(page));
        Assert.Empty(_board.AllTime);
        Assert.Empty(page.FindAll(".tf-board-note"));
        Assert.Equal(2, _board.NewPlayer()!.Number);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void A_stored_player_without_a_number_counts_as_none(int number)
    {
        // Our own code never stores one; a value that reads as one is treated as a new player.
        _player.Player = new TwentyFourPlayer(Guid.NewGuid(), number);
        var page = Dealt(1, 1, 1, 1);

        page.Find("button.tf-call").Click();

        Assert.Equal(1, _player.Player!.Number);
    }

    [Fact]
    public void A_stored_player_without_an_id_counts_as_none()
    {
        _player.Player = new TwentyFourPlayer(Guid.Empty, 8);
        var page = Dealt(1, 1, 1, 1);

        page.Find("button.tf-call").Click();

        Assert.NotEqual(Guid.Empty, _player.Player!.Id);
        Assert.Equal(1, _player.Player.Number);
    }

    // ---- folding the board -----------------------------------------------------------

    private static bool BoardShown(IRenderedComponent<TwentyFour> page) =>
        !page.Find("#tf-board-body").HasAttribute("hidden");

    [Fact]
    public void The_board_folds_to_its_title_and_opens_again_and_the_browser_is_told_which()
    {
        var page = Render<TwentyFour>();
        Assert.True(BoardShown(page));
        Assert.Equal("true", page.Find("button.tf-board-toggle").GetAttribute("aria-expanded"));

        page.Find("button.tf-board-toggle").Click();

        Assert.False(BoardShown(page));
        Assert.Equal("false", page.Find("button.tf-board-toggle").GetAttribute("aria-expanded"));
        Assert.Contains("tf-board-closed", page.Find(".tf-board").ClassList);
        Assert.Equal(true, JSInterop.Invocations["oadTwentyFour.setBoardHidden"].Last().Arguments[0]);

        page.Find("button.tf-board-toggle").Click();

        Assert.True(BoardShown(page));
        Assert.DoesNotContain("tf-board-closed", page.Find(".tf-board").ClassList);
        Assert.Equal(false, JSInterop.Invocations["oadTwentyFour.setBoardHidden"].Last().Arguments[0]);
    }

    private static bool RulesShown(IRenderedComponent<TwentyFour> page) => !page.Find("#tf-rules-body").HasAttribute("hidden");

    [Fact]
    public void The_rules_fold_to_the_games_row_and_open_again_and_the_browser_is_told()
    {
        var page = Render<TwentyFour>();
        var toggle = () => page.Find("button.tf-rules-toggle");
        Assert.True(RulesShown(page));
        Assert.Equal("true", toggle().GetAttribute("aria-expanded"));
        Assert.Equal("tf-rules-body", toggle().GetAttribute("aria-controls"));
        Assert.Equal("Rules", toggle().TextContent.Trim());
        Assert.Contains("Make 24 from all four numbers", page.Find("#tf-rules-body").TextContent);

        toggle().Click();

        Assert.False(RulesShown(page));
        Assert.Contains("tf-rules-hidden", page.Find(".tf-rules-box").ClassList);
        Assert.Equal("false", toggle().GetAttribute("aria-expanded"));
        Assert.Equal(2, page.FindAll(".tf-rules-head .tf-modes a").Count);   // the games still a click away
        Assert.Equal(true, JSInterop.Invocations["oadTwentyFour.setRulesHidden"].Last().Arguments[0]);

        toggle().Click();

        Assert.True(RulesShown(page));
        Assert.DoesNotContain("tf-rules-hidden", page.Find(".tf-rules-box").ClassList);
        Assert.Equal(false, JSInterop.Invocations["oadTwentyFour.setRulesHidden"].Last().Arguments[0]);
    }

    [Fact]
    public void Rules_folded_last_time_start_folded()
    {
        JSInterop.Setup<string>("oadTwentyFour.rulesFold").SetResult("hidden");

        var page = Render<TwentyFour>();

        Assert.False(RulesShown(page));
        Assert.Equal("false", page.Find("button.tf-rules-toggle").GetAttribute("aria-expanded"));
    }

    /// <summary>
    /// A phone that has never said starts with the rules folded to the first line, by the script in
    /// the page's head, so a newcomer has the cards on the first screen (first-time-visitor review,
    /// 2026-12-16). The live page takes the fold from there, and Rules opens them all; the browser is
    /// told, so they're open next time.
    /// </summary>
    [Fact]
    public void Rules_folded_to_the_first_line_as_the_page_loaded_stay_so_and_Rules_opens_them()
    {
        JSInterop.Setup<string>("oadTwentyFour.rulesFold").SetResult("first");
        var page = Render<TwentyFour>();
        var toggle = () => page.Find("button.tf-rules-toggle");

        Assert.Contains("tf-rules-first", page.Find(".tf-rules-box").ClassList);
        Assert.DoesNotContain("tf-rules-hidden", page.Find(".tf-rules-box").ClassList);
        Assert.True(RulesShown(page));   // the first line is in them
        Assert.Contains("Make 24 from all four numbers", page.Find("#tf-rules-body .tf-lead").TextContent);
        Assert.Equal("false", toggle().GetAttribute("aria-expanded"));

        toggle().Click();

        Assert.True(RulesShown(page));
        Assert.DoesNotContain("tf-rules-first", page.Find(".tf-rules-box").ClassList);
        Assert.Equal("true", toggle().GetAttribute("aria-expanded"));
        Assert.Equal(false, JSInterop.Invocations["oadTwentyFour.setRulesHidden"].Last().Arguments[0]);

        toggle().Click();

        Assert.False(RulesShown(page));
        Assert.Equal(true, JSInterop.Invocations["oadTwentyFour.setRulesHidden"].Last().Arguments[0]);
    }

    private static string TwentyFourCss() =>
        File.ReadAllText(Path.Combine(RepoFiles.Root, "OneADay", "Components", "Pages", "TwentyFour.razor.css"));

    private static string TwentyFourScript() => File.ReadAllText(Path.Combine(RepoFiles.Wwwroot, "js", "twentyfour.js"));

    /// <summary>The script in the page's head that puts the rules' fold on, from App.razor.</summary>
    private static (string Script, string Head) HeadScript()
    {
        var app = RepoFiles.AppRazor();
        var head = app[..app.IndexOf("</head>", StringComparison.Ordinal)];
        var script = Regex.Match(head, @"<script>(.*?)</script>", RegexOptions.Singleline);
        Assert.True(script.Success, "no script in the page's head");
        return (script.Groups[1].Value, head);
    }

    /// <summary>
    /// The fold a browser left is put on in the page's head, ahead of the stylesheets, so it's on
    /// before any of the page is drawn. From the script at the end of the page, the rules drew open
    /// and then shut, and the cards jumped up (first-time-visitor review, 2026-12-16).
    /// </summary>
    [Fact]
    public void The_rules_fold_is_put_on_in_the_pages_head_before_anything_is_drawn()
    {
        var (script, head) = HeadScript();

        Assert.Contains("localStorage.getItem('oad-24-rules-hidden-2')", script);
        Assert.Matches(@"fold === 'yes'\)\s*\{\s*root\.add\('oad-24-rules-hidden'\);", script);
        Assert.Matches(@"fold !== 'no' && window\.matchMedia\('\(max-width: 600px\)'\)\.matches\)\s*\{\s*root\.add\('oad-24-rules-first'\);", script);
        Assert.True(head.IndexOf(script, StringComparison.Ordinal) < head.IndexOf("<link rel=\"stylesheet\"", StringComparison.Ordinal),
            "a script after a stylesheet waits for it");
        Assert.DoesNotContain("oad-24-rules-hidden-2", RepoFiles.AppRazor()[RepoFiles.AppRazor().IndexOf("</head>", StringComparison.Ordinal)..]);
    }

    /// <summary>
    /// The head script, the stylesheet and twentyfour.js agree: the classes the script puts on are
    /// what the stylesheet folds by and what the page reads back, and Rules keeps both answers under
    /// the name the script reads, so rules opened on a phone stay open.
    /// </summary>
    [Fact]
    public void The_head_script_the_stylesheet_and_the_game_script_name_the_same_fold()
    {
        var css = TwentyFourCss();
        var game = TwentyFourScript();

        Assert.Contains(":root.oad-24-rules-hidden .tf-rules-body", css);
        Assert.Contains("root.contains('oad-24-rules-hidden') ? 'hidden'", game);
        Assert.Contains("root.contains('oad-24-rules-first') ? 'first'", game);
        Assert.Contains("root.remove('oad-24-rules-first')", game);
        Assert.Contains("localStorage.setItem('oad-24-rules-hidden-2', hidden ? 'yes' : 'no')", game);
        Assert.DoesNotContain("classList.toggle('oad-24-rules-hidden', window.oadTwentyFour", game);
    }

    /// <summary>
    /// Folded to the first line, by the page's class once it's live and the root's before, only the
    /// first line shows, and in Blitz what a game scores, which nothing else says before Go.
    /// </summary>
    [Theory]
    [InlineData(".tf-rules-first .tf-rules-body")]
    [InlineData(":root.oad-24-rules-first .tf-rules-body")]
    public void Folded_to_the_first_line_only_it_and_Blitzs_scoring_show(string folded)
    {
        var css = TwentyFourCss();

        Assert.Matches(Regex.Escape(folded) + @" > :not\(\.tf-lead\):not\(\.tf-blitz-rules\)[^{]*\{\s*display:\s*none;", css);
        Assert.Contains(":root.oad-24-rules-first .tf-rules-toggle .tf-chevron", css);
        Assert.Contains(".tf-rules-first .tf-chevron", css);
    }

    [Fact]
    public void A_browser_that_cant_say_starts_with_the_rules_showing_and_still_folds_them()
    {
        JSInterop.Setup<string>("oadTwentyFour.rulesFold").SetException(new JSException("storage is off"));
        JSInterop.SetupVoid("oadTwentyFour.setRulesHidden", _ => true).SetException(new JSException("storage is off"));

        var page = Render<TwentyFour>();
        Assert.True(RulesShown(page));

        page.Find("button.tf-rules-toggle").Click();

        Assert.False(RulesShown(page));
    }

    /// <summary>The cards on the table, as dealt.</summary>
    private static int[] HandShown(IRenderedComponent<TwentyFour> page) =>
        page.FindAll(".tf-hand-cards .tf-pip").Select(pip => int.Parse(pip.TextContent.Trim())).ToArray();

    /// <summary>
    /// Opened at its address, the page is made twice, by the server as the HTML the browser shows
    /// first and again once it's live, and the live copy plays the hand the first one dealt: the
    /// player may already have started on it (first-time-visitor review, 2026-12-16: 2 3 1 7 became
    /// 8 4 1 8 about a second in, three loads out of three).
    /// </summary>
    [Fact]
    public void The_live_page_plays_the_hand_the_page_was_first_drawn_with()
    {
        var pageState = AddBunitPersistentComponentState();
        var first = Render<TwentyFour>();
        Deal(first, 2, 3, 1, 7);

        pageState.TriggerOnPersisting();
        var live = Render<TwentyFour>();

        Assert.Equal([2, 3, 1, 7], HandShown(live));
        Assert.Equal([2, 3, 1, 7], Services.GetRequiredService<CurrentTeaserContext>().Hand);   // Report an issue names it
        Solve(live, "7 * 3 + 2 + 1");
        Assert.Equal("1", Run(live));   // it's the hand in play, not just the one on show
    }

    /// <summary>Anything but four cards from 1 to 10 carried over is dealt afresh.</summary>
    [Theory]
    [InlineData(new[] { 2, 3, 1 })]
    [InlineData(new[] { 2, 3, 1, 7, 7 })]
    [InlineData(new[] { 0, 3, 1, 7 })]
    [InlineData(new[] { 2, 3, 1, 11 })]
    public void Anything_carried_over_but_a_hand_is_dealt_afresh(int[] carried)
    {
        var pageState = AddBunitPersistentComponentState();
        pageState.Persist(TwentyFour.DealtHandKey, carried);

        var cards = HandShown(Render<TwentyFour>());

        Assert.Equal(TwentyFourGame.HandSize, cards.Length);
        Assert.All(cards, card => Assert.InRange(card, TwentyFourGame.LowestCard, TwentyFourGame.HighestCard));
    }

    [Fact]
    public void A_board_folded_last_time_starts_folded()
    {
        JSInterop.Setup<bool>("oadTwentyFour.boardHidden").SetResult(true);

        var page = Render<TwentyFour>();

        Assert.False(BoardShown(page));
        Assert.Equal("false", page.Find("button.tf-board-toggle").GetAttribute("aria-expanded"));
    }

    [Fact]
    public void A_browser_that_cant_say_starts_with_the_board_open_and_still_folds_it()
    {
        JSInterop.Setup<bool>("oadTwentyFour.boardHidden").SetException(new JSException("storage is off"));
        JSInterop.SetupVoid("oadTwentyFour.setBoardHidden", _ => true).SetException(new JSException("storage is off"));

        var page = Render<TwentyFour>();
        Assert.True(BoardShown(page));

        page.Find("button.tf-board-toggle").Click();

        Assert.False(BoardShown(page));
    }

    // ---- on a laptop -----------------------------------------------------------------
    //
    // From 1100px the board sits beside the game, so the page fits a laptop's window (PRD 09).
    // The stylesheet folds the rules marked tf-more and hides the parts marked for a phone; these
    // tests hold what it relies on in the markup.

    private static string Normalised(AngleSharp.Dom.IElement e) => Regex.Replace(e.TextContent, @"\s+", " ").Trim();

    [Fact]
    public void Folded_on_a_laptop_the_rules_still_say_what_to_do_and_that_not_every_hand_can_make_24()
    {
        // "Not every hand can make 24" came from players' frustration (feedback, 2026-10-07), so
        // it never folds away.
        var rules = Render<TwentyFour>().Find(".tf-rules-box");

        var shown = rules.QuerySelectorAll("p:not(.tf-more)").Select(Normalised).ToArray();
        var folded = rules.QuerySelectorAll("p.tf-more").Select(Normalised).ToArray();

        Assert.Equal(2, shown.Length);
        Assert.StartsWith("Make 24 from all four numbers", shown[0]);
        Assert.EndsWith("drag one card onto another, or tap two.", shown[0]);
        Assert.StartsWith("Not every hand can make 24.", shown[1]);
        Assert.Equal(4, folded.Length);
        Assert.StartsWith("Each number must be used exactly once.", folded[0]);
        Assert.StartsWith("Two cards and an operation become one card holding the result.", folded[1]);
        Assert.Contains("Enter picks a card", folded[1]);
        Assert.EndsWith("Or type your answer and press Submit.", folded[1]);
        Assert.StartsWith("Each hand you solve", folded[2]);
        Assert.StartsWith("For example", folded[3]);
    }

    // ---- the first line says how to combine cards (author's request, 2026-12-08) ---------------
    //
    // New players don't read on, and returning ones skip what they know, so dragging one card onto
    // another is in the line that never folds under How to play, starting "New:" for a while.

    /// <summary>The first line, read at this moment, Pacific time.</summary>
    private string FirstLineAt(DateTimeOffset now)
    {
        Services.AddSingleton<TimeProvider>(new ManualClock { Now = now });
        return Normalised(Render<TwentyFour>().Find("p.tf-lead"));
    }

    [Fact]
    public void Until_January_5_the_first_line_says_dragging_is_new()
    {
        // 23:59 on January 4 in California is 07:59 on the 5th in UTC.
        var line = FirstLineAt(new DateTimeOffset(2027, 1, 5, 7, 59, 0, TimeSpan.Zero));

        Assert.Equal("Make 24 from all four numbers, using only + − × ÷ and parentheses. "
                     + "New: drag one card onto another, or tap two.", line);
    }

    [Fact]
    public void From_January_5_it_just_says_how()
    {
        var line = FirstLineAt(new DateTimeOffset(2027, 1, 5, 8, 0, 0, TimeSpan.Zero));

        Assert.Equal("Make 24 from all four numbers, using only + − × ÷ and parentheses. "
                     + "Drag one card onto another, or tap two.", line);
    }

    [Fact]
    public void The_New_tag_stands_out_on_its_own()
    {
        Services.AddSingleton<TimeProvider>(new ManualClock { Now = new DateTimeOffset(2026, 12, 8, 20, 0, 0, TimeSpan.Zero) });

        var tag = Render<TwentyFour>().Find("p.tf-lead strong.tf-new");

        Assert.Equal("New:", tag.TextContent);
        Assert.Null(tag.Closest(".tf-more"));
    }

    [Fact]
    public void How_to_play_opens_the_folded_rules_and_Show_less_folds_them_again()
    {
        var page = Render<TwentyFour>();

        Assert.DoesNotContain("tf-rules-open", page.Find(".tf-rules-box").ClassList);
        Assert.Equal("false", page.Find("button.tf-how").GetAttribute("aria-expanded"));
        Assert.Equal("How to play", page.Find("button.tf-how").TextContent.Trim());

        page.Find("button.tf-how").Click();

        Assert.Contains("tf-rules-open", page.Find(".tf-rules-box").ClassList);
        Assert.Equal("true", page.Find("button.tf-how").GetAttribute("aria-expanded"));
        Assert.Equal("Show less", page.Find("button.tf-how").TextContent.Trim());

        page.Find("button.tf-how").Click();

        Assert.DoesNotContain("tf-rules-open", page.Find(".tf-rules-box").ClassList);
        Assert.Equal("How to play", page.Find("button.tf-how").TextContent.Trim());
    }

    [Fact]
    public void How_to_play_names_every_paragraph_it_opens()
    {
        // They're before it in the page as well as after, so a screen reader needs telling where
        // they are (cold review, 2026-10-30).
        var page = Render<TwentyFour>();

        var controlled = page.Find("button.tf-how").GetAttribute("aria-controls")!.Split(' ');
        var folded = page.FindAll(".tf-rules-box p.tf-more").Select(p => p.Id).ToArray();

        Assert.Equal(4, folded.Length);
        Assert.Equal(folded, controlled);
    }

    [Fact]
    public void Once_a_hand_is_over_a_laptop_deals_the_next_from_where_the_buttons_were()
    {
        var page = Dealt(1, 1, 1, 1);
        Assert.Empty(page.FindAll(".tf-next-here"));
        Assert.DoesNotContain("tf-buttons-over", page.Find(".tf-buttons").ClassList);

        page.Find("button.tf-call").Click();

        Assert.Contains("tf-buttons-over", page.Find(".tf-buttons").ClassList);
        var answerBox = page.Find("input.tf-input").Closest(".oad-box")!;
        Assert.NotNull(answerBox.QuerySelector(".tf-next-here button.tf-next"));
        Assert.NotNull(answerBox.QuerySelector(".tf-next-here .tf-next-hint"));
        // A phone's own box is still there, for the stylesheet to show there instead.
        Assert.Single(page.FindAll(".tf-next-box button.tf-next"));

        page.Find(".tf-next-here button.tf-next").Click();

        Assert.Empty(page.FindAll(".tf-next-here"));
        Assert.Empty(page.FindAll(".tf-next-box"));
        Assert.DoesNotContain("tf-buttons-over", page.Find(".tf-buttons").ClassList);
        Assert.False(page.Find("input.tf-input").HasAttribute("disabled"));
    }

    [Fact]
    public void The_parts_the_laptop_grid_places_are_the_pages_own_children()
    {
        // The grid places .tf-page's children: the banner across the top, the board on the right,
        // the rest down the left. Wrapped in anything, a part would lose its place.
        var page = Render<TwentyFour>().Find(".tf-page");

        Assert.Contains("oad-banner", page.Children[0].ClassList);
        Assert.Contains("tf-rules-box", page.Children[1].ClassList);
        Assert.Contains("tf-board", page.Children[^1].ClassList);
    }

    protected override void Dispose(bool disposing)
    {
        _env.Dispose();
        base.Dispose(disposing);
    }
}
