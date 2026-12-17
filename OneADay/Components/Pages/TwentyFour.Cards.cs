using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using OneADay.Models;

namespace OneADay.Components.Pages;

public partial class TwentyFour
{
    /// <summary>The cards on the table as the player has combined them. See <see cref="Table"/>.</summary>
    private CombinedHand? _table;

    /// <summary>The cards picked to combine, first and second, by place on the table, and the operation.</summary>
    private int? _first;
    private int? _second;
    private CardOperation? _operation;

    /// <summary>The card being dragged, until it's dropped.</summary>
    private int? _dragFrom;

    /// <summary>
    /// One step Undo can take back: the cards, and what the answer box said, before a combine, or
    /// before typing took over from combined cards (author's decision, 2026-12-06: Undo brings them
    /// back, so typing loses nothing).
    /// </summary>
    private sealed record Step(CombinedHand.Saved Cards, string Box);

    /// <summary>The steps Undo can take back on these cards, the latest on top.</summary>
    private readonly Stack<Step> _steps = new();

    /// <summary>A card to give the keyboard focus once drawn: the one just made, so the player plays on from it.</summary>
    private int? _focusCard;

    private readonly ElementReference[] _cardButtons = new ElementReference[TwentyFourGame.HandSize];

    /// <summary>
    /// The cards in play, always of the hand on the table: a new hand starts them afresh, with
    /// nothing picked. Worked out from the hand, so the two can't fall out of step.
    /// </summary>
    private CombinedHand Table
    {
        get
        {
            if (_table is null || !ReferenceEquals(_table.Hand, _hand))
            {
                _table = new CombinedHand(_hand);
                ClearPicks();
                _steps.Clear();
            }
            return _table;
        }
    }

    /// <summary>
    /// The player's typing: any combine is set aside and the cards are the hand as dealt again, for
    /// a typed answer uses the dealt numbers. What's in the box stays, a combine's working included,
    /// so play can start with the cards and finish by typing, and Undo can bring the combined cards
    /// back. Only once the caller has found the hand in play.
    /// </summary>
    private void TakeOverFromCards()
    {
        if (Table.Changed)
        {
            _steps.Push(new Step(Table.Save(), _expression));
            Table.StartOver();
            ForgetWrong();   // "That comes to 20" was about cards that have gone
        }
        ClearPicks();
    }

    /// <summary>
    /// A card picked, by tap, click or keyboard. The first is the left of the sum and the second the
    /// right; picking the first again lets go of both, and the second, just it. Once two cards and an
    /// operation are picked, in either order, they combine.
    /// </summary>
    private async Task PickCard(int at)
    {
        var now = Now;
        if (Locked || (uint)at >= (uint)Table.Cards.Count || await TimeIsUpAsync(now))
        {
            return;   // disabled in the browser; see Submit
        }

        if (_first is null)
        {
            _first = at;
        }
        else if (_first == at)
        {
            ClearPicks();
        }
        else if (_second == at)
        {
            _second = null;
        }
        else
        {
            _second = at;
            if (_operation is not null)
            {
                await CombinePickedAsync(now);
            }
        }
    }

    /// <summary>
    /// The + − × ÷ buttons, the keypad's four and the keyboard's from a card: with a card picked
    /// they're for the cards, and with none they type into the box, so one set of buttons serves
    /// both ways of answering.
    /// </summary>
    private Task Operate(CardOperation operation)
    {
        if (_first is not null)
        {
            return PickOperation(operation);
        }
        if (Enum.IsDefined(operation))
        {
            Tap(CombinedHand.Symbol(operation));
        }
        return Task.CompletedTask;
    }

    /// <summary>
    /// + − × or ÷, for the cards picked: with two picked they combine at once; with one, the next
    /// card picked completes the sum. Nothing until a card is picked.
    /// </summary>
    private async Task PickOperation(CardOperation operation)
    {
        var now = Now;
        if (Locked || _first is null || !Enum.IsDefined(operation) || await TimeIsUpAsync(now))
        {
            return;
        }

        _operation = operation;
        if (_second is not null)
        {
            await CombinePickedAsync(now);
        }
    }

    /// <summary>
    /// A card picked up to drag: the left of the sum, wherever it's dropped. Only remembered; the
    /// drop checks everything, as the round may end, or the cards change, while it's in the air.
    /// </summary>
    private void DragStart(int at) => _dragFrom = at;

    private void DragEnd() => _dragFrom = null;

    /// <summary>
    /// A dragged card dropped on another: the two are picked, the dragged one first, and the
    /// operation is next. Dropped on itself, or nowhere, nothing changes.
    /// </summary>
    private async Task DropOn(int at)
    {
        var count = Table.Cards.Count;
        if (Locked || _dragFrom is not { } from || from == at
            || (uint)from >= (uint)count || (uint)at >= (uint)count || await TimeIsUpAsync(Now))
        {
            return;
        }

        ClearPicks();
        (_first, _second) = (from, at);
    }

