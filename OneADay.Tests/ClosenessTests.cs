using Microsoft.Extensions.Logging.Abstractions;
using OneADay.Models;
using OneADay.Services;
using static OneADay.Models.ClosenessBand;

namespace OneADay.Tests;

/// <summary>
/// The closeness meter's rules (PRD 02; author's decisions, 2026-11-26): which questions get one,
/// which typed answers get a reading, the three bands, and each visitor's two readings a
/// question a day (five until the cold review of 2026-11-27). Every question here is made up.
/// </summary>
public class ClosenessTests
{
    private static BrainTeaser Teaser(string answer, bool noMeter = false) =>
        new() { Question = "How many marbles are in the jar?", Answer = answer, NoClosenessMeter = noMeter };

    // ---- the bands ------------------------------------------------------------------------

    [Theory]
    // The author's example (issue 72): 500 for 533 is close. Close is within 53.3 of it.
    [InlineData(533, 500, Close)]
    [InlineData(533, 480, Close)]
    [InlineData(533, 479, Warm)]
    [InlineData(533, 586, Close)]
    [InlineData(533, 587, Warm)]
    // Warm is within 159.9, exactly at the edge included.
    [InlineData(533, 373.1, Warm)]
    [InlineData(533, 373, Cold)]
    [InlineData(533, 692.9, Warm)]
    [InlineData(533, 693, Cold)]
    [InlineData(533, 0, Cold)]
    // At exactly a tenth.
    [InlineData(100, 90, Close)]
    [InlineData(100, 89, Warm)]
    // Under 50, distance is measured against 50: Close within 5, Warm within 15, so a small
    // answer never gets a pinpoint reading.
    [InlineData(16, 21, Close)]
    [InlineData(16, 11, Close)]
    [InlineData(16, 22, Warm)]
    [InlineData(16, 31, Warm)]
    [InlineData(16, 32, Cold)]
    [InlineData(16, 1, Warm)]
    [InlineData(16, 0, Cold)]
    // Measured against the answer's size, whichever side of zero it's on.
    [InlineData(-100, -91, Close)]
    public void A_wrong_number_falls_in_a_band_by_how_far_off_it_is(double answer, double guess, ClosenessBand expected)
    {
        Assert.Equal(expected, Closeness.Band((decimal)answer, (decimal)guess));
    }

    [Fact]
    public void Numbers_too_far_apart_to_subtract_are_cold_not_a_crash()
    {
        Assert.Equal(Cold, Closeness.Band(decimal.MaxValue, decimal.MinValue));
    }

    // ---- which questions get a meter -----------------------------------------------------------

    [Theory]
    [InlineData("533", 533)]
    [InlineData("10", 10)]                                       // the smallest that gets one
    [InlineData("35 mph; 35", 35)]                               // a number with a unit
    [InlineData("five hundred", 500)]
    [InlineData("five thousand", 5000)]                          // a scale word that is the number itself
    [InlineData("-40", -40)]
    [InlineData("12 (a dozen)", 12)]
    // Other wordings of the same number, more exact or with another number beside it
    [InlineData("212.5; 212; 212 1/2; 212 and a half", 212.5)]
    [InlineData("70; 70 apples; 70 apples and 30 pears", 70)]
    public void A_single_number_of_ten_or_more_gets_a_meter(string answer, double expected)
    {
        var teaser = Teaser(answer);

        Assert.Equal((decimal)expected, teaser.ClosenessAnswer());
        Assert.True(teaser.ShowsClosenessMeter());
    }

    [Theory]
    [InlineData("9")]                                            // under 10: "Close" for nearly any guess
    [InlineData("a teapot; teapot")]                             // words
    [InlineData("a dozen; 12")]                                  // the first answer is words
    [InlineData("Room 101")]                                     // words first, the number later
    [InlineData("2:1")]                                          // a ratio
    [InlineData("12:30")]                                        // a time
    [InlineData("12 * 2")]                                       // a formula, even one starting with a number
    [InlineData("24; 3*8")]                                      // a formula among the answers
    [InlineData("12; 15")]                                       // two different numbers
    [InlineData("100; 101")]
    // Two numbers in the first answer, not one (cold review of 2026-11-27)
    [InlineData("15 and 20")]
    [InlineData("15 cows and 20 chickens")]
    [InlineData("25 to 1")]
    [InlineData("12 : 30")]
    // Fifteen million, not 15 with a unit
    [InlineData("15 million")]
    [InlineData("3 thousand marbles")]
    // An explanation question, even one that starts with a number
    [InlineData("12 coins on each pan first, then weigh the heavier group of twelve again")]
    [InlineData("")]
    public void Other_answers_get_no_meter(string answer)
    {
        var teaser = Teaser(answer);

        Assert.Null(teaser.ClosenessAnswer());
        Assert.False(teaser.ShowsClosenessMeter());
    }

