using System.Globalization;

namespace OneADay.Models;

/// <summary>The four ways to combine two Twenty Four cards.</summary>
public enum CardOperation
{
    Add,
    Subtract,
    Multiply,
    Divide,
}

/// <summary>How a card's working reads at its top level, which says where it needs brackets.</summary>
public enum WorkingShape
{
    /// <summary>A dealt number, which never needs brackets.</summary>
    Number,

    /// <summary>Made with + or −.</summary>
    Sum,

    /// <summary>Made with × or ÷.</summary>
    Product,
}

/// <summary>
/// One card on the table: a dealt number, or one the player made from two others. Its working is
/// the answer it stands for, written out, so the last card's working can go through the same
/// answer check as a typed answer.
/// </summary>
/// <param name="DealtAt">Where it was dealt, for its suit; null for a card the player made.</param>
public sealed record TableCard(Fraction Value, string Working, WorkingShape Shape, int? DealtAt)
{
    public bool Made => DealtAt is null;
}

/// <summary>What became of a combine.</summary>
public enum CombineOutcome
{
    Combined,

    /// <summary>Not two different cards on the table: nothing changed.</summary>
    NotTwoCards,

    /// <summary>A division by a card worth 0: nothing changed.</summary>
    DivideByZero,
}

/// <summary>
/// The cards on the table as the player combines them (PRD 07, "Combining cards"): pick two and an
/// operation, and the two become one card holding the result, exactly, fractions and all. Every
/// combine can be undone, and the dealt hand is always there to start over from.
/// </summary>
/// <remarks>
/// <para>Held on the server, like the hand: a browser says only which two cards and which
/// operation, so it can't make a card the hand doesn't allow.</para>
///
/// <para>It only does the sums. Whether the last card is a right answer is for
/// <see cref="TwentyFourGame.Check"/>, given the last card's working, so a combined answer and a
/// typed one are judged by the one check.</para>
/// </remarks>
public sealed class CombinedHand
{
    private readonly TableCard[] _dealt;
    private readonly Stack<TableCard[]> _earlier = new();
    private TableCard[] _cards;

    public CombinedHand(IReadOnlyList<int> hand)
    {
        Hand = hand;
        _dealt = hand
            .Select((n, i) => new TableCard(n, n.ToString(CultureInfo.InvariantCulture), WorkingShape.Number, i))
            .ToArray();
        _cards = _dealt;
    }

    /// <summary>The hand these cards were dealt from.</summary>
    public IReadOnlyList<int> Hand { get; }

    /// <summary>The cards on the table, in order: a made card takes the place of the second of its two.</summary>
    public IReadOnlyList<TableCard> Cards => _cards;

    /// <summary>Whether anything has been combined since the deal: what Undo and Start over need.</summary>
    public bool Changed => _earlier.Count > 0;

    /// <summary>
    /// Combines the card at <paramref name="first"/> with the one at <paramref name="second"/>,
    /// first on the left: 8 and 3 with − make 8 − 3. The result takes the second card's place,
    /// where a dragged card was dropped.
    /// </summary>
    public CombineOutcome Combine(int first, int second, CardOperation operation)
    {
        if (first == second || (uint)first >= (uint)_cards.Length || (uint)second >= (uint)_cards.Length)
        {
            return CombineOutcome.NotTwoCards;
        }
        var (a, b) = (_cards[first], _cards[second]);
        if (operation == CardOperation.Divide && b.Value.IsZero)
        {
            return CombineOutcome.DivideByZero;
        }

        var next = _cards.ToList();
        next[second] = Make(a, b, operation);
        next.RemoveAt(first);
        _earlier.Push(_cards);
        _cards = next.ToArray();
        return CombineOutcome.Combined;
    }

    /// <summary>Takes back the last combine. False when there's nothing to take back.</summary>
    public bool Undo()
    {
        if (!_earlier.TryPop(out var before))
        {
            return false;
        }
        _cards = before;
        return true;
    }

    /// <summary>Back to the hand as dealt.</summary>
    public void StartOver()
    {
        _earlier.Clear();
        _cards = _dealt;
    }

    /// <summary>
    /// The cards on the table and the combines behind them, as they are now, for <see cref="Restore"/>:
    /// the page keeps one for each step its Undo can take back, typing over combined cards included.
    /// </summary>
    public Saved Save() => new(this, _cards, _earlier.ToArray());

    /// <summary>Puts the cards, and the combines Undo can take back, as <see cref="Save"/> found them.</summary>
    public void Restore(Saved saved)
    {
        if (!ReferenceEquals(saved.From, this))
        {
            throw new ArgumentException("Saved from another hand's cards.", nameof(saved));
        }
        _earlier.Clear();
        for (var i = saved.Earlier.Length - 1; i >= 0; i--)   // newest first, as a stack lists them
        {
            _earlier.Push(saved.Earlier[i]);
        }
        _cards = saved.Cards;
    }

    /// <summary>A moment of the cards on the table, from <see cref="Save"/>.</summary>
    public sealed record Saved(CombinedHand From, TableCard[] Cards, TableCard[][] Earlier)
    {
        /// <summary>Whether anything had been combined since the deal.</summary>
        public bool Changed => Earlier.Length > 0;
    }

    /// <summary>The symbol the page prints: the rules' own − × ÷, which the answer check reads.</summary>
    public static string Symbol(CardOperation operation) => operation switch
    {
        CardOperation.Add => "+",
        CardOperation.Subtract => "\u2212",
        CardOperation.Multiply => "\u00d7",
        _ => "\u00f7",
    };

    /// <summary>
    /// The new card. Its working gets only the brackets it needs, so it reads as a player would
    /// write it: 8 ÷ (3 − 8 ÷ 3), not ((8) ÷ ((3) − ((8) ÷ (3)))).
    /// </summary>
    private static TableCard Make(TableCard a, TableCard b, CardOperation operation)
    {
        var (value, shape) = operation switch
        {
            CardOperation.Add => (a.Value + b.Value, WorkingShape.Sum),
            CardOperation.Subtract => (a.Value - b.Value, WorkingShape.Sum),
            CardOperation.Multiply => (a.Value * b.Value, WorkingShape.Product),
            _ => (a.Value / b.Value, WorkingShape.Product),
        };

        // A sum inside × or ÷ needs brackets on either side. On the right of − a sum does too,
        // and on the right of ÷ anything made does: 8 ÷ (2 × 2) isn't 8 ÷ 2 × 2.
        var left = shape == WorkingShape.Product && a.Shape == WorkingShape.Sum;
        var right = operation switch
        {
            CardOperation.Add => false,
            CardOperation.Subtract or CardOperation.Multiply => b.Shape == WorkingShape.Sum,
            _ => b.Shape != WorkingShape.Number,
        };

        var working = $"{Bracket(a.Working, left)} {Symbol(operation)} {Bracket(b.Working, right)}";
        return new TableCard(value, working, shape, DealtAt: null);
    }

    private static string Bracket(string working, bool needed) => needed ? $"({working})" : working;
}
