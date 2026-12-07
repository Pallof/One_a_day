using OneADay.Models;

namespace OneADay.Tests;

/// <summary>
/// Combining Twenty Four cards (PRD 07, "Combining cards"): two cards and an operation make one
/// card, exactly, fractions and all; undo and start over; and the last card's working judged by
/// the same check as a typed answer.
/// </summary>
public class CombinedHandTests
{
    private static readonly CardOperation[] Operations = Enum.GetValues<CardOperation>();

    private static string[] Shown(CombinedHand hand) => hand.Cards.Select(c => c.Value.ToString()).ToArray();

    // ---- exact fractions -------------------------------------------------------------

    [Theory]
    [InlineData(8, 3, "8/3", "8 over 3")]
    [InlineData(6, 4, "3/2", "3 over 2")]           // lowest terms
    [InlineData(-8, 3, "−8/3", "minus 8 over 3")]
    [InlineData(8, -3, "−8/3", "minus 8 over 3")]   // the sign goes on top
    [InlineData(6, -4, "−3/2", "minus 3 over 2")]
    [InlineData(-5, 1, "−5", "minus 5")]
    [InlineData(48, 2, "24", "24")]
    [InlineData(0, 7, "0", "0")]
    public void A_fraction_is_kept_in_lowest_terms_and_printed_as_a_card_shows_it(long top, long bottom, string shown, string spoken)
    {
        var value = new Fraction(top, bottom);

        Assert.Equal(shown, value.ToString());
        Assert.Equal(spoken, value.Spoken());
        Assert.True(value.Denominator > 0);
    }

    [Fact]
    public void Fractions_add_take_away_multiply_and_divide_exactly()
    {
        var third = new Fraction(1, 3);

        Assert.Equal(new Fraction(1), third + third + third);
        Assert.Equal(new Fraction(1, 3), new Fraction(3) - new Fraction(8, 3));
        Assert.Equal(new Fraction(24), new Fraction(8) / third);
        Assert.Equal(new Fraction(-8, 9), new Fraction(-8, 3) * third);
        Assert.Throws<DivideByZeroException>(() => new Fraction(8) / new Fraction(0));
    }

    // ---- combining -------------------------------------------------------------------

    [Fact]
    public void Three_three_eight_eight_reaches_24_only_through_a_fraction_kept_exact()
    {
        // 8 ÷ (3 − 8 ÷ 3): 8/3 rounded to 2.667 would leave 3 − 2.667 = 0.333 and 24.002.
        var hand = new CombinedHand([3, 3, 8, 8]);

        Assert.Equal(CombineOutcome.Combined, hand.Combine(2, 1, CardOperation.Divide));   // 8 ÷ 3
        Assert.Equal(["3", "8/3", "8"], Shown(hand));
        Assert.Equal(CombineOutcome.Combined, hand.Combine(0, 1, CardOperation.Subtract)); // 3 − 8/3
        Assert.Equal(["1/3", "8"], Shown(hand));
        Assert.Equal(CombineOutcome.Combined, hand.Combine(1, 0, CardOperation.Divide));   // 8 ÷ 1/3

        var last = Assert.Single(hand.Cards);
        Assert.Equal(new Fraction(24), last.Value);
        Assert.Equal("8 ÷ (3 − 8 ÷ 3)", last.Working);
        Assert.True(TwentyFourGame.Check(last.Working, hand.Hand).IsCorrect);
    }

    [Fact]
    public void The_first_card_goes_on_the_left_and_the_result_takes_the_second_cards_place()
    {
        var takeAway = new CombinedHand([8, 1, 3, 2]);
        takeAway.Combine(0, 2, CardOperation.Subtract);
        Assert.Equal(["1", "5", "2"], Shown(takeAway));   // 8 − 3, where the 3 was

        var other = new CombinedHand([8, 1, 3, 2]);
        other.Combine(2, 0, CardOperation.Subtract);
        Assert.Equal(["−5", "1", "2"], Shown(other));   // 3 − 8, where the 8 was
        Assert.Equal("3 − 8", other.Cards[0].Working);
    }