    [Fact]
    public void The_authors_tick_turns_the_meter_off_without_changing_what_it_would_measure_from()
    {
        var teaser = Teaser("533", noMeter: true);

        Assert.Equal(533m, teaser.ClosenessAnswer());   // admin says what it would do
        Assert.False(teaser.ShowsClosenessMeter());
        Assert.Null(teaser.NumberForMeter("500"));
    }

    [Fact]
    public void The_meter_is_on_unless_the_author_ticks_it_off()
    {
        Assert.False(new BrainTeaser().NoClosenessMeter);
        Assert.True(Teaser("533").ShowsClosenessMeter());
    }

    // ---- which typed answers get a reading ------------------------------------------------------

    [Theory]
    [InlineData("533", "500", 500)]
    [InlineData("533", "I think it's 500", 500)]
    [InlineData("533", "500 marbles", 500)]
    [InlineData("533", "five hundred", 500)]
    [InlineData("640", "five hundred and six", 506)]               // "and" after a scale word joins
    [InlineData("533", "500, final answer 500", 500)]            // the same number twice is one
    [InlineData("533", "500, no one would say more", 500)]       // a lone "one" isn't a second number
    // Minus signs count (cold review of 2026-11-27)
    [InlineData("-40", "-38", -38)]
    [InlineData("-40", "it's -38", -38)]
    [InlineData("-40", "minus 35", -35)]
    [InlineData("-40", "negative thirty five", -35)]
    [InlineData("533", "-500", -500)]
    [InlineData("20", "day-16", 16)]                             // a hyphen after a word isn't a minus
    // Commas between digits, where the answer runs to thousands
    [InlineData("15,000", "14,500", 14500)]
    [InlineData("15,000", "1,000", 1000)]
    public void A_typed_answer_naming_one_number_gets_a_reading(string answer, string typed, double expected)
    {
        Assert.Equal((decimal)expected, Teaser(answer).NumberForMeter(typed));
    }

    [Theory]
    [InlineData("500 or 520")]                                   // one answer can't ask about two
    [InlineData("between 500 and 600")]
    [InlineData("500*1")]
    [InlineData("2-1")]                                          // a minus between two numbers isn't a sign
    [InlineData("five, six")]                                    // two numbers, not 11
    [InlineData("five and six")]
    [InlineData("500,520")]                                      // likelier two numbers than 500,520, for 533
    [InlineData("1,000")]
    [InlineData("a lot")]
    [InlineData("")]
    public void A_typed_answer_naming_no_number_or_several_gets_none(string typed)
    {
        Assert.Null(Teaser("533").NumberForMeter(typed));
    }

    [Fact]
    public void A_question_without_a_meter_reads_no_typed_number()
    {
        Assert.Null(Teaser("a teapot").NumberForMeter("500"));
        Assert.Null(Teaser("9").NumberForMeter("8"));
    }

    [Theory]
    [InlineData("533; 533 marbles", 533)]
    [InlineData("212.5; 212", 212)]                              // any accepted wording's number
    [InlineData("212.5; 212", 212.5)]
    [InlineData("12.67; 12.67 litres", 12.667)]                  // rounds to an answer written to the hundredths
    public void An_accepted_answers_number_is_known_as_right(string answer, double typed)
    {
        Assert.True(Teaser(answer).IsAcceptedNumber((decimal)typed));
    }

    [Theory]
    [InlineData("533; 533 marbles", 532)]
    [InlineData("533; 533 marbles", 533.4)]                      // near isn't right
    [InlineData("212.5; 212", 213)]
    [InlineData("12.67; 12.67 litres", 12.7)]                    // fewer places
    [InlineData("12.67; 12.67 litres", 12.675)]                  // rounds to 12.68
    public void Any_other_number_is_not(string answer, double typed)
    {
        Assert.False(Teaser(answer).IsAcceptedNumber((decimal)typed));
    }

    // ---- two readings a question a day for each address -----------------------------------------

    private static readonly Guid Jar = Guid.Parse("4b1f0c2e-8a57-4d2b-9c61-1e3f5a7b9d02");
    private static readonly Guid Pond = Guid.Parse("c3d2e1f0-1a2b-4c3d-8e4f-5a6b7c8d9e0f");
    private static readonly DateOnly Monday = new(2026, 11, 23);

