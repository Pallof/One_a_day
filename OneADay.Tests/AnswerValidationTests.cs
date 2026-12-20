using OneADay.Models;

namespace OneADay.Tests;

public class AnswerValidationTests
{
    private static BrainTeaser TeaserWithAnswer(string answer) => new() { Answer = answer };

    [Theory]
    // Plain strings: case, spacing, and punctuation are forgiven
    [InlineData("a keyboard", "a keyboard")]
    [InlineData("a keyboard", "A Keyboard!")]
    [InlineData("a keyboard", "  a   keyboard  ")]
    [InlineData("an echo; echo", "Echo")]
    [InlineData("an echo; echo", "an echo.")]
    // Integers: numeric equivalence, not string equality
    [InlineData("9", "9")]
    [InlineData("9", " 9 ")]
    [InlineData("9", "9.0")]
    [InlineData("9; nine", "nine")]
    [InlineData("1000", "1,000")]
    [InlineData("1,000,000", "1000000")]
    [InlineData("-5", "-5.0")]
    [InlineData("3.14", "3.14")]
    // Mixed answers with parentheses: whole, outside, or inside part all count
    [InlineData("12 (a dozen)", "12 (a dozen)")]
    [InlineData("12 (a dozen)", "12")]
    [InlineData("12 (a dozen)", "a dozen")]
    [InlineData("12 (a dozen)", "12 a dozen")]
    [InlineData("42 (the answer to everything)", "the answer to everything")]
    [InlineData("7 (seven); a week", "A WEEK")]
    public void Accepts(string storedAnswer, string submission) =>
        Assert.True(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // Spelled-out numbers count as their numeric value
    [InlineData("80", "eighty")]
    [InlineData("80", "Eighty")]
    [InlineData("9", "nine")]
    [InlineData("0", "zero")]
    [InlineData("12", "twelve")]
    [InlineData("48", "forty-eight")]
    [InlineData("48", "forty eight")]
    [InlineData("40", "fourty")]          // common misspelling
    [InlineData("5000", "five thousand")]
    [InlineData("901", "nine hundred and one")]
    [InlineData("901", "nine hundred one")]
    [InlineData("100", "one hundred")]
    [InlineData("46", "forty six")]
    // ...and the reverse direction, when the stored answer is spelled out
    [InlineData("nine", "9")]
    [InlineData("forty-eight", "48")]
    // Number + unit works in words too
    [InlineData("80 degrees", "eighty degrees")]
    [InlineData("48 mph", "forty-eight mph")]
    [InlineData("eighty degrees", "80 degrees")]
    public void Accepts_number_words(string storedAnswer, string submission) =>
        Assert.True(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    private const string Formula24 = "5*(5-(1/5))";
    private const string Formula3388 = "8 / (3 - (8/3))";

    [Theory]
    // The author's exact form
    [InlineData(Formula24, "5*(5-(1/5))")]
    // Redundant parentheses dropped
    [InlineData(Formula24, "5*(5-1/5)")]
    // Reordered — multiplication commutes
    [InlineData(Formula24, "(5-1/5)*5")]
    [InlineData(Formula24, "(5 - 1/5) * 5")]
    // Whitespace and alternate operator glyphs
    [InlineData(Formula24, "5 × (5 − 1/5)")]
    // Implicit multiplication
    [InlineData(Formula24, "5(5-1/5)")]
    // The nested 3,3,8,8 puzzle — decimal division leaves residue, must still match
    [InlineData(Formula3388, "8/(3-(8/3))")]
    [InlineData(Formula3388, "8/(3-8/3)")]
    [InlineData(Formula3388, "8 / (3 - 8 / 3)")]
    // A formula stored with spaces is matched on its arithmetic, spaces or not
    [InlineData("2 * (3 + 9)", "(9+3)*2")]
    // A plain-number answer accepts arithmetic that reaches it (showing work)
    [InlineData("5000", "500*10")]
    [InlineData("5000", "255*255-245*245")]
    [InlineData("48", "96/2")]
    public void Accepts_equivalent_formulas(string storedAnswer, string submission) =>
        Assert.True(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // Non-terminating division is compared at the thousandths place.
    // NB: store value answers as a NUMBER ("0.333"), not a formula — a stored
    // formula additionally requires the solver to show a formula (see
    // Rejects_wrong_or_malformed_formulas).
    [InlineData("0.333", "1/3")]
    [InlineData("0.333", "0.3333333333")]
    [InlineData("0.667", "2/3")]
    [InlineData("0.667", "0.6666")]
    // Rounding is away-from-zero at the midpoint: 0.3325 becomes 0.333, where
    // round-half-to-even would make it 0.332
    [InlineData("0.333", "0.3325")]
    [InlineData("-0.333", "-1/3")]
    // The nested puzzle still lands on 24 despite division residue
    [InlineData("24", "8/(3-8/3)")]
    [InlineData("8/(3-(8/3))", "8/(3-8/3)")]
    // Whole numbers are unaffected
    [InlineData("45", "45.0001")]
    public void Compares_decimals_at_thousandths(string storedAnswer, string submission) =>
        Assert.True(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // Differences at or above the thousandths place are still wrong
    [InlineData("0.333", "0.334")]
    [InlineData("0.333", "0.34")]
    [InlineData("0.333", "1/2")]
    [InlineData("0.667", "0.666")]
    [InlineData("45", "45.01")]
    [InlineData("9.0", "90")]
    // A stored FORMULA still demands a formula built from the same numbers,
    // even when the values agree — so store value answers as plain numbers.
    [InlineData("1/3", "0.333")]
    [InlineData("2/3", "0.6666666")]
    public void Rejects_beyond_thousandths(string storedAnswer, string submission) =>
        Assert.False(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // Questions ask for an answer that isn't whole rounded to the hundredths (author's decision,
    // 2026-12-08), and the answer is stored that way. A solver who gives more places, or the sum
    // itself, rounds to it, so is right.
    [InlineData("2.67", "2.67")]
    [InlineData("2.67", "2.667")]
    [InlineData("2.67", "2.6667")]
    [InlineData("2.67", "8/3")]
    [InlineData("2.67", "8 ÷ 3")]
    [InlineData("-2.67", "-8/3")]
    [InlineData("0.33", "1/3")]
    [InlineData("2.67", "2.665")]                // the midpoint rounds away from zero, to 2.67
    [InlineData("2.50", "2.5")]                  // a trailing 0 written or not
    [InlineData("12.67; 12.67 metres", "12.667 metres")]
    public void Accepts_more_places_for_an_answer_stored_to_the_hundredths(string storedAnswer, string submission) =>
        Assert.True(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // The page asks for the hundredths on every number question, older ones too, so a solver who
    // rounds as asked is right where the answer was written to more places before the rule.
    [InlineData("0.333", "0.33")]
    [InlineData("2.667", "2.67")]
    [InlineData("12.6667 metres", "12.67 metres")]
    [InlineData("2.698", "2.7")]                 // 2.70, its last 0 left off
    [InlineData("2.998", "3")]                   // 3.00 likewise
    public void Accepts_the_hundredths_for_an_answer_stored_to_more_places(string storedAnswer, string submission) =>
        Assert.True(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    [InlineData("2.667", "2.66")]                // not how it rounds
    [InlineData("2.667", "2.7")]                 // the tenths weren't asked for
    [InlineData("2.698", "2.69")]
    [InlineData("0.333", "0.3")]
    [InlineData("2.6", "2.61")]                  // a shorter answer isn't rounded to the hundredths
    public void Rejects_other_numbers_for_an_answer_stored_to_more_places(string storedAnswer, string submission) =>
        Assert.False(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // Fewer places, or more that round elsewhere, are still wrong.
    [InlineData("2.67", "2.7")]
    [InlineData("2.67", "2.66")]
    [InlineData("2.67", "2.675")]                // rounds to 2.68
    [InlineData("2.67", "3")]
    [InlineData("2.67", "5/2")]
    [InlineData("12.67; 12.67 metres", "12.7 metres")]
    // Only an answer written to exactly two places: rounding a typed number to fewer would make
    // near answers right ("37.4" for "37"), and one written to three is compared at three.
    [InlineData("37", "37.4")]
    [InlineData("37.3", "37.25")]
    [InlineData("2.670", "8/3")]
    public void Rejects_what_doesnt_round_to_an_answer_stored_to_the_hundredths(string storedAnswer, string submission) =>
        Assert.False(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Fact]
    public void Ruling_an_answer_out_rounds_the_same_way()
    {
        // The author's rulings go through the same check, so ruling out 2.67 rules out 8/3 too.
        var teaser = new BrainTeaser { Answer = "2.33", NotAccepted = "2.67" };

        Assert.True(teaser.RulesOut("8/3"));
        Assert.False(teaser.RulesOut("7/3"));
    }

    [Theory]
    // Formula puzzles must still require a formula — a bare result is not a solution
    [InlineData(Formula24, "24")]
    [InlineData(Formula3388, "24")]
    // Hard operand check: the expression must use exactly the numbers the
    // question supplied, so hitting the target another way is not a solution
    [InlineData(Formula24, "12+12")]
    [InlineData(Formula24, "8*3")]
    [InlineData(Formula24, "25-1")]
    [InlineData(Formula3388, "12+12")]
    // ...including "simplifying" a step into a number that wasn't provided
    [InlineData(Formula24, "5 * (5 - 0.2)")]
    [InlineData(Formula24, "5*4.8")]
    // ...or reusing a provided number more times than it was given
    [InlineData(Formula24, "5*5-(5/5)")]
    // Wrong values stay wrong
    [InlineData(Formula24, "5*(5-1)")]
    [InlineData(Formula24, "23")]
    [InlineData(Formula3388, "8/(3-8)")]
    // Fragments of the formula are not the formula
    [InlineData(Formula24, "5")]
    [InlineData(Formula3388, "8")]
    // Nor are its digits in the same order: only the arithmetic counts. Both were
    // accepted until the test audit of 2026-09-28 — "5+5+1+5" is 16.
    [InlineData(Formula24, "5+5+1+5")]
    [InlineData(Formula24, "5515")]
    // A formula stored with spaces also slipped through as a number and a "unit"
    [InlineData("2 * (3 + 9)", "2 + 3 + 9")]
    [InlineData("2 * (3 + 9)", "2 3 9")]
    // Malformed expressions are rejected rather than crashing
    [InlineData(Formula24, "5*(5-")]
    [InlineData(Formula24, "((((")]
    [InlineData(Formula24, "5//5")]
    [InlineData("1", "1/0")]
    public void Rejects_wrong_or_malformed_formulas(string storedAnswer, string submission) =>
        Assert.False(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // A player types the letter x for times. Marked wrong until 2026-12-12, with nothing to rescue
    // it: a formula answer never goes to Jev.
    [InlineData("2 * (3 + 9)", "2 x (3 + 9)")]
    [InlineData("2 * (3 + 9)", "2x(3+9)")]
    [InlineData("2 * (3 + 9)", "(9 + 3) X 2")]   // a phone's capital
    [InlineData("(1+5)*(9-5)", "(9-5)x(5+1)")]   // between two brackets
    [InlineData("2*3*4", "4x2 x 3")]             // between two numbers
    [InlineData("2 * (3 + 9)", "the answer is 2 x (3 + 9)")]
    public void Accepts_the_letter_x_for_times_in_a_formula(string storedAnswer, string submission) =>
        Assert.True(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // ...or finishes with the total, which isn't one of the question's numbers
    [InlineData("2 * (3 + 9)", "2*(3+9) = 24")]
    [InlineData("2 * (3 + 9)", "2*(3+9)=24.0")]
    [InlineData("2 * (3 + 9)", "2 x (3 + 9) = 24")]
    [InlineData("2 * (3 + 9)", "I think it's (3+9)*2 = 24")]
    [InlineData("1/3*8*9", "8*9*(1/3) = 24")]    // comes to 23.999..., so it's rounded first
    [InlineData("2 * (4 + 9)", "2 x (4 + 9) = twenty-six")]   // the x in "six" isn't times
    public void Accepts_the_total_after_a_formula(string storedAnswer, string submission) =>
        Assert.True(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // The total has to be what the formula comes to, and one number
    [InlineData("2 * (3 + 9)", "2*(3+9) = 25")]
    [InlineData("2 * (3 + 9)", "2 x (3 + 9) = 24.5")]
    [InlineData("2 * (3 + 9)", "2*(3+9) = 24 = 25")]
    [InlineData("2 * (3 + 9)", "2*(3+9) = 12+12")]
    [InlineData("2 * (3 + 9)", "2*(3+9) = lots")]
    // ...and the formula has to be right without it
    [InlineData("2 * (3 + 9)", "2*3+9 = 24")]
    [InlineData("2 * (3 + 9)", "2 x 3 + 9 = 15")]
    // The total on its own isn't a formula, however often it's written
    [InlineData("2 * (3 + 9)", "24 = 24")]
    [InlineData("2 * (3 + 9)", "= 24")]
    // Still exactly the question's numbers
    [InlineData("2 * (3 + 9)", "2 x 12")]
    [InlineData("2 * (3 + 9)", "12+12 = 24")]
    [InlineData("2 * (3 + 9)", "2 x 12 = 24")]
    // ...and the total doesn't stand in for one the formula left out, the 12 here
    [InlineData("12*(4-3)", "3*4 = 12")]
    // An x that isn't between two numbers or brackets is still a mistake
    [InlineData("2 * (3 + 9)", "2 x x (3 + 9)")]
    [InlineData("2 * (3 + 9)", "x 2 x (3 + 9)")]
    [InlineData("2 * (3 + 9)", "2 x (3 + 9) x")]
    public void Rejects_a_wrong_total_or_wrong_numbers_in_a_formula(string storedAnswer, string submission) =>
        Assert.False(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // A formula with one pair of brackets is matched whole, as one with more is. Split like
    // "12 (a dozen)", it was solved by a piece of it until 2026-12-12.
    [InlineData("2*(3+9)", "3+9")]
    [InlineData("2*(3+9)", "3 + 9 = 12")]
    [InlineData("2*(3+9)", "2")]
    [InlineData("(3+9)*2", "2")]
    [InlineData("2(3+9)", "2")]                  // times left out
    [InlineData("2 (3+9)", "3+9")]
    public void Rejects_a_piece_of_a_formula_with_one_pair_of_brackets(string storedAnswer, string submission) =>
        Assert.False(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // ...while a number with its working beside it is still two answers, not 24 times 24
    [InlineData("24 (2*12)", "24")]
    [InlineData("24 (2*12)", "12*2")]
    [InlineData("2.67 (8/3)", "2.67")]           // the working rounds to it
    [InlineData("(24)", "24")]                   // nothing outside the brackets to be a piece of
    public void Accepts_a_number_with_its_working_in_brackets(string storedAnswer, string submission) =>
        Assert.True(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Fact]
    public void A_formula_with_one_pair_of_brackets_isnt_a_number_question()
    {
        // Its 2 read as an answer on its own, so the page asked for it rounded to two places.
        Assert.False(TeaserWithAnswer("2(3+9)").ShowsRoundingNote());
    }

    [Theory]
    // Only on a formula question. Other questions are graded as they were: a number's working
    // still needs a real times sign and no total, and a stored "4x4" is a word, not a sum.
    [InlineData("48", "6 x 8")]
    [InlineData("48", "6*8 = 48")]
    [InlineData("4x4", "4*4")]
    [InlineData("4x4", "4x4 = 16")]
    public void The_letter_x_and_the_total_are_read_only_on_a_formula_question(string storedAnswer, string submission) =>
        Assert.False(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Fact]
    public void An_accepted_answer_with_an_x_in_it_doesnt_make_a_formula_question()
    {
        // Read as a sum, "6x10" would take the question's closeness meter away, and "4x4" Jev.
        Assert.Equal(60, TeaserWithAnswer("60; 6x10").ClosenessAnswer());
        Assert.True(TeaserWithAnswer("4x4").AllowsSecondOpinion("a 4x4 truck"));
    }

    [Theory]
    // Wrong spelled-out numbers are still wrong
    [InlineData("80", "ninety")]
    [InlineData("80", "eight")]
    [InlineData("48", "forty-nine")]
    [InlineData("5000", "five hundred")]
    [InlineData("901", "nine hundred")]
    // Non-numeric words must not be coerced into numbers — and "thousand" on its
    // own isn't a number, even where the answer is 1000
    [InlineData("1000", "thousand")]
    [InlineData("80", "banana")]
    [InlineData("80 degrees", "eighty radians")]
    public void Rejects_wrong_number_words(string storedAnswer, string submission) =>
        Assert.False(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // The unit matches but the number doesn't. Once the point or space is stripped the text
    // reads the same, and all five passed until the review of 2026-11-03.
    [InlineData("48; 48 mph", "4.8 mph")]
    [InlineData("48; 48 mph", "4 8 mph")]
    [InlineData("533; 533 bottles; 533.33 bottles", "53.3 bottles")]
    [InlineData("533; 533 bottles; 533.33 bottles", "5.33 bottles")]
    [InlineData("533; 533 bottles; 533.33 bottles", "53333 bottles")]
    public void Rejects_a_wrong_number_with_the_right_unit(string storedAnswer, string submission) =>
        Assert.False(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // ...while the same number, however it's written, still passes
    [InlineData("48; 48 mph", "48.0 mph")]
    [InlineData("48; 48 mph", "48 MPH")]
    [InlineData("533; 533 bottles; 533.33 bottles", "533.330 bottles")]
    [InlineData("1,000 feet", "1000 feet")]
    public void Accepts_the_same_number_with_the_right_unit(string storedAnswer, string submission) =>
        Assert.True(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // A unit stuck to its number is split from it too. Left whole, it went to the text check,
    // which strips the point: "4.8mph" passed for "48 mph" until 2026-12-08, and "$4.8" for "$48".
    [InlineData("48; 48 mph", "4.8mph")]
    [InlineData("48 mph", "4.8-mph")]
    [InlineData("48 mph", "4.8MPH")]
    [InlineData("48mph", "4.8 mph")]             // stored stuck, typed spaced
    [InlineData("$48", "$4.8")]
    [InlineData("10 kg", "1.0kg")]
    [InlineData("50%", "5.0%")]
    [InlineData("2.67%", "2.7%")]                // the hundredths were asked for
    [InlineData("3rd floor", "4th floor")]
    [InlineData("48 mph", " 4.8mph ")]           // spaces round it
    [InlineData("-3°C", "3°C")]                  // the sign is the number's
    [InlineData("12kg of flour", "1.2kg of flour")]
    public void Rejects_a_wrong_number_with_its_unit_stuck_on(string storedAnswer, string submission) =>
        Assert.False(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    [InlineData("48 mph", "48mph")]
    [InlineData("48 mph", "48.0mph")]
    [InlineData("48 mph", "48-mph")]
    [InlineData("48mph", "48 mph")]
    [InlineData("10kg", "10 kg")]
    [InlineData("$5", "$5.00")]
    [InlineData("1,000ft", "1000ft")]
    [InlineData("-3°C", "-3 °C")]
    [InlineData("2.67%", "2.667%")]              // rounds to the hundredths, as a spaced unit does
    [InlineData("2.67%", "2.67 %")]
    [InlineData("10am", "10 am")]
    public void Accepts_the_same_number_with_its_unit_stuck_on(string storedAnswer, string submission) =>
        Assert.True(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // A unit on only one side, or a space in the typed number. The number checks above need a
    // unit on both sides or on neither, so these went to the text check, which strips the point
    // or space, and all passed until 2026-12-13: working out 0.35 and typing "3.5%" was right.
    [InlineData("35", "3.5%")]
    [InlineData("35", "3.5 %")]
    [InlineData("3.5", "35%")]
    [InlineData("35%", "3.5")]
    [InlineData("35%", "the answer is 3.5")]
    [InlineData("65°", "6.5")]
    [InlineData("$70", "7.0")]
    [InlineData("70", "7 0")]
    public void Rejects_a_wrong_number_with_a_unit_on_one_side(string storedAnswer, string submission) =>
        Assert.False(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // ...while the same number still passes with its unit left off, added or spaced
    [InlineData("35%", "35")]
    [InlineData("35%", "35 %")]
    [InlineData("35", "35%")]
    [InlineData("35", "35 %")]
    [InlineData("65°", "65")]
    [InlineData("$70", "70")]
    public void Accepts_the_same_number_with_a_unit_on_one_side(string storedAnswer, string submission) =>
        Assert.True(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // "and" joins number words after a scale word...
    [InlineData("101", "one hundred and one")]
    [InlineData("2005", "two thousand and five")]
    [InlineData("160", "a hundred and sixty")]
    public void And_joins_number_words_after_a_scale_word(string storedAnswer, string submission) =>
        Assert.True(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // ...but between two smaller numbers it lists them. Read as one number, 31, "twelve and
    // nineteen" was refused outright on a question whose answer is those two (found 2026-12-16).
    [InlineData("31", "twelve and nineteen")]
    [InlineData("31", "nineteen and twelve")]
    [InlineData("31 apples", "twelve and nineteen apples")]
    public void And_between_two_smaller_numbers_doesnt_add_them_up(string storedAnswer, string submission) =>
        Assert.False(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Fact]
    public void Two_numbers_in_words_with_and_between_can_be_asked_about()
    {
        var teaser = TeaserWithAnswer("12 and 19");

        Assert.True(teaser.AllowsSecondOpinion("twelve and nineteen"));
        Assert.False(teaser.AllowsSecondOpinion("twelve and twenty"));   // a wrong second number still can't be
    }

    [Theory]
    // Digit groups split by spaces, as many countries write big numbers. Read as the first group
    // with the rest as a unit, "2 750 000" was refused for 2750000 (found 2026-12-16).
    [InlineData("4385112000", "4 385 112 000")]
    [InlineData("2,750,000", "2 750 000")]
    [InlineData("38500", "38 500")]
    [InlineData("-12345", "-12 345")]
    [InlineData("12345.5", "12 345.5")]
    [InlineData("1,250,000 litres", "1 250 000 litres")]
    [InlineData("2750000", "it's 2 750 000")]
    [InlineData("2750000", "2\u00A0750\u00A0000")]   // non-breaking spaces, as pasted text has
    [InlineData("2750000", "2\u202F750\u202F000")]   // narrow ones, as French typing has
    // A list keeps its spaces: closed up into one number, it would be wrong
    [InlineData("160, 320, 480", "160 320 480")]
    public void Accepts_a_number_in_digit_groups_split_by_spaces(string storedAnswer, string submission) =>
        Assert.True(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // Only 1 to 3 digits, then groups of exactly three, make one number
    [InlineData("734", "7 34")]
    [InlineData("31", "3 1")]
    [InlineData("73400", "7 3400")]
    [InlineData("1234567", "1234 567")]
    // Nor with another kind of space, which once went unread as a space (cold review, 2026-12-16)
    [InlineData("734", "7\u00A034")]
    [InlineData("31", "3\u202F1")]
    // Where digits are grouped with spaces, a comma is the decimal point: this is 7340.5
    [InlineData("73405", "7 340,5")]
    public void Rejects_digits_split_by_spaces_that_arent_groups_of_three(string storedAnswer, string submission) =>
        Assert.False(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // A percent is not degrees. Both signs were dropped as punctuation, so "34%" passed for
    // "34°", and by way of a bare "34" beside it too (found 2026-12-16).
    [InlineData("34°", "34%")]
    [InlineData("34°", "34 %")]
    [InlineData("34; 34°", "34%")]
    [InlineData("34; 34°", "34 %")]
    [InlineData("34; 34 degrees", "34%")]
    [InlineData("26%", "26°")]
    [InlineData("26; 26%", "26 °")]
    [InlineData("26; 26 percent", "26°")]
    public void Rejects_a_percent_for_degrees_and_degrees_for_a_percent(string storedAnswer, string submission) =>
        Assert.False(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // A percent sign is the word "percent" and a degree sign "degrees", words after them or not
    [InlineData("26 percent cyclists", "26% cyclists")]
    [InlineData("26 percent cyclists", "26 % cyclists")]
    [InlineData("26%", "26 percent")]
    [InlineData("26%", "26 per cent")]
    [InlineData("34 degrees", "34°")]
    [InlineData("34 degrees tilt", "34° tilt")]
    // ...stuck to a number in words too: it read as "three hundred and" and "forty°" (found 2026-12-16)
    [InlineData("340°", "three hundred and forty°")]
    [InlineData("26%", "twenty-six%")]
    // A degree sign that is part of a scale's name can still be left off
    [InlineData("-12°C", "-12 C")]
    [InlineData("-12°C", "-12C")]
    public void Accepts_a_percent_or_degree_sign_as_its_word(string storedAnswer, string submission) =>
        Assert.True(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // A percent sign added before words changes what they mean: 26 cyclists aren't 26% of them
    [InlineData("26 cyclists", "26% cyclists")]
    [InlineData("26 cyclists", "26 % cyclists")]
    [InlineData("26% cyclists", "26 cyclists")]
    public void Rejects_a_percent_sign_added_or_left_off_before_words(string storedAnswer, string submission) =>
        Assert.False(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // A degree sign rarely does, so it may be left off or added, as before signs counted. These
    // were refused for a while (cold review, 2026-12-16).
    [InlineData("34° tilt", "34 tilt")]
    [InlineData("a 34° bend", "a 34 bend")]
    [InlineData("34°N", "34 N")]
    [InlineData("34 stamps", "34° stamps")]
    public void Accepts_a_degree_sign_left_off_or_added(string storedAnswer, string submission) =>
        Assert.True(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // Other characters typed for the signs are the signs (cold review, 2026-12-16)
    [InlineData("34 degrees", "34˚")]   // a Mac's Option-K
    [InlineData("34 degrees", "34 ˚")]
    [InlineData("34°", "34º")]
    [InlineData("26%", "26％")]
    [InlineData("-12°C", "-12℃")]
    [InlineData("-12℃", "-12°C")]       // and stored that way
    public void Accepts_other_characters_for_the_signs(string storedAnswer, string submission) =>
        Assert.True(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // ...so they still tell a percent from degrees
    [InlineData("34°", "34％")]
    [InlineData("26%; 26", "26˚")]
    // A temperature is in degrees too: "34%" passed by way of the bare "34" (cold review, 2026-12-16)
    [InlineData("34°C; 34", "34%")]
    [InlineData("34°F; 34", "34 %")]
    [InlineData("34℃; 34", "34%")]
    public void Rejects_a_percent_for_degrees_however_the_signs_are_typed(string storedAnswer, string submission) =>
        Assert.False(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Fact]
    public void A_sign_counts_in_the_authors_rulings_but_never_narrows_them()
    {
        var teaser = new BrainTeaser { Answer = "26%; 26 percent cyclists", NotAccepted = "26 cyclists; 26 walkers" };

        // "26 cyclists" ruled out "26% cyclists" once the sign was dropped (found 2026-12-16)
        Assert.False(teaser.RulesOut("26% cyclists"));
        Assert.True(teaser.AcceptsAnswer("26% cyclists"));
        // ...while a ruling still catches what it did before
        Assert.True(teaser.RulesOut("26% walkers"));
    }

    [Fact]
    public void A_ruled_out_percent_is_caught_with_its_sign()
    {
        var teaser = new BrainTeaser { Answer = "34; 34°", NotAccepted = "34 percent" };

        Assert.True(teaser.RulesOut("34%"));
        Assert.True(teaser.RulesOut("34 %"));
    }

    [Fact]
    public void The_authors_ruling_beats_a_degree_sign_left_off()
    {
        Assert.True(new BrainTeaser { Answer = "34° tilt" }.AcceptsAnswer("34 tilt"));
        Assert.False(new BrainTeaser { Answer = "34° tilt", NotAccepted = "34 tilt" }.AcceptsAnswer("34 tilt"));
    }

    [Fact]
    public void The_authors_ruling_beats_a_sign_on_one_side_only()
    {
        // A bare "31" takes "31%" (PR 114), unless the author has ruled the percent out
        Assert.True(new BrainTeaser { Answer = "31; 31 stamps" }.AcceptsAnswer("31%"));

        var ruled = new BrainTeaser { Answer = "31; 31 stamps", NotAccepted = "31 percent" };
        Assert.False(ruled.AcceptsAnswer("31%"));
        Assert.True(ruled.RulesOut("31%"));
    }

    [Theory]
    [InlineData("a keyboard", "a piano")]
    [InlineData("9", "8")]
    [InlineData("9", "90")]
    [InlineData("9.0", "90")]  // "9.0" must not collapse into "90"
    [InlineData("3.14", "314")]
    [InlineData("1,000", "100")]
    [InlineData("12 (a dozen)", "a baker's dozen")]
    // An answer with no letters or digits mustn't match everything else with none.
    // (A blank submission never gets this far: AcceptsAnswer turns it away first.)
    [InlineData("?!", "...")]
    public void Rejects(string storedAnswer, string submission) =>
        Assert.False(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // A ratio or a time is matched part by part, spacing forgiven
    [InlineData("2; 2:1; twice", "2:1")]
    [InlineData("2:1", "2 : 1")]
    [InlineData("3:15", "3:15")]
    // A lead-in before the answer is looked past: the rest is checked on its own
    [InlineData("9; nine", "The answer is 9")]
    [InlineData("9", "I think it's 9")]
    [InlineData("a keyboard", "It's a keyboard")]
    [InlineData("a keyboard", "it’s a keyboard")]   // a phone's curly apostrophe
    [InlineData("9", "answer: nine")]
    [InlineData(Formula24, "the answer is (5-1/5)*5")]
    public void Accepts_ratios_and_answers_after_a_lead_in(string storedAnswer, string submission) =>
        Assert.True(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // "2:1" stripped to its digits once read "21", so a typed "21" passed (found 2026-10-27)
    [InlineData("2; 2:1; twice", "21")]
    [InlineData("2:1", "1:2")]
    [InlineData("3:15", "1:5")]
    // A part too big to read is just wrong. It used to throw, which ended the visitor's page
    [InlineData("2; 2:1; twice", "2:999999999999999999999999999999")]
    [InlineData("2:1", "999999999999999999999999999999:1")]
    // And the other way round: a number isn't a sum or ratio with its digits (PR 74 review)
    [InlineData("21", "2:1")]
    [InlineData("21", "2-1")]
    [InlineData("21", "2+1")]
    [InlineData("21", "2/1")]
    [InlineData("90", "9-0")]
    [InlineData("315", "3:15")]
    [InlineData("2.5", "2/5")]
    // Only whole words come off the front: "itself" doesn't lose its "its"
    [InlineData("elf", "itself")]
    public void Rejects_other_ratios_and_words_that_only_start_like_a_lead_in(string storedAnswer, string submission) =>
        Assert.False(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // A sure lead-in is looked past too. Left on, "I'm pretty sure it's" went to Jev, who read it
    // as a guess and put right answers either side of the bar (found 2026-12-10)
    [InlineData("a teapot", "I'm sure it's a teapot")]
    [InlineData("a teapot", "I'm pretty sure it's a teapot")]
    [InlineData("9; nine", "I’m pretty sure it’s nine")]           // a phone's curly apostrophes
    [InlineData("a teapot", "Im pretty sure its a teapot")]     // or none at all
    [InlineData("a teapot", "I'm fairly sure that it's a teapot")]
    [InlineData("9", "pretty sure it's 9")]
    [InlineData("9", "Pretty sure that it is 9")]
    [InlineData("a teapot", "I'm certain it's a teapot")]
    [InlineData("a teapot", "I’m certain that it’s a teapot")]
    [InlineData("9", "I'm sure, 9")]
    [InlineData("9", "I'm pretty sure the answer is 9")]
    public void Accepts_answers_after_a_sure_lead_in(string storedAnswer, string submission) =>
        Assert.True(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // So is a guess: a bare "a teapot" is as much a guess as "maybe a teapot", so how sure
    // it sounds doesn't change the answer (the author, 2026-12-11)
    [InlineData("a teapot", "maybe a teapot")]
    [InlineData("a teapot", "Maybe it's a teapot?")]
    [InlineData("9", "probably 9")]
    [InlineData("9", "it's probably 9")]
    [InlineData("a teapot", "I guess a teapot")]
    [InlineData("9; nine", "I guess that it's nine")]
    [InlineData("a teapot", "could be a teapot")]
    [InlineData("a teapot", "it could be a teapot")]
    [InlineData("9", "It might be 9")]
    [InlineData("9", "it may be 9")]
    [InlineData("a teapot", "perhaps a teapot")]
    [InlineData("9", "Possibly 9")]
    // Nor does thinking aloud first
    [InlineData("a teapot", "hmm, is it a teapot?")]
    [InlineData("9", "Ummm 9")]
    [InlineData("9", "so it's 9")]
    [InlineData("9", "wait, is it 9?")]
    [InlineData("9", "hm 9")]
    [InlineData("9", "hmmm 9")]
    // The dots after it go too, but not a decimal point or a minus
    [InlineData("9", "hmm... 9")]
    [InlineData("a teapot", "hmm... is it a teapot?")]
    [InlineData("9", "wait… it's 9")]
    [InlineData("9", "hmm...9")]
    [InlineData("a teapot", "Hmm. Is it a teapot?")]
    [InlineData("0.5", "is it .5?")]
    [InlineData("-5", "hmm... -5")]
    [InlineData("9", "hmm, so I think it's 9")]   // four lead-ins
    [InlineData("a teapot", "I'm not sure, a teapot")]
    [InlineData("a teapot", "Im not sure that its a teapot")]
    [InlineData("a teapot", "I’m not sure, maybe it’s a teapot")]   // three lead-ins, one at a time
    public void Accepts_answers_after_a_guess(string storedAnswer, string submission) =>
        Assert.True(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // Nor does asking it: "is it a teapot?" gives the same answer as "a teapot". Left on, it went
    // to Jev, who failed right answers as guesses (the author, 2026-12-19)
    [InlineData("a teapot", "Is it a teapot?")]
    [InlineData("a teapot", "is it a teapot")]
    [InlineData("9; nine", "Is it nine?")]
    [InlineData("2 and 7", "Is it 2 and 7?")]
    [InlineData("2 and 7", "are they 2 and 7?")]
    [InlineData("9", "Is the answer 9?")]
    [InlineData("a teapot", "could it be a teapot?")]
    [InlineData("9", "Would it be 9?")]
    [InlineData("9", "might it be 9?")]
    [InlineData("a teapot", "What about a teapot?")]
    [InlineData("9", "what is 9?")]
    [InlineData("a teapot", "What's a teapot?")]
    [InlineData("a teapot", "what’s a teapot?")]   // a phone's curly apostrophe
    [InlineData("9", "whats 9")]
    [InlineData("a teapot", "I'm not sure, is it maybe a teapot?")]   // three lead-ins, one at a time
    public void Accepts_answers_asked_as_a_question(string storedAnswer, string submission) =>
        Assert.True(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // Punctuation at the end isn't part of the answer. Left on, a ratio or a sum was refused for it...
    [InlineData("2:1", "2:1?")]
    [InlineData("2:1", "Is it 2:1?")]
    [InlineData(Formula24, "is it (5-1/5)*5 ?")]
    [InlineData("2.67", "8/3!")]
    [InlineData("2:1", "2:1.")]
    [InlineData("2:1", "2:1, ")]
    [InlineData("2.67", "8/3…")]
    [InlineData("2:1", "2:1?\n")]        // Enter, then the button: the box keeps the line break
    [InlineData("2:1", "2:1?\u00A0")]    // a non-breaking space
    [InlineData("twenty-six", "twentysix?")]   // run together, it isn't read as a number: the words decide
    public void Accepts_answers_with_punctuation_after_them(string storedAnswer, string submission) =>
        Assert.True(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // ...and a wrong number lost its point or sign and passed for another (found 2026-12-19)
    [InlineData("83", "8.3?")]
    [InlineData("83", "Is it 8.3?")]
    [InlineData("83", "8.3!")]
    [InlineData("83", "8.3…")]
    [InlineData("7 kg; 7.0", "is it 70?")]
    [InlineData("21", "2:1?")]
    [InlineData("21", "2:1.")]
    [InlineData("21", "2:1,")]
    [InlineData("21", "is it 2-1 ?")]
    [InlineData("83", "Is it 8.3?\n")]
    [InlineData("21", "2:1?\t")]
    // Nor does punctuation before it, after a lead-in
    [InlineData("83", "hmm... 8.3")]
    [InlineData("21", "wait... 2:1")]
    [InlineData("48 mph", "so... 4.8 mph")]
    [InlineData("5", "hmm... -5")]
    [InlineData("-5", "hmm... 5")]
    // Nor any mark that keeps the number from being read
    [InlineData("83", "8.3)")]
    [InlineData("5", "hmm... -5)")]
    [InlineData("83", "is it \"8.3\"?")]
    [InlineData("83", "is it ~8.3?")]
    [InlineData("83; 83°", "8.3)")]
    [InlineData("21", "\"2:1\"")]
    [InlineData("4 and 83", "\"4 and 8.3\"")]
    [InlineData("9", "?")]
    public void Punctuation_after_a_wrong_answer_never_makes_it_right(string storedAnswer, string submission) =>
        Assert.False(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // The rest still has to be an accepted answer on its own...
    [InlineData("9", "I'm pretty sure it's 8")]
    [InlineData("9", "I'm sure it's 9 or 10")]
    [InlineData("a teapot", "I'm certain it's not a teapot")]
    [InlineData("a teapot", "pretty sure it's a violin")]
    [InlineData("a teapot", "maybe not a teapot")]
    [InlineData("9", "probably 9 or 10")]
    [InlineData("9", "I guess 8")]
    [InlineData("a teapot", "could be a violin")]
    [InlineData("a teapot", "I'm not sure, a teapot or a violin")]
    [InlineData("9", "Is it 8?")]
    [InlineData("9", "is it 9 or 10?")]
    [InlineData("2 and 7", "Are they 3 and 6?")]
    [InlineData("a teapot", "is it not a teapot?")]
    [InlineData("a teapot", "Is the answer a violin?")]
    [InlineData("a teapot", "could it be a violin?")]
    [InlineData("9", "it might be 8")]
    [InlineData("9", "what is the answer?")]
    [InlineData("a teapot", "perhaps not a teapot")]
    [InlineData("9", "hmm, 8 or 9")]
    // ...and only whole words come off: "surefire" keeps its "sure", "item" its
    // "it" and "soap" its "so"
    [InlineData("fire", "pretty surefire")]
    [InlineData("em", "is item")]
    [InlineData("ap", "soap")]
    public void A_lead_in_never_makes_a_wrong_answer_right(string storedAnswer, string submission) =>
        Assert.False(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // Only at the start: after the answer the words stay on, as with every lead-in
    [InlineData("a teapot", "A teapot, I'm pretty sure")]
    [InlineData("a teapot", "a teapot maybe")]
    public void Lead_in_words_after_the_answer_are_left_for_Jev(string storedAnswer, string submission) =>
        Assert.False(TeaserWithAnswer(storedAnswer).AcceptsAnswer(submission));

    [Theory]
    // Two typings of one answer share a key, so Jev is asked about it once...
    [InlineData("Right behind the leader!", "right behind the leader")]
    [InlineData("2 - 1", "2-1")]
    [InlineData("I'm in 2nd", "im in 2nd")]
    public void Typings_of_one_answer_share_a_key(string one, string other) =>
        Assert.Equal(BrainTeaser.AnswerKey(one), BrainTeaser.AnswerKey(other));

    [Theory]
    // ...but different numbers never do, or a verdict on one would be reused for the other
    // (PR 74 review: "2-1" passed by Jev once made a typed "21" right)
    [InlineData("2-1", "21")]
    [InlineData("2:1", "21")]
    [InlineData("2.5 hrs", "25 hrs")]
    [InlineData("1/2", "12")]
    [InlineData("2 1", "21")]
    [InlineData("-3", "3")]
    public void Different_numbers_never_share_a_key(string one, string other) =>
        Assert.NotEqual(BrainTeaser.AnswerKey(one), BrainTeaser.AnswerKey(other));

    [Theory]
    // Nor do different units: the checker tells them apart, so a verdict on "34 tilt" reused for
    // "34% tilt" would have passed it (cold review, 2026-12-16)
    [InlineData("34%", "34°")]
    [InlineData("34%", "34")]
    [InlineData("34% tilt", "34 tilt")]
    [InlineData("34% tilt", "34° tilt")]
    public void Different_units_never_share_a_key(string one, string other) =>
        Assert.NotEqual(BrainTeaser.AnswerKey(one), BrainTeaser.AnswerKey(other));

    [Theory]
    // ...while one sign typed two ways still does
    [InlineData("34˚", "34°")]
    [InlineData("26％", "26%")]
    public void One_sign_typed_two_ways_shares_a_key(string one, string other) =>
        Assert.Equal(BrainTeaser.AnswerKey(one), BrainTeaser.AnswerKey(other));
}