    /// <summary>
    /// The picked cards become one. Its value shows on the card, and how it was made under the
    /// cards; once it's the last card, it's judged, as Submit judges a typed answer, at <paramref
    /// name="now"/>, the time the move arrived and was found in time (cold review, 2026-12-06: read
    /// again, a combine at 4:59.999 could be judged after 5:00 and told "+1 point" for nothing).
    /// </summary>
    private async Task CombinePickedAsync(DateTime now)
    {
        var (first, second, operation) = (_first!.Value, _second!.Value, _operation!.Value);
        ClearPicks();
        var table = Table;
        var before = new Step(table.Save(), _expression);
        switch (table.Combine(first, second, operation))
        {
            case CombineOutcome.DivideByZero:
                _message = "You can't divide by 0.";
                _tone = Tone.Wrong;
                _state = RoundState.Wrong;
                return;
            case CombineOutcome.NotTwoCards:
                return;
        }

        ForgetWrong();
        var at = second > first ? second - 1 : second;
        var made = table.Cards[at];
        // Into the box, so the player sees the answer taking shape, and can finish it by typing.
        _steps.Push(before);
        _expression = made.Working;
        // The last card's place is 0, which in Blitz is the next hand's first card: play goes on
        // from the keyboard.
        _focusCard = at;

        if (table.Cards.Count == 1)
        {
            await JudgeAsync(made.Working, now, made.Value);
        }
    }

    /// <summary>Takes back the last step: a combine, or typing over combined cards.</summary>
    private void Undo()
    {
        if (Locked || !_steps.TryPop(out var step))
        {
            return;
        }
        Table.Restore(step.Cards);
        _expression = step.Box;
        ClearPicks();
        ForgetWrong();
        if (_steps.Count == 0)
        {
            _focusCard = 0;   // Undo has gone with the last step, and the keyboard needs somewhere to be
        }
    }

    /// <summary>
    /// Back to the four cards dealt, and the box as it was before the first combine since they were
    /// last as dealt. Typing before that stays, and so does Undo's way back past it.
    /// </summary>
    private void StartOver()
    {
        if (Locked || !Table.Changed)
        {
            return;
        }
        while (_steps.TryPop(out var step))
        {
            if (!step.Cards.Changed)
            {
                _expression = step.Box;
                break;
            }
        }
        Table.StartOver();
        ClearPicks();
        ForgetWrong();
        _focusCard = 0;   // Start over has gone with what it took back
    }

    /// <summary>The hand as dealt, with nothing picked: a called hand, so the player can look at the cards.</summary>
    private void ShowDealtCards()
    {
        Table.StartOver();
        ClearPicks();
    }

    private void ClearPicks()
    {
        _first = null;
        _second = null;
        _operation = null;
        _dragFrom = null;
    }

    /// <summary>A message about cards that have since changed, "That comes to 20" or "You can't divide by 0", goes with them.</summary>
    private void ForgetWrong()
    {
        if (_state == RoundState.Wrong)
        {
            _state = RoundState.Playing;
            _message = null;
        }
    }

    /// <summary>
    /// The keyboard's way to the operations, from the card at <paramref name="at"/> or an operation
    /// button (null): + - * / (and x, ×, −, ÷), Backspace to undo, Escape to let go of the picked cards.
    /// </summary>
    private async Task OnCardKey(KeyboardEventArgs e, int? at)
    {
        switch (e.Key)
        {
            case "+":
                await OperateFrom(at, CardOperation.Add);
                break;
            case "-" or "\u2212":
                await OperateFrom(at, CardOperation.Subtract);
                break;
            case "*" or "x" or "X" or "\u00d7":
                await OperateFrom(at, CardOperation.Multiply);
                break;
            case "/" or "\u00f7":
                await OperateFrom(at, CardOperation.Divide);
                break;
            case "Backspace":
                Undo();
                break;
            case "Escape" when !Locked:
                ClearPicks();
                break;
        }
    }

    /// <summary>
    /// An operation from the keyboard. From a card with nothing picked, it's for that card, which is
    /// picked first: a combine leaves the focus on the card it made, so the player plays on from it
    /// (cold review, 2026-12-06: typed instead, it put the cards back as dealt, and the combines were
    /// gone). From an operation button, as its click.
    /// </summary>
    private async Task OperateFrom(int? at, CardOperation operation)
    {
        if (at is { } card && _first is null)
        {
            await PickCard(card);
            if (_first is null)
            {
                return;   // the round's over, or the time's up
            }
        }
        await Operate(operation);
    }

    /// <summary>A card as a screen reader says it, and which of the sum it is once picked, as the badge's 1 and 2 are only seen.</summary>
    private string CardName(TableCard card, int at) =>
        card.Value.Spoken() + (at == _first ? ", picked first" : at == _second ? ", picked second" : "");
}