    [Fact]
    public void A_made_card_has_no_dealt_place_and_the_rest_keep_theirs()
    {
        // The page gives a dealt card its suit by where it was dealt; a made card has none.
        var hand = new CombinedHand([9, 4, 9, 2]);

        hand.Combine(1, 3, CardOperation.Multiply);

        Assert.Equal([0, 2, null], hand.Cards.Select(c => c.DealtAt));
        Assert.True(hand.Cards[2].Made);
        Assert.False(hand.Cards[0].Made);
    }

    [Fact]
    public void Dividing_by_zero_changes_nothing()
    {
        var hand = new CombinedHand([3, 3, 8, 8]);
        hand.Combine(0, 1, CardOperation.Subtract);   // 3 − 3 = 0

        Assert.Equal(CombineOutcome.DivideByZero, hand.Combine(1, 0, CardOperation.Divide));

        Assert.Equal(["0", "8", "8"], Shown(hand));
        Assert.Equal(CombineOutcome.Combined, hand.Combine(0, 1, CardOperation.Divide));   // 0 ÷ 8 is fine
        Assert.Equal(["0", "8"], Shown(hand));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(-1, 0)]
    [InlineData(0, 4)]
    [InlineData(4, 0)]
    public void Anything_but_two_different_cards_on_the_table_changes_nothing(int first, int second)
    {
        // What a client driving the live connection could send.
        var hand = new CombinedHand([1, 2, 3, 4]);

        Assert.Equal(CombineOutcome.NotTwoCards, hand.Combine(first, second, CardOperation.Add));

        Assert.Equal(["1", "2", "3", "4"], Shown(hand));
        Assert.False(hand.Changed);
    }

    [Fact]
    public void Undo_takes_back_one_combine_at_a_time_and_start_over_goes_back_to_the_deal()
    {
        var hand = new CombinedHand([10, 4, 2, 2]);
        Assert.False(hand.Undo());

        hand.Combine(0, 1, CardOperation.Subtract);   // 6 2 2
        hand.Combine(0, 1, CardOperation.Multiply);   // 12 2
        Assert.True(hand.Changed);

        Assert.True(hand.Undo());
        Assert.Equal(["6", "2", "2"], Shown(hand));
        Assert.True(hand.Undo());
        Assert.Equal(["10", "4", "2", "2"], Shown(hand));
        Assert.False(hand.Changed);
        Assert.False(hand.Undo());

        hand.Combine(0, 1, CardOperation.Add);
        hand.Combine(0, 1, CardOperation.Add);
        hand.StartOver();
        Assert.Equal(["10", "4", "2", "2"], Shown(hand));
        Assert.False(hand.Changed);
        Assert.False(hand.Undo());
    }

    [Fact]
    public void A_saved_moment_puts_back_the_cards_and_the_combines_behind_them()
    {
        var hand = new CombinedHand([10, 4, 2, 2]);
        hand.Combine(0, 1, CardOperation.Subtract);   // 6 2 2
        hand.Combine(1, 2, CardOperation.Multiply);   // 6 4
        var saved = hand.Save();
        Assert.True(saved.Changed);
        Assert.False(new CombinedHand([1, 2, 3, 4]).Save().Changed);

        hand.Combine(0, 1, CardOperation.Add);       // 10, a combine the moment saved never had
        hand.Restore(saved);

        Assert.Equal(["6", "4"], Shown(hand));
        Assert.True(hand.Undo());
        Assert.Equal(["6", "2", "2"], Shown(hand));   // the combines behind it, in order
        Assert.True(hand.Undo());
        Assert.Equal(["10", "4", "2", "2"], Shown(hand));
        Assert.False(hand.Undo());
        Assert.Throws<ArgumentException>(() => new CombinedHand([10, 4, 2, 2]).Restore(saved));
    }

    // ---- the working, and the answer check -------------------------------------------