    [Fact]
    public void Each_address_gets_two_different_numbers_read_a_question_a_day()
    {
        var readings = new ClosenessReadings();

        Assert.Equal(ReadingAllowance.Granted, readings.Take("203.0.113.7", Jar, 100, Monday));
        Assert.Equal(ReadingAllowance.Granted, readings.Take("203.0.113.7", Jar, 200, Monday));
        Assert.Equal(ReadingAllowance.UsedUp, readings.Take("203.0.113.7", Jar, 300, Monday));
    }

    [Fact]
    public void A_number_already_read_today_is_read_again_for_nothing()
    {
        var readings = new ClosenessReadings();
        readings.Take("203.0.113.7", Jar, 100, Monday);
        readings.Take("203.0.113.7", Jar, 200, Monday);

        Assert.Equal(ReadingAllowance.Granted, readings.Take("203.0.113.7", Jar, 200, Monday));
        Assert.Equal(ReadingAllowance.Granted, readings.Take("203.0.113.7", Jar, 200.0001m, Monday));   // the same, to 3 places
        Assert.Equal(ReadingAllowance.UsedUp, readings.Take("203.0.113.7", Jar, 201, Monday));
    }

    [Fact]
    public void Repeating_a_number_never_spends_a_reading()
    {
        var readings = new ClosenessReadings();
        readings.Take("203.0.113.7", Jar, 500, Monday);
        readings.Take("203.0.113.7", Jar, 500, Monday);
        readings.Take("203.0.113.7", Jar, 500, Monday);

        Assert.Equal(ReadingAllowance.Granted, readings.Take("203.0.113.7", Jar, 400, Monday));
    }

    [Fact]
    public void Another_address_or_another_question_has_its_own_two()
    {
        var readings = new ClosenessReadings();
        readings.Take("203.0.113.7", Jar, 100, Monday);
        readings.Take("203.0.113.7", Jar, 200, Monday);

        Assert.Equal(ReadingAllowance.Granted, readings.Take("198.51.100.9", Jar, 300, Monday));
        Assert.Equal(ReadingAllowance.Granted, readings.Take("203.0.113.7", Pond, 300, Monday));
    }

    [Fact]
    public void A_new_day_brings_two_more()
    {
        var readings = new ClosenessReadings();
        readings.Take("203.0.113.7", Jar, 100, Monday);
        readings.Take("203.0.113.7", Jar, 200, Monday);

        Assert.Equal(ReadingAllowance.Granted, readings.Take("203.0.113.7", Jar, 300, Monday.AddDays(1)));
    }

    [Fact]
    public void Visitors_with_no_known_address_share_one_two()
    {
        var readings = new ClosenessReadings();
        readings.Take(null, Jar, 100, Monday);
        readings.Take(null, Jar, 200, Monday);

        Assert.Equal(ReadingAllowance.UsedUp, readings.Take(null, Jar, 300, Monday));
        Assert.Equal(ReadingAllowance.Granted, readings.Take("203.0.113.7", Jar, 300, Monday));
    }

    [Fact]
    public void Past_the_most_visitors_a_day_a_new_one_gets_no_meter_and_the_rest_carry_on()
    {
        var readings = new ClosenessReadings(maxVisitors: 2);
        readings.Take("203.0.113.1", Jar, 100, Monday);
        readings.Take("203.0.113.2", Jar, 100, Monday);

        Assert.Equal(ReadingAllowance.Unavailable, readings.Take("203.0.113.3", Jar, 100, Monday));
        Assert.Equal(ReadingAllowance.Granted, readings.Take("203.0.113.1", Jar, 200, Monday));
        // A new day starts the count again.
        Assert.Equal(ReadingAllowance.Granted, readings.Take("203.0.113.3", Jar, 100, Monday.AddDays(1)));
    }

    [Fact]
    public void The_limit_counts_visitors_not_the_questions_they_read()
    {
        // Cold review of 2026-11-27: one visitor reading two questions took two places.
        var readings = new ClosenessReadings(maxVisitors: 2);
        readings.Take("203.0.113.1", Jar, 100, Monday);
        readings.Take("203.0.113.1", Pond, 100, Monday);

        Assert.Equal(ReadingAllowance.Granted, readings.Take("203.0.113.2", Jar, 100, Monday));
        Assert.Equal(ReadingAllowance.Unavailable, readings.Take("203.0.113.3", Jar, 100, Monday));
    }

