using System.Reflection;
using System.Text.RegularExpressions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using OneADay.Components.Pages;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// Combining cards on the Twenty Four page (PRD 07, "Combining cards"): pick two cards, by tap,
/// click, drag or keyboard, and an operation, and they become one card, exactly, until one is
/// left and judged by the same check as a typed answer. The cards and the answer box are one
/// answer: a combine writes its working into the box, and typing puts the cards back as dealt.
/// Undo, Start over, and the server holding the cards.
/// </summary>
public class TwentyFourCardsPageTests : BunitContext
{
    private readonly TestEnvironment _env = new();
    private readonly InMemoryPlayerStorage _player = new();
    private readonly ManualClock _clock = new();
    private readonly TwentyFourBoard _board;
    private readonly MetricsStore _metrics;

    public TwentyFourCardsPageTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        _metrics = Services.AddMetrics(_env);
        Services.AddScoped<CurrentTeaserContext>();
        Services.AddSingleton<TimeProvider>(_clock);
        _board = Services.AddTwentyFour(_env, _player);
    }

    private static readonly FieldInfo HandField =
        typeof(TwentyFour).GetField("_hand", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private IRenderedComponent<TwentyFour> Dealt(params int[] hand)
    {
        var page = Render<TwentyFour>();
        Deal(page, hand);
        return page;
    }

    private static void Deal(IRenderedComponent<TwentyFour> page, params int[] hand)
    {
        HandField.SetValue(page.Instance, hand);
        page.Render();
    }

    private static int[] HandOnTable(IRenderedComponent<TwentyFour> page) => (int[])HandField.GetValue(page.Instance)!;

    private static AngleSharp.Dom.IElement Card(IRenderedComponent<TwentyFour> page, int at) =>
        page.FindAll(".tf-hand-cards button.tf-card")[at];

    /// <summary>The cards on the table as a screen reader hears them, "8", "8 over 3", leaving out whether they're picked.</summary>
    private static string[] Cards(IRenderedComponent<TwentyFour> page) =>
        page.FindAll(".tf-hand-cards button.tf-card").Select(c => c.GetAttribute("aria-label")!.Split(", picked")[0]).ToArray();

    /// <summary>The page's own reference for the card in each place.</summary>
    private static ElementReference[] CardRefs(IRenderedComponent<TwentyFour> page) =>
        (ElementReference[])typeof(TwentyFour).GetField("_cardButtons", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(page.Instance)!;

    /// <summary>What the page has given the focus, in order.</summary>
    private string[] Focused() =>
        JSInterop.Invocations.Where(i => i.Identifier == "Blazor._internal.domWrapper.focus")
            .Select(i => ((ElementReference)i.Arguments[0]!).Id).ToArray();

    private static bool[] Picked(IRenderedComponent<TwentyFour> page) =>
        page.FindAll(".tf-hand-cards button.tf-card").Select(c => c.GetAttribute("aria-pressed") == "true").ToArray();

    /// <summary>The badge on each card: "1" on the first picked, "2" on the second, "" on the rest.</summary>
    private static string[] Order(IRenderedComponent<TwentyFour> page) =>
        page.FindAll(".tf-hand-cards button.tf-card")
            .Select(c => c.QuerySelector(".tf-pick-order")?.TextContent ?? "").ToArray();

    private static bool[] Dimmed(IRenderedComponent<TwentyFour> page) =>
        page.FindAll(".tf-hand-cards button.tf-card").Select(c => c.ClassList.Contains("tf-card-used")).ToArray();

    private static AngleSharp.Dom.IElement Op(IRenderedComponent<TwentyFour> page, string name) =>
        page.FindAll("button.tf-op").Single(b => b.GetAttribute("aria-label") == name);

    private static AngleSharp.Dom.IElement Key(IRenderedComponent<TwentyFour> page, string name) =>
        page.FindAll("button.tf-key-symbol").Single(b => b.GetAttribute("aria-label") == name);

    /// <summary>Picks the two cards at these places, then the operation.</summary>
    private static void Combine(IRenderedComponent<TwentyFour> page, int first, int second, string operation)
    {
        Card(page, first).Click();
        Card(page, second).Click();
        Op(page, operation).Click();
    }

    private static string Answer(IRenderedComponent<TwentyFour> page) =>
        page.Find("input.tf-input").GetAttribute("value") ?? "";

    private static string Text(IRenderedComponent<TwentyFour> page, string selector) =>
        Regex.Replace(page.Find(selector).TextContent, @"\s+", " ").Trim();

    private static string Message(IRenderedComponent<TwentyFour> page) => Text(page, ".tf-message");
    private static string Run(IRenderedComponent<TwentyFour> page) => Text(page, ".tf-run strong");

    private static bool Disabled(AngleSharp.Dom.IElement e) => e.HasAttribute("disabled");

    /// <summary>Calls a handler the way a forged event would, then renders.</summary>
    private static async Task CallAnyway(IRenderedComponent<TwentyFour> page, string method, params object[] args)
    {
        var handler = typeof(TwentyFour).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException($"'{method}' not found on TwentyFour. Was it renamed?");
        await page.InvokeAsync(async () =>
        {
            if (handler.Invoke(page.Instance, args) is Task task)
            {
                await task;
            }
        });
        page.Render();
    }

    /// <summary>Today's Twenty Four counts, all nought before anything's been counted.</summary>
    private TwentyFourCounts Today =>
        _metrics.Read().Days.GetValueOrDefault(MetricsData.Key(AppTime.Today))?.TwentyFour ?? new TwentyFourCounts();

    private int Celebrations => JSInterop.Invocations["oadCelebrate"].Count;

    // ---- cards and typing, together --------------------------------------------------

    [Fact]
    public void The_cards_and_the_answer_box_are_both_there_with_no_switch_between_them()
    {
        var page = Dealt(3, 10, 1, 7);

        Assert.Equal(["3", "10", "1", "7"], Cards(page));
        Assert.All(page.FindAll(".tf-hand-cards .tf-card"), c => Assert.Equal("BUTTON", c.TagName));
        Assert.Single(page.FindAll("input.tf-input"));
        Assert.Single(page.FindAll("button.oad-btn-green"));   // Submit
        Assert.Equal(["+", "−", "×", "÷"], page.FindAll("button.tf-op").Select(b => b.TextContent.Trim()));
        Assert.Equal(["plus", "minus", "times", "divided by"], page.FindAll("button.tf-op").Select(b => b.GetAttribute("aria-label")));
        Assert.Equal(4, page.FindAll("button.tf-key-number").Count);   // the touch keypad
        Assert.Empty(page.FindAll(".tf-ways, button.tf-use-cards, button.tf-use-typing"));
        Assert.Equal("Your answer:", Text(page, "h2#tf-answer-label"));
        Assert.Equal("Type, or pick cards", page.Find("input.tf-input").GetAttribute("placeholder"));
    }

    [Fact]
    public void A_combine_writes_its_working_into_the_box()
    {
        var page = Dealt(3, 3, 8, 8);

        Combine(page, 2, 1, "divided by");
        Assert.Equal("8 ÷ 3", Answer(page));
        Combine(page, 0, 1, "minus");
        Assert.Equal("3 − 8 ÷ 3", Answer(page));
    }

    [Fact]
    public void Typing_after_a_combine_puts_the_cards_back_as_dealt_dimming_as_typed()
    {
        // Start with the cards, finish by typing: what's in the box stays, the cards follow it.
        var page = Dealt(6, 6, 6, 6);
        Combine(page, 0, 1, "plus");   // 12 6 6, and "6 + 6" in the box
        Card(page, 0).Click();

        page.Find("input.tf-input").Input("6 + 6 + 6");

        Assert.Equal(["6", "6", "6", "6"], Cards(page));
        Assert.Equal([true, true, true, false], Dimmed(page));
        Assert.Equal([false, false, false, false], Picked(page));
        Assert.Empty(page.FindAll(".tf-start-over"));   // nothing combined now
        Assert.Single(page.FindAll(".tf-undo"));        // but the combines can come back

        page.Find("input.tf-input").Input("6 + 6 + 6 + 6");
        page.Find("button.oad-btn-green").Click();
        Assert.Equal("Correct! 6 + 6 + 6 + 6 = 24. That starts a run.", Message(page));
    }

    [Fact]
    public void Typing_lets_go_of_a_picked_card_so_the_operations_type_again()
    {
        var page = Dealt(8, 1, 3, 2);
        Card(page, 0).Click();

        page.Find("input.tf-input").Input("8");
        Op(page, "times").Click();

        Assert.Equal([false, false, false, false], Picked(page));
        Assert.Equal("8 ×", Answer(page));
    }

    [Fact]
    public void Undo_after_typing_brings_the_combined_cards_back()
    {
        // Both play-testers lost their combines to an operation pressed with no card picked
        // (author's decision, 2026-12-06: Undo brings them back).
        var page = Dealt(10, 4, 2, 2);
        Combine(page, 0, 1, "minus");   // 6 2 2
        Combine(page, 1, 2, "times");   // 6 4

        Op(page, "times").Click();      // nothing picked: it types, and the cards go back as dealt
        Assert.Equal("2 × 2 ×", Answer(page));
        Assert.Equal(["10", "4", "2", "2"], Cards(page));

        page.Find("button.tf-undo").Click();
        Assert.Equal(["6", "4"], Cards(page));
        Assert.Equal("2 × 2", Answer(page));
        page.Find("button.tf-undo").Click();   // and on back through the combines
        Assert.Equal(["6", "2", "2"], Cards(page));
        Assert.Equal("10 − 4", Answer(page));
    }

    [Fact]
    public async Task Submit_is_greyed_while_cards_are_combined_and_refused_if_sent()
    {
        // The box holds only the latest working, and the last card is judged by itself (author's
        // decision, 2026-12-06: Submit judged the part and always failed).
        var page = Dealt(6, 6, 6, 6);
        Combine(page, 0, 1, "plus");    // 12 6 6

        Assert.True(Disabled(page.Find("button.oad-btn-green")));
        await CallAnyway(page, "Submit");
        page.Find("input.tf-input").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        Assert.Empty(page.FindAll(".tf-message"));
        Assert.Equal(["12", "6", "6"], Cards(page));

        page.Find("input.tf-input").Input("6 + 6 + 6 + 6");   // typing takes over: Submit's back
        Assert.False(Disabled(page.Find("button.oad-btn-green")));
        page.Find("button.oad-btn-green").Click();
        Assert.Equal("Correct! 6 + 6 + 6 + 6 = 24. That starts a run.", Message(page));
    }

    [Fact]
    public void A_keypad_tap_after_a_combine_carries_on_from_its_working()
    {
        var page = Dealt(6, 6, 6, 6);
        Combine(page, 0, 1, "plus");

        page.FindAll("button.tf-key-number").First(b => !Disabled(b)).Click();

        Assert.Equal(["6", "6", "6", "6"], Cards(page));
        Assert.Equal("6 + 6 6", Answer(page));   // two numbers in a row stay apart, as ever
    }

    [Fact]
    public void The_keypads_delete_after_a_combine_takes_back_from_its_working()
    {
        var page = Dealt(6, 6, 6, 6);
        Combine(page, 0, 1, "plus");

        page.Find("button.tf-key-delete").Click();

        Assert.Equal(["6", "6", "6", "6"], Cards(page));
        Assert.Equal("6 +", Answer(page));
    }

    [Fact]
    public void Dimming_follows_the_typed_answer_only_while_nothing_is_combined()
    {
        // A combine's working is in the box, but the cards on the table are what it made.
        var page = Dealt(9, 4, 9, 2);
        page.Find("input.tf-input").Input("9 + 4");
        Assert.Equal([true, true, false, false], Dimmed(page));

        Combine(page, 2, 3, "times");

        Assert.Equal("9 × 2", Answer(page));
        Assert.Equal([false, false, false], Dimmed(page));
    }

    [Fact]
    public void With_no_card_picked_an_operation_types_itself_into_the_box()
    {
        var page = Dealt(8, 1, 3, 2);
        page.Find("input.tf-input").Input("8");
        Assert.All(page.FindAll("button.tf-op, button.tf-key-symbol"), b => Assert.False(Disabled(b)));

        Op(page, "times").Click();
        Key(page, "minus").Click();   // the keypad's do the same

        Assert.Equal("8 × −", Answer(page));
        Assert.Equal(["8", "1", "3", "2"], Cards(page));
    }

    [Fact]
    public void With_a_card_picked_the_keypads_operation_is_for_the_cards()
    {
        var page = Dealt(8, 1, 3, 2);
        Card(page, 0).Click();
        Card(page, 2).Click();

        Key(page, "times").Click();

        Assert.Equal(["1", "24", "2"], Cards(page));
        Assert.Equal("8 × 3", Answer(page));
    }

    [Fact]
    public void The_operation_picked_shows_on_its_button_and_its_keypad_key()
    {
        var page = Dealt(8, 1, 3, 2);
        Assert.Null(Key(page, "times").GetAttribute("aria-pressed") is "true" ? "pressed" : null);

        Card(page, 0).Click();
        Key(page, "times").Click();

        foreach (var shown in new[] { Op(page, "times"), Key(page, "times") })
        {
            Assert.Equal("true", shown.GetAttribute("aria-pressed"));
            Assert.Contains("tf-op-on", shown.ClassList);
        }
        Assert.Equal("false", Key(page, "plus").GetAttribute("aria-pressed"));
        Assert.DoesNotContain("tf-op-on", Key(page, "plus").ClassList);
        Assert.Null(Key(page, "open bracket").GetAttribute("aria-pressed"));   // not an operation
    }

    [Fact]
    public void Combining_after_typing_replaces_the_box_and_Undo_puts_the_typing_back()
    {
        var page = Dealt(8, 1, 3, 2);
        page.Find("input.tf-input").Input("(8 −");

        Combine(page, 0, 2, "minus");
        Assert.Equal("8 − 3", Answer(page));
        Combine(page, 1, 2, "times");   // 5 × 2
        Assert.Equal("(8 − 3) × 2", Answer(page));

        page.Find("button.tf-undo").Click();
        Assert.Equal("8 − 3", Answer(page));
        page.Find("button.tf-undo").Click();
        Assert.Equal("(8 −", Answer(page));   // as typed
        Assert.Equal(["8", "1", "3", "2"], Cards(page));
    }

    // ---- picking and combining ---------------------------------------------------------

    [Fact]
    public void A_dealt_card_keeps_its_suit_and_a_made_one_has_none()
    {
        var page = Dealt(9, 4, 9, 2);
        Assert.Equal(["tf-card-black", "tf-card-red", "tf-card-black", "tf-card-red"],
            page.FindAll(".tf-hand-cards button.tf-card").Select(c => c.ClassList.First(k => k is "tf-card-black" or "tf-card-red")));
        Assert.Equal("♥", Card(page, 1).QuerySelector(".tf-suit")!.TextContent);

        Combine(page, 1, 3, "times");

        var made = Card(page, 2);
        Assert.Contains("tf-card-made", made.ClassList);
        Assert.Empty(made.QuerySelectorAll(".tf-rank"));
        Assert.Equal("4 × 2", made.GetAttribute("title"));   // how it was made, on hover
        Assert.Equal("♣", Card(page, 1).QuerySelector(".tf-suit")!.TextContent);   // the second 9 keeps its own
    }

    [Fact]
    public void Two_cards_and_an_operation_make_one_card_in_the_second_cards_place()
    {
        var page = Dealt(8, 1, 3, 2);

        Card(page, 0).Click();
        Assert.Equal([true, false, false, false], Picked(page));
        Assert.Equal(["1", "", "", ""], Order(page));
        Card(page, 2).Click();
        Assert.Equal(["1", "", "2", ""], Order(page));
        Assert.Equal(["8, picked first", "1", "3, picked second", "2"],   // the badges, for a screen reader
            page.FindAll(".tf-hand-cards button.tf-card").Select(c => c.GetAttribute("aria-label")));
        Op(page, "minus").Click();

        Assert.Equal(["1", "5", "2"], Cards(page));
        Assert.Equal([false, false, false], Picked(page));
        Assert.Equal(["", "", ""], Order(page));
    }

    [Fact]
    public void The_operation_can_come_between_the_cards_as_it_would_be_said()
    {
        var page = Dealt(8, 1, 3, 2);

        Card(page, 2).Click();
        Op(page, "minus").Click();
        Assert.Equal("true", Op(page, "minus").GetAttribute("aria-pressed"));
        Assert.Equal("", Answer(page));   // for the cards, not typed
        Card(page, 0).Click();

        Assert.Equal(["minus 5", "1", "2"], Cards(page));   // 3 − 8, where the 8 was
        Assert.Equal("3 − 8", Answer(page));
    }

    [Fact]
    public void A_card_dragged_onto_another_picks_both_the_dragged_one_first()
    {
        var page = Dealt(8, 1, 3, 2);

        Card(page, 2).DragStart();
        Card(page, 0).Drop();
        Card(page, 2).DragEnd();

        Assert.Equal(["2", "", "1", ""], Order(page));
        Op(page, "divided by").Click();
        Assert.Equal(["3 over 8", "1", "2"], Cards(page));
    }

    [Fact]
    public void A_card_dropped_on_itself_or_without_a_drag_picks_nothing()
    {
        var page = Dealt(8, 1, 3, 2);

        Card(page, 1).DragStart();
        Card(page, 1).Drop();
        Assert.Equal([false, false, false, false], Picked(page));

        Card(page, 1).DragEnd();
        Card(page, 2).Drop();   // nothing being dragged
        Assert.Equal([false, false, false, false], Picked(page));
    }

    [Fact]
    public void The_cards_can_be_dragged_and_dropped_on_until_the_hand_is_over()
    {
        // dragover's default refuses a drop, and drop's opens the text in Firefox: both prevented.
        var page = Dealt(6, 6, 6, 6);
        var card = Card(page, 0);
        Assert.Equal("true", card.GetAttribute("draggable"));
        Assert.True(card.HasAttribute("blazor:ondragover:preventdefault"));
        Assert.True(card.HasAttribute("blazor:ondrop:preventdefault"));

        page.Find("button.tf-call").Click();

        Assert.All(page.FindAll(".tf-hand-cards button.tf-card"), c => Assert.Equal("false", c.GetAttribute("draggable")));
    }

    [Fact]
    public void Picking_the_first_card_again_lets_go_of_both_the_second_just_it_and_another_takes_its_place()
    {
        var page = Dealt(8, 1, 3, 2);
        Card(page, 0).Click();
        Card(page, 1).Click();

        Card(page, 1).Click();
        Assert.Equal(["1", "", "", ""], Order(page));
        Card(page, 2).Click();
        Card(page, 3).Click();
        Assert.Equal(["1", "", "", "2"], Order(page));

        Card(page, 0).Click();
        Assert.Equal([false, false, false, false], Picked(page));
    }

    // ---- exact fractions, and a solve ------------------------------------------------

    [Fact]
    public void Three_three_eight_eight_solves_through_fractions_kept_exact_and_counts_like_a_typed_answer()
    {
        var page = Dealt(3, 3, 8, 8);

        Combine(page, 2, 1, "divided by");   // 8 ÷ 3
        var fraction = Card(page, 1);
        Assert.Equal("8 over 3", fraction.GetAttribute("aria-label"));
        Assert.Equal(("8", "3"), (fraction.QuerySelector(".tf-num")!.TextContent, fraction.QuerySelector(".tf-den")!.TextContent));
        Combine(page, 0, 1, "minus");        // 3 − 8/3
        Assert.Equal(["1 over 3", "8"], Cards(page));
        Assert.Empty(page.FindAll(".tf-message"));
        Assert.Equal(0, Celebrations);

        Combine(page, 1, 0, "divided by");   // 8 ÷ 1/3

        Assert.Equal(["24"], Cards(page));
        Assert.Equal("8 ÷ (3 − 8 ÷ 3)", Answer(page));
        Assert.Equal("Correct! 8 ÷ (3 − 8 ÷ 3) = 24. That starts a run.", Message(page));
        Assert.Contains("tf-correct", page.Find(".tf-message").ClassList);
        Assert.Equal("1", Run(page));
        Assert.Equal(1, Celebrations);
        Assert.Equal((1, 1), (Today.Players, Today.HandsSolved));
        Assert.Equal(2, page.FindAll("button.tf-next").Count);   // the round is over
    }

    [Fact]
    public async Task A_solved_hand_is_locked_on_the_server_too()
    {
        var page = Dealt(6, 6, 6, 6);
        Combine(page, 0, 1, "plus");
        Combine(page, 0, 1, "plus");
        Combine(page, 0, 1, "plus");

        Assert.Equal(["24"], Cards(page));
        Assert.All(page.FindAll(".tf-hand-cards button.tf-card, button.tf-op"), b => Assert.True(Disabled(b)));
        Assert.Empty(page.FindAll(".tf-undo, .tf-start-over"));
        Assert.Empty(page.FindAll(".tf-card.tf-card-used"));   // lit, not dimmed

        // What a client driving the live connection could still send.
        await CallAnyway(page, "Undo");
        await CallAnyway(page, "StartOver");
        await CallAnyway(page, "PickCard", 0);
        await CallAnyway(page, "DragStart", 0);
        await CallAnyway(page, "DropOn", 0);
        await CallAnyway(page, "Tap", "6");
        await page.InvokeAsync(() => typeof(TwentyFour).GetProperty("Typed", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(page.Instance, "6 + 6"));
        page.Render();
        Assert.Equal("6 + 6 + 6 + 6", Answer(page));
        Assert.Equal(["24"], Cards(page));
        Assert.Equal([false], Picked(page));
        Assert.Equal("1", Run(page));
        Assert.Equal(1, Today.HandsSolved);
    }

    [Fact]
    public void A_last_card_that_isnt_24_says_what_it_comes_to_exactly_and_leaves_the_run_alone()
    {
        var page = Dealt(1, 2, 3, 4);

        Combine(page, 0, 1, "divided by");   // 1 ÷ 2
        Combine(page, 0, 1, "times");        // 1/2 × 3
        Combine(page, 0, 1, "times");        // 3/2 × 4 = 6

        Assert.Equal("That comes to 6, not 24.", Message(page));
        Assert.Contains("tf-wrong", page.Find(".tf-message").ClassList);
        Assert.Equal("0", Run(page));
        Assert.Empty(page.FindAll("button.tf-next"));   // still in play: undo and try again
        Assert.Equal((1, 0), (Today.Players, Today.HandsSolved));   // a wrong answer, as if typed

        page.Find("button.tf-undo").Click();

        Assert.Empty(page.FindAll(".tf-message"));   // about a card that's gone
        Assert.Equal(["3 over 2", "4"], Cards(page));
        Assert.Equal("1 ÷ 2 × 3", Answer(page));
        Combine(page, 1, 0, "divided by");   // 4 ÷ 3/2
        Assert.Equal("That comes to 8/3, not 24.", Message(page));   // not 2.667

        page.Find("input.tf-input").Input("4 ÷ (1 ÷ 2 × 3) +");   // typing puts the cards back
        Assert.Empty(page.FindAll(".tf-message"));
    }

    [Fact]
    public void Dividing_by_zero_says_so_and_combines_nothing()
    {
        var page = Dealt(3, 3, 8, 8);
        Combine(page, 0, 1, "minus");   // 0

        Combine(page, 1, 0, "divided by");

        Assert.Equal("You can't divide by 0.", Message(page));
        Assert.Equal(["0", "8", "8"], Cards(page));
        Combine(page, 0, 1, "times");
        Assert.Empty(page.FindAll(".tf-message"));   // gone with the cards it was about
    }

    // ---- undo and start over ----------------------------------------------------------

    [Fact]
    public void Undo_and_Start_over_show_once_something_is_combined_and_take_it_back()
    {
        var page = Dealt(10, 4, 2, 2);
        Assert.Empty(page.FindAll(".tf-undo, .tf-start-over"));

        Combine(page, 0, 1, "minus");   // 6 2 2
        Combine(page, 0, 1, "times");   // 12 2
        Assert.Equal(["Undo", "Start over"], page.FindAll(".tf-card-undo button").Select(b => b.TextContent.Trim()));

        page.Find("button.tf-undo").Click();
        Assert.Equal(["6", "2", "2"], Cards(page));
        Assert.Equal("10 − 4", Answer(page));

        page.Find("button.tf-start-over").Click();
        Assert.Equal(["10", "4", "2", "2"], Cards(page));
        Assert.Equal("", Answer(page));   // as it was before the first combine
        Assert.Empty(page.FindAll(".tf-undo, .tf-start-over"));
    }

    [Fact]
    public void Start_over_puts_the_box_back_as_it_was_before_the_first_combine_on_these_cards()
    {
        var page = Dealt(8, 1, 3, 2);
        page.Find("input.tf-input").Input("(8 −");
        Combine(page, 0, 2, "minus");
        Combine(page, 1, 2, "times");   // (8 − 3) × 2, two combines on

        page.Find("button.tf-start-over").Click();
        Assert.Equal("(8 −", Answer(page));

        // Typing puts the cards back as dealt, so the combines after it start from what was typed.
        Combine(page, 0, 2, "minus");
        page.Find("input.tf-input").Input("8 − 3 +");
        Combine(page, 1, 3, "times");
        Assert.Equal("1 × 2", Answer(page));

        page.Find("button.tf-start-over").Click();
        Assert.Equal("8 − 3 +", Answer(page));
        Assert.Equal(["8", "1", "3", "2"], Cards(page));
    }

    [Fact]
    public void Undo_and_Start_over_let_go_of_any_picked_card()
    {
        var page = Dealt(10, 4, 2, 2);
        Combine(page, 0, 1, "minus");
        Card(page, 0).Click();

        page.Find("button.tf-undo").Click();
        Assert.Equal([false, false, false, false], Picked(page));

        Combine(page, 0, 1, "minus");
        Card(page, 0).Click();
        page.Find("button.tf-start-over").Click();
        Assert.Equal([false, false, false, false], Picked(page));
    }

    // ---- the keyboard --------------------------------------------------------------------

    [Fact]
    public void From_the_keyboard_the_symbols_pick_the_operation_Backspace_undoes_and_Escape_lets_go()
    {
        var page = Dealt(8, 1, 3, 2);
        Card(page, 0).Click();   // Enter or space on a focused card is a click
        Card(page, 2).Click();

        Card(page, 2).KeyDown(new KeyboardEventArgs { Key = "/" });
        Assert.Equal(["1", "8 over 3", "2"], Cards(page));

        Card(page, 0).Click();
        Card(page, 0).KeyDown(new KeyboardEventArgs { Key = "Escape" });
        Assert.Equal([false, false, false], Picked(page));

        Card(page, 0).KeyDown(new KeyboardEventArgs { Key = "Backspace" });
        Assert.Equal(["8", "1", "3", "2"], Cards(page));

        // 8 and 3, the made card in the 3's place, second on the table once the 8 has gone.
        foreach (var (key, made) in new[] { ("+", "11"), ("-", "5"), ("*", "24"), ("x", "24") })
        {
            Card(page, 0).Click();
            Card(page, 2).Click();
            Card(page, 2).KeyDown(new KeyboardEventArgs { Key = key });
            Assert.Equal(made, Cards(page)[1]);
            Card(page, 0).KeyDown(new KeyboardEventArgs { Key = "Backspace" });
        }

        // From an operation button too, where Tab goes after the cards.
        Card(page, 0).Click();
        Card(page, 2).Click();
        Op(page, "plus").KeyDown(new KeyboardEventArgs { Key = "-" });
        Assert.Equal(["1", "5", "2"], Cards(page));
        Op(page, "plus").KeyDown(new KeyboardEventArgs { Key = "Backspace" });
        Card(page, 0).Click();
        Op(page, "plus").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        Assert.Equal([false, false, false, false], Picked(page));

        // With no card picked, a symbol on a card is for that card, picked first; on an operation
        // button, it types, as its click does.
        Card(page, 1).KeyDown(new KeyboardEventArgs { Key = "+" });
        Assert.Equal(["", "1", "", ""], Order(page));
        Card(page, 3).Click();
        Assert.Equal(["8", "3", "3"], Cards(page));   // 1 + 2, in the 2's place
        Card(page, 0).KeyDown(new KeyboardEventArgs { Key = "Backspace" });
        Op(page, "plus").KeyDown(new KeyboardEventArgs { Key = "+" });
        Assert.Equal("+", Answer(page));
    }

    [Fact]
    public void From_the_keyboard_the_made_card_plays_on_and_the_combines_stay()
    {
        // A combine leaves the focus on the card it made; an operation pressed there is for that card.
        var page = Dealt(8, 1, 3, 2);
        Combine(page, 0, 2, "minus");   // 1 5 2

        Card(page, 1).KeyDown(new KeyboardEventArgs { Key = "*" });
        Card(page, 2).Click();

        Assert.Equal(["1", "10"], Cards(page));
        Assert.Equal("(8 − 3) × 2", Answer(page));
    }

    [Fact]
    public void When_Undo_and_Start_over_go_the_first_card_gets_the_focus()
    {
        var page = Dealt(10, 4, 2, 2);

        Combine(page, 2, 3, "plus");            // the made card, third: focused
        page.Find("button.tf-undo").Click();    // nothing combined now, so Undo has gone
        Combine(page, 2, 3, "plus");
        page.Find("button.tf-start-over").Click();

        var cards = CardRefs(page);
        Assert.Equal([cards[2].Id, cards[0].Id, cards[2].Id, cards[0].Id], Focused());
    }

    [Fact]
    public void After_a_combine_the_new_card_has_the_focus_so_the_keyboard_plays_on_from_it()
    {
        var page = Dealt(8, 1, 3, 2);

        Combine(page, 0, 2, "minus");

        // The page's own reference for the card in each place: the made card, 5, is in the second.
        var cards = (ElementReference[])typeof(TwentyFour)
            .GetField("_cardButtons", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(page.Instance)!;
        var invocation = JSInterop.VerifyFocusAsyncInvoke();
        var focused = (ElementReference)invocation.Arguments[0]!;
        Assert.Equal("5", Card(page, 1).GetAttribute("aria-label"));
        Assert.Equal(cards[1].Id, focused.Id);
        Assert.Equal(true, invocation.Arguments[1]);   // without scrolling the page under the player
    }

    // ---- what the server allows ----------------------------------------------------------

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    [InlineData(int.MaxValue)]
    public async Task A_card_that_isnt_on_the_table_picks_nothing(int at)
    {
        var page = Dealt(8, 1, 3, 2);

        await CallAnyway(page, "PickCard", at);
        await CallAnyway(page, "DragStart", at);
        await CallAnyway(page, "DropOn", 0);   // dragged from off the table
        await CallAnyway(page, "DragStart", 0);
        await CallAnyway(page, "DropOn", at);  // dropped off it

        Assert.Equal([false, false, false, false], Picked(page));
        Op(page, "plus").Click();
        Assert.Equal("+", Answer(page));   // nothing picked, even unseen: the button types

        // A key from a card that isn't there picks nothing, so types nothing either.
        await CallAnyway(page, "OnCardKey", new KeyboardEventArgs { Key = "+" }, at);
        Assert.Equal("+", Answer(page));
    }

    [Fact]
    public async Task An_operation_with_no_card_picked_combines_nothing_and_an_unknown_one_types_nothing()
    {
        var page = Dealt(8, 1, 3, 2);

        await CallAnyway(page, "PickOperation", CardOperation.Add);
        await CallAnyway(page, "Operate", (CardOperation)99);
        Assert.Equal("", Answer(page));
        Card(page, 0).Click();
        await CallAnyway(page, "PickOperation", (CardOperation)99);
        Card(page, 1).Click();

        Assert.Equal(["8", "1", "3", "2"], Cards(page));
        Assert.Equal(["1", "2", "", ""], Order(page));
    }

    [Fact]
    public void A_new_hand_starts_the_cards_and_the_box_afresh()
    {
        var page = Dealt(6, 6, 6, 6);
        page.Find("input.tf-input").Input("6 +");
        Combine(page, 0, 1, "plus");
        Card(page, 0).Click();

        page.Find("button.tf-pass").Click();

        Assert.Equal(HandOnTable(page).Select(n => n.ToString()), Cards(page));
        Assert.Equal([false, false, false, false], Picked(page));
        Assert.Equal("", Answer(page));
        Assert.Empty(page.FindAll(".tf-undo"));

        // Nothing of the last hand's box comes back: Start over on this one goes back to empty.
        Combine(page, 0, 1, "plus");
        page.Find("button.tf-start-over").Click();
        Assert.Equal("", Answer(page));
    }

    // ---- Impossible, with cards ----------------------------------------------------------

    [Theory]
    [InlineData(new[] { 3, 3, 8, 8 }, "It could be done.")]
    [InlineData(new[] { 1, 1, 1, 1 }, "Right, these four can't make 24. That starts a run.")]
    public async Task A_call_shows_the_four_cards_dealt_and_nothing_made_from_them(int[] hand, string said)
    {
        // The player can look at the cards and work it out, and a fraction they'd made shows nowhere.
        var page = Dealt(hand);
        Combine(page, 2, 1, "divided by");
        Card(page, 0).DragStart();   // a drag under way when the call goes in

        page.Find("button.tf-call").Click();

        Assert.Equal(said, Message(page));
        Assert.Equal(hand.Select(n => n.ToString()), Cards(page));
        Assert.Empty(page.FindAll(".tf-undo"));
        var text = page.Find(".tf-page").TextContent;
        Assert.DoesNotContain("/", text);
        if (TwentyFourGame.FindSolution(hand) is { } answer)
        {
            Assert.DoesNotContain(answer, text);
        }

        // Over on the server too: nothing picks or combines the cards now.
        await CallAnyway(page, "DropOn", 1);   // the drag that was under way
        await CallAnyway(page, "DragStart", 0);
        await CallAnyway(page, "DropOn", 1);
        await CallAnyway(page, "PickCard", 2);
        await CallAnyway(page, "PickOperation", CardOperation.Add);
        await CallAnyway(page, "PickCard", 3);
        Assert.Equal([false, false, false, false], Picked(page));
        Assert.Equal(hand.Select(n => n.ToString()), Cards(page));
    }

    // ---- in 24 Blitz ----------------------------------------------------------------------

    private IRenderedComponent<TwentyFour> BlitzPlaying(params int[] hand)
    {
        var page = Render<TwentyFour>(p => p.Add(c => c.Blitz, true));
        page.Find("button.tf-go").Click();
        page.InvokeAsync(() => _clock.Tick(TimeSpan.FromSeconds(3))).GetAwaiter().GetResult();
        Deal(page, hand);
        return page;
    }

    [Fact]
    public void In_Blitz_combined_cards_score_and_the_next_hand_comes_at_once()
    {
        var page = BlitzPlaying(3, 3, 8, 8);
        Assert.Equal(4, Cards(page).Length);   // cards there too, from the first hand

        Combine(page, 2, 1, "divided by");
        Combine(page, 0, 1, "minus");
        Combine(page, 1, 0, "divided by");

        Assert.Equal("Correct! 8 ÷ (3 − 8 ÷ 3) = 24. +1 point.", Message(page));
        Assert.Equal("1", Text(page, ".tf-score"));
        Assert.Equal(HandOnTable(page).Select(n => n.ToString()), Cards(page));   // the next hand, as dealt
        Assert.Equal("", Answer(page));
        Assert.False(Disabled(Card(page, 0)));
        Assert.Equal(1, Celebrations);   // each Blitz hand gets its confetti (author's request, 2026-12-09)
        Assert.Equal(1, Today.HandsSolved);
    }

    [Fact]
    public void In_Blitz_a_wrong_last_card_costs_nothing()
    {
        var page = BlitzPlaying(6, 6, 6, 6);

        Combine(page, 0, 1, "plus");
        Combine(page, 0, 1, "plus");
        Combine(page, 0, 1, "minus");

        Assert.Equal("That comes to 12, not 24.", Message(page));   // 6 + 6 + 6 − 6
        Assert.Equal("0", Text(page, ".tf-score"));
        Assert.Equal([6, 6, 6, 6], HandOnTable(page));
    }

    [Theory]
    [InlineData("operation")]
    [InlineData("card")]
    [InlineData("drop")]
    public void In_Blitz_a_move_at_five_minutes_ends_the_game_and_counts_for_nothing(string move)
    {
        // Each move reads the clock as it arrives, before the ticker has said time's up.
        var page = BlitzPlaying(6, 6, 6, 6);
        Combine(page, 0, 1, "plus");
        Combine(page, 0, 1, "plus");   // 18 6
        switch (move)
        {
            case "operation":
                Card(page, 0).Click();
                Card(page, 1).Click();
                break;
            case "card":
                Card(page, 0).Click();
                Op(page, "plus").Click();
                break;
            case "drop":
                Card(page, 0).DragStart();
                break;
        }
        _clock.Skip(TimeSpan.FromMinutes(5));

        switch (move)
        {
            case "operation":
                Op(page, "plus").Click();
                break;
            case "card":
                Card(page, 1).Click();
                break;
            case "drop":
                Card(page, 1).Drop();
                break;
        }

        Assert.Equal("Time's up. You scored 0.", Text(page, ".tf-result"));
        Assert.Equal(0, Today.HandsSolved);
    }

    protected override void Dispose(bool disposing)
    {
        _env.Dispose();
        base.Dispose(disposing);
    }
}