    [Theory]
    [InlineData(CardOperation.Add, "8 − 3 + 2 × 2")]       // nothing on the right of + needs brackets
    [InlineData(CardOperation.Subtract, "8 − 3 − 2 × 2")]  // a product doesn't either
    [InlineData(CardOperation.Multiply, "(8 − 3) × 2 × 2")]
    [InlineData(CardOperation.Divide, "(8 − 3) ÷ (2 × 2)")]
    public void The_working_gets_only_the_brackets_it_needs(CardOperation operation, string working)
    {
        var hand = new CombinedHand([8, 3, 2, 2]);
        hand.Combine(0, 1, CardOperation.Subtract);   // 8 − 3
        hand.Combine(1, 2, CardOperation.Multiply);   // 2 × 2

        hand.Combine(0, 1, operation);

        Assert.Equal(working, Assert.Single(hand.Cards).Working);
    }

    /// <summary>
    /// Every way of combining these hands, to the last card: its working, read by the answer
    /// check's own arithmetic, comes to the card's value. A bracket left out where it was needed
    /// would come to something else.
    /// </summary>
    [Theory]
    [InlineData(3, 3, 8, 8)]
    [InlineData(1, 3, 4, 6)]
    [InlineData(7, 3, 3, 7)]
    [InlineData(10, 9, 2, 5)]
    [InlineData(1, 5, 5, 5)]
    public void Every_cards_working_comes_to_its_value(int a, int b, int c, int d)
    {
        var checkedCards = 0;
        Walk(new CombinedHand([a, b, c, d]), hand =>
        {
            foreach (var card in hand.Cards.Where(x => x.Made))
            {
                Assert.True(Arithmetic.TryEvaluate(card.Working, out var read), card.Working);
                var exact = (decimal)card.Value.Numerator / card.Value.Denominator;
                Assert.True(Math.Abs(read - exact) < 0.000000000001m, $"{card.Working} read {read}, card {card.Value}");
                checkedCards++;
            }
            return false;
        });
        Assert.True(checkedCards > 9000, $"only {checkedCards} cards checked");
    }

    /// <summary>
    /// Every one of the 715 different hands: combining can reach exactly 24 just when the solver
    /// says the hand can be done, and the working of each 24 it reaches passes the answer check.
    /// So no hand needs typing, and the cards can't make a 24 the check would turn down.
    /// </summary>
    [Fact]
    public void Combining_reaches_24_on_every_hand_that_can_make_it_and_on_no_other()
    {
        var hands = 0;
        for (var a = 1; a <= 10; a++)
        for (var b = a; b <= 10; b++)
        for (var c = b; c <= 10; c++)
        for (var d = c; d <= 10; d++)
        {
            int[] dealt = [a, b, c, d];
            string? reached = null;
            Walk(new CombinedHand(dealt), hand =>
            {
                if (hand.Cards is [{ } last] && last.Value == new Fraction(24))
                {
                    reached = last.Working;
                    return true;
                }
                return false;
            });

            Assert.True(TwentyFourGame.HasSolution(dealt) == reached is not null, $"{string.Join(' ', dealt)}: reached {reached ?? "nothing"}");
            if (reached is not null)
            {
                Assert.True(TwentyFourGame.Check(reached, dealt).IsCorrect, $"{reached} for {string.Join(' ', dealt)}");
            }
            hands++;
        }
        Assert.Equal(715, hands);
    }

    /// <summary>Tries every combine, depth first, undoing as it goes. Stops once <paramref name="visit"/> says so.</summary>
    private static bool Walk(CombinedHand hand, Func<CombinedHand, bool> visit)
    {
        if (visit(hand))
        {
            return true;
        }
        var count = hand.Cards.Count;
        for (var i = 0; i < count; i++)
        for (var j = 0; j < count; j++)
        {
            foreach (var operation in Operations)
            {
                if (hand.Combine(i, j, operation) != CombineOutcome.Combined)
                {
                    continue;
                }
                var found = Walk(hand, visit);
                hand.Undo();
                if (found)
                {
                    return true;
                }
            }
        }
        return false;
    }
}