    [Fact]
    public void The_site_tracks_up_to_twenty_thousand_visitors_a_day()
    {
        // A few hundred bytes each, a few megabytes in all, on a machine with 512 MB.
        var readings = new ClosenessReadings();
        for (var i = 0; i < 20_000; i++)
        {
            Assert.Equal(ReadingAllowance.Granted, readings.Take($"visitor-{i}", Jar, 100, Monday));
        }

        Assert.Equal(ReadingAllowance.Unavailable, readings.Take("one-too-many", Jar, 100, Monday));
    }

    // ---- the meter itself --------------------------------------------------------------------------

    [Fact]
    public void The_meter_reads_a_wrong_number_and_stops_after_two()
    {
        var meter = new ClosenessMeter(NullLogger<ClosenessMeter>.Instance);
        var teaser = Teaser("533");

        Assert.Equal(new ClosenessReading(Close), meter.Read(teaser, "500", "203.0.113.7"));
        Assert.Equal(new ClosenessReading(Warm), meter.Read(teaser, "420", "203.0.113.7"));

        Assert.Equal(ClosenessReading.UsedUp, meter.Read(teaser, "100", "203.0.113.7"));
        Assert.True(meter.Read(teaser, "100", "203.0.113.7")!.IsUsedUp);
        Assert.Equal(new ClosenessReading(Close), meter.Read(teaser, "500", "203.0.113.7"));   // read before
    }

    [Fact]
    public void The_minus_sign_is_measured_too()
    {
        var meter = new ClosenessMeter(NullLogger<ClosenessMeter>.Instance);

        Assert.Equal(new ClosenessReading(Close), meter.Read(Teaser("-40"), "-38", "203.0.113.7"));
        Assert.Equal(new ClosenessReading(Cold), meter.Read(Teaser("533"), "-500", "203.0.113.8"));
    }

    [Fact]
    public void The_right_number_says_so_and_costs_no_reading()
    {
        // Cold review of 2026-11-27: "about 533", graded wrong while Jev is off, read Close.
        var meter = new ClosenessMeter(NullLogger<ClosenessMeter>.Instance);
        var teaser = Teaser("533; 533 marbles");

        Assert.Equal(ClosenessReading.RightNumber, meter.Read(teaser, "about 533", "203.0.113.7"));
        Assert.False(ClosenessReading.RightNumber.IsUsedUp);
        Assert.Equal(new ClosenessReading(Cold), meter.Read(teaser, "100", "203.0.113.7"));
        Assert.Equal(new ClosenessReading(Cold), meter.Read(teaser, "200", "203.0.113.7"));
        Assert.Equal(ClosenessReading.RightNumber, meter.Read(teaser, "533 glass marbles", "203.0.113.7"));
    }

    [Fact]
    public void The_meter_has_nothing_to_say_where_there_is_no_reading_to_take()
    {
        var meter = new ClosenessMeter(NullLogger<ClosenessMeter>.Instance);

        Assert.Null(meter.Read(Teaser("a teapot"), "500", "203.0.113.7"));
        Assert.Null(meter.Read(Teaser("533", noMeter: true), "500", "203.0.113.7"));
        Assert.Null(meter.Read(Teaser("533"), "500 or 520", "203.0.113.7"));
        Assert.Null(meter.Read(Teaser("533"), "a lot", "203.0.113.7"));
    }

    [Fact]
    public void Past_the_most_visitors_a_day_the_meter_says_nothing_rather_than_used_up()
    {
        var meter = new ClosenessMeter(NullLogger<ClosenessMeter>.Instance, new ClosenessReadings(maxVisitors: 1));
        var teaser = Teaser("533");
        meter.Read(teaser, "500", "203.0.113.1");

        // A visitor who never had a reading isn't told they've had them all.
        Assert.Null(meter.Read(teaser, "500", "203.0.113.2"));
        Assert.Equal(new ClosenessReading(Warm), meter.Read(teaser, "420", "203.0.113.1"));
    }

    [Fact]
    public void Answers_with_no_reading_spend_none()
    {
        var meter = new ClosenessMeter(NullLogger<ClosenessMeter>.Instance);
        var teaser = Teaser("533");
        for (var i = 0; i < 10; i++)
        {
            meter.Read(teaser, $"{i} or {i + 1}", "203.0.113.7");
        }

        Assert.Equal(new ClosenessReading(Close), meter.Read(teaser, "500", "203.0.113.7"));
    }
}
