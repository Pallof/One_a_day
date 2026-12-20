using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// The order an answer is judged in (PRD 02): the checker, then the author's rulings, then an
/// earlier verdict of Jev's, and only then Jev itself, where the question allows a second opinion.
/// </summary>
public sealed class AnswerGraderTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private readonly FakeJudge _jev = new();

    private static readonly BrainTeaser Place = TeaserFactory.On("2026-08-12", "You pass the runner in second place. Where are you now?",
        answer: "second; 2nd; 2");
    private static readonly BrainTeaser Speed = TeaserFactory.On("2026-08-13", "What's the average speed?", answer: "48; 48 mph");
    private static readonly BrainTeaser Formula = TeaserFactory.On("2026-08-14", "Make 24 from 5, 5, 5 and 1.", answer: "5*(5-(1/5))");
    private static readonly BrainTeaser Train = TeaserFactory.On("2026-08-15", "How many times faster is the train?",
        answer: "2; 2:1; twice; 2 to 1");
    private static readonly BrainTeaser Hours = TeaserFactory.On("2026-08-16", "How long does it take?", answer: "2.5 hours; two and a half hours");
    private static readonly BrainTeaser Keyboard = TeaserFactory.On("2026-08-17", "What has keys but opens no locks?", answer: "a keyboard; keyboard");
    private static readonly BrainTeaser Ratio = TeaserFactory.On("2026-08-18", "Fast to slow, as a ratio?", answer: "2:1");
    private static readonly BrainTeaser Clock = TeaserFactory.On("2026-08-19", "What time does the clock show?", answer: "3:15");
    private static readonly BrainTeaser Floor = TeaserFactory.On("2026-08-20", "Which floor is the office on?", answer: "3rd floor");

    private AnswerGrader Grader(JevOptions? options = null) =>
        new(_jev, new JudgedAnswerStore(_env), Options.Create(options ?? GradingTestServices.On()), NullLogger<AnswerGrader>.Instance);

    [Fact]
    public async Task What_the_checker_accepts_never_goes_to_Jev()
    {
        Assert.True(await Grader().IsCorrectAsync(Place, "2nd"));
        Assert.Empty(_jev.Asked);
    }

    [Fact]
    public async Task A_sure_lead_in_or_a_guess_is_looked_past_before_Jev_is_asked()
    {
        // Jev read "I'm pretty sure it's" as a guess and put right answers either side of the
        // bar (found 2026-12-10). The checker takes it off first, so Jev never sees them.
        _jev.Chance = _ => 0.66;
        var planet = TeaserFactory.On("2026-08-21", "Which planet is closest to the sun?", answer: "Mercury");

        Assert.True(await Grader().IsCorrectAsync(planet, "I'm pretty sure it's Mercury"));
        Assert.True(await Grader().IsCorrectAsync(planet, "I’m certain it’s Mercury"));
        Assert.True(await Grader().IsCorrectAsync(planet, "maybe Mercury"));
        Assert.True(await Grader().IsCorrectAsync(planet, "Is it Mercury?"));   // found 2026-12-19
        Assert.Empty(_jev.Asked);
    }

    [Fact]
    public async Task The_authors_ruling_looks_past_a_lead_in_too()
    {
        _jev.Chance = _ => 0.95;
        var planet = TeaserFactory.On("2026-08-21", "Which planet is closest to the sun?", answer: "Mercury");
        planet.NotAccepted = "Venus";

        Assert.False(await Grader().IsCorrectAsync(planet, "I'm pretty sure it's Venus"));
        Assert.False(await Grader().IsCorrectAsync(planet, "probably Venus"));
        Assert.False(await Grader().IsCorrectAsync(planet, "Is it Venus?"));
        Assert.Empty(_jev.Asked);
    }

    [Fact]
    public async Task Jev_can_pass_what_the_checker_turned_down_and_the_verdict_is_kept()
    {
        _jev.Chance = _ => 0.95;

        Assert.True(await Grader().IsCorrectAsync(Place, "right behind the leader"));
        Assert.Equal(Place.AcceptedAnswers(), _jev.LastAccepted);

        // Kept on disk, and found again however it's typed: a new grader, as after a restart.
        Assert.True(await Grader().IsCorrectAsync(Place, "Right behind the leader!"));
        Assert.Single(_jev.Asked);
    }

    [Fact]
    public async Task Below_the_bar_is_wrong_and_the_verdict_is_kept_too()
    {
        _jev.Chance = _ => 0.89;
        var grader = Grader(GradingTestServices.On(threshold: 0.9));

        Assert.False(await grader.IsCorrectAsync(Place, "near the front"));
        Assert.False(await grader.IsCorrectAsync(Place, "near the front"));
        Assert.Single(_jev.Asked);
    }

    [Fact]
    public async Task A_kept_verdict_is_judged_against_todays_bar()
    {
        // The chance is kept, not a yes or no, so moving the bar regrades it without asking again.
        _jev.Chance = _ => 0.8;
        Assert.True(await Grader(GradingTestServices.On(threshold: 0.7)).IsCorrectAsync(Place, "right behind the leader"));

        Assert.False(await Grader(GradingTestServices.On(threshold: 0.9)).IsCorrectAsync(Place, "right behind the leader"));
        Assert.True(await Grader(GradingTestServices.On(threshold: 0.75)).IsCorrectAsync(Place, "right behind the leader"));
        Assert.Single(_jev.Asked);
    }

    [Fact]
    public async Task Exactly_the_bar_counts_as_right()
    {
        _jev.Chance = _ => 0.7;

        Assert.True(await Grader(GradingTestServices.On(threshold: 0.7)).IsCorrectAsync(Place, "right behind the leader"));
    }

    [Fact]
    public void The_shipped_bars_sit_where_the_trials_put_them()
    {
        // 2026-10-28, 47 answers sent twice: no wrong one scored above 0.49 and no right one
        // below 0.73, so a word bar outside that gap marks a tried answer the wrong way. On an
        // explanation question a wrong-reason answer reached 0.60, so that bar sits above it too.
        // The number bar is higher (author's decision, 2026-11-26, issue 75), but under 0.85,
        // which turns down loosely worded right answers. The code's defaults are the same, so a
        // test or a missing setting grades as the live site does.
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(FindRepoRoot(), "OneADay", "appsettings.json")));
        var jev = doc.RootElement.GetProperty(JevOptions.Section);
        var (word, number, explanation) = (jev.GetProperty("Threshold").GetDouble(),
            jev.GetProperty("NumberThreshold").GetDouble(), jev.GetProperty("ExplanationThreshold").GetDouble());

        Assert.InRange(word, 0.5, 0.73);
        Assert.InRange(explanation, 0.61, 0.73);
        Assert.InRange(number, word + 0.01, 0.84);
        var defaults = new JevOptions();
        Assert.Equal((word, number, explanation), (defaults.Threshold, defaults.NumberThreshold, defaults.ExplanationThreshold));
    }

    [Fact]
    public async Task No_verdict_is_wrong_and_asked_again_next_time()
    {
        // Jev down or slow. Kept, a "wrong" from an outage would stick to a right answer for good.
        var grader = Grader();

        Assert.False(await grader.IsCorrectAsync(Place, "right behind the leader"));
        Assert.False(await grader.IsCorrectAsync(Place, "right behind the leader"));
        Assert.Equal(2, _jev.Asked.Count);
    }

    [Fact]
    public async Task A_formula_question_never_goes_to_Jev()
    {
        _jev.Chance = _ => 0.99;

        Assert.False(await Grader().IsCorrectAsync(Formula, "five times five minus one"));
        Assert.Empty(_jev.Asked);
    }

    [Theory]
    // A number must be the right number to reach Jev at all...
    [InlineData("about 50", false)]
    [InlineData("fifty, roughly", false)]
    // ...and where every accepted answer is a number, the submission must give one
    [InlineData("the harmonic mean", false)]
    [InlineData("48 on average", true)]
    [InlineData("forty-eight, since the slow half takes longer", true)]
    public async Task On_a_number_question_only_the_right_number_reaches_Jev(string typed, bool asked)
    {
        _jev.Chance = _ => 0.99;

        Assert.Equal(asked, await Grader().IsCorrectAsync(Speed, typed));
        Assert.Equal(asked, _jev.Asked.Count == 1);
    }

    [Theory]
    // Where the accepted answers include a number, wording without one can be asked about,
    // but a wrong number still can't
    [InlineData("right behind the leader", true)]
    [InlineData("1st place", false)]
    public async Task Where_the_answers_include_a_number_a_wrong_number_never_reaches_Jev(string typed, bool asked)
    {
        _jev.Chance = _ => 0.99;

        await Grader().IsCorrectAsync(Place, typed);

        Assert.Equal(asked, _jev.Asked.Count == 1);
    }

    [Theory]
    // PR 74 review: numbers inside an answer count too, and must come in its order...
    [InlineData("ratio", "21", false)]
    [InlineData("ratio", "1:2", false)]
    [InlineData("ratio", "3:1", false)]
    [InlineData("ratio", "2 to 1", true)]
    [InlineData("ratio", "two for every one", true)]
    [InlineData("ratio", "two to 1", true)]       // read in the order written, words or digits
    [InlineData("ratio", "twice as many", true)]
    [InlineData("clock", "3:51", false)]
    [InlineData("clock", "quarter past three", true)]
    [InlineData("floor", "4th floor", false)]
    [InlineData("floor", "7", false)]
    [InlineData("floor", "third floor", true)]
    [InlineData("floor", "the 3rd one up", true)]   // "one" here isn't a number
    // ...and naming a wrong number beside the right one doesn't get past
    [InlineData("speed", "50 or 48", false)]
    [InlineData("speed", "not 48, 50", false)]
    [InlineData("speed", "48 (forty-eight)", true)]
    public async Task Every_number_typed_must_be_one_answers_numbers_in_its_order(string question, string typed, bool asked)
    {
        _jev.Chance = _ => 0.99;
        var teaser = question switch { "ratio" => Ratio, "clock" => Clock, "floor" => Floor, _ => Speed };

        await Grader().IsCorrectAsync(teaser, typed);

        Assert.Equal(asked, _jev.Asked.Count == 1);
    }

    [Theory]
    // An answer written to the hundredths: a number typed to more places that rounds to it is
    // its number, so the wording round it can be asked about; one that doesn't round to it can't.
    [InlineData("roughly 2.667 metres", true)]
    [InlineData("roughly 2.7 metres", false)]
    public async Task A_number_that_rounds_to_an_answer_stored_to_the_hundredths_is_its_number(string typed, bool asked)
    {
        _jev.Chance = _ => 0.99;
        var rope = TeaserFactory.On("2026-08-22", "How long is each piece of rope?", answer: "2.67 metres");

        await Grader().IsCorrectAsync(rope, typed);

        Assert.Equal(asked, _jev.Asked.Count == 1);
    }

    [Fact]
    public async Task Two_numbers_written_in_words_reach_Jev()
    {
        // "twelve and nineteen" read as one number, 31, so it was refused without asking (found 2026-12-16).
        _jev.Chance = _ => 0.99;
        var pair = TeaserFactory.On("2026-08-23", "Which two numbers are missing?", answer: "12 and 19");

        Assert.True(await Grader().IsCorrectAsync(pair, "twelve and nineteen"));
        Assert.Single(_jev.Asked);
    }

    private const string Method = "Put 1 pill of type 1, 2 of type 2, and so on up to 25 of type 25, and weigh them all at once";

    [Theory]
    // 2026-11-03 trial: a right method names its own numbers, and in its own order...
    [InlineData("Every 0.1g over 325g is one heavy pill, so the extra tells you the type", true)]
    [InlineData("25 of type 25 down to 1 of type 1, then weigh", true)]
    // ...but an answer with no letters or digits still never goes
    [InlineData("?", false)]
    public async Task On_an_explanation_question_any_numbers_can_be_asked_about(string typed, bool asked)
    {
        _jev.Chance = _ => 0.99;
        var explained = TeaserFactory.On("2026-08-21", "How can you find the heavy type with one reading?",
            answer: $"{Method}; Use a different number of pills of each type and weigh them together");

        await Grader().IsCorrectAsync(explained, typed);

        Assert.Equal(asked, _jev.Asked.Count == 1);
    }

    /// <summary>A made-up yes-or-no question that wants the reason: every accepted answer starts "No".</summary>
    private static readonly BrainTeaser WhyNot = TeaserFactory.On("2026-08-22",
        "A stranger offers to swap your dry umbrella for one with a hole in it. Should you swap? Answer yes or no, and give your reason.",
        answer: "No, the umbrella with a hole in it would let the rain through, so mine is better; " +
                "No, because a dry umbrella keeps me dry and the holed one would not do that");

    /// <summary>A fingerprint as it was made before 2026-12-10: the question and its answers alone.</summary>
    private static string FingerprintBeforeInstructions(BrainTeaser teaser) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
            teaser.Question + "\n" + string.Join("\n", teaser.AcceptedAnswers()))))[..16];

    [Fact]
    public async Task An_explanation_question_sends_Jev_the_instructions_that_grade_the_reason()
    {
        // 2026-12-10: asked only for the same answer, Jev passed "no lol" at 0.93 on a real
        // question like this one, as "no" was the answer and the rest read as extra words.
        _jev.Chance = _ => 0.03;

        await Grader().IsCorrectAsync(WhyNot, "no lol");

        Assert.Equal(JevInstructions.SameReason, _jev.LastInstructions);
    }

    [Fact]
    public async Task A_word_question_sends_Jev_the_instructions_that_allow_extra_words()
    {
        _jev.Chance = _ => 0.95;

        await Grader().IsCorrectAsync(Place, "right behind the leader");

        Assert.Equal(JevInstructions.SameAnswer, _jev.LastInstructions);
    }

    [Fact]
    public async Task A_verdict_kept_under_other_instructions_is_asked_again()
    {
        // Kept before 2026-12-10, when "no lol" passed: the question is asked another way now,
        // so the old verdict no longer stands, and the answer is judged again.
        _env.WriteDataFile(JudgedAnswerStore.FileName, JsonSerializer.Serialize(new[]
        {
            new JudgedAnswer { TeaserId = WhyNot.Id, Submission = "no lol", Chance = 0.93, Against = FingerprintBeforeInstructions(WhyNot) },
        }));
        _jev.Chance = _ => 0.03;

        Assert.False(await Grader().IsCorrectAsync(WhyNot, "no lol"));
        Assert.Equal(["no lol"], _jev.Asked);
    }

    [Fact]
    public async Task A_verdict_kept_under_the_original_instructions_still_stands()
    {
        // A word question is asked as it always was, so its verdicts from before 2026-12-10, and
        // the author's agreements with them, still count: nothing to ask again or review again.
        _env.WriteDataFile(JudgedAnswerStore.FileName, JsonSerializer.Serialize(new[]
        {
            new JudgedAnswer { TeaserId = Place.Id, Submission = "right behind the leader", Chance = 0.95, Against = FingerprintBeforeInstructions(Place) },
        }));

        Assert.True(await Grader().IsCorrectAsync(Place, "right behind the leader"));
        Assert.Empty(_jev.Asked);
    }

    [Fact]
    public void Rewording_the_usual_instructions_would_still_change_the_fingerprint()
    {
        // The original wording is left out of a fingerprint, but only while it's word for word
        // what was asked before 2026-12-10: any other wording counts.
        Assert.Equal("", JevInstructions.FingerprintPart(JevInstructions.Original));
        Assert.Equal("\n" + JevInstructions.SameReason, JevInstructions.FingerprintPart(JevInstructions.SameReason));
        Assert.NotEqual("", JevInstructions.FingerprintPart(JevInstructions.Original + " Be fair."));
    }

    [Fact]
    public async Task One_short_answer_among_the_reasons_asks_Jev_for_the_same_answer_again()
    {
        // Why admin warns before one is added: a yes-or-no question then gets the lenient wording.
        var withShort = TeaserFactory.On("2026-08-22", WhyNot.Question, answer: WhyNot.Answer + "; No");
        _jev.Chance = _ => 0.9;

        await Grader().IsCorrectAsync(withShort, "no lol");

        Assert.Equal(JevInstructions.SameAnswer, _jev.LastInstructions);
    }

    [Fact]
    public async Task One_short_answer_beside_the_methods_keeps_the_number_rule()
    {
        _jev.Chance = _ => 0.99;
        var mixed = TeaserFactory.On("2026-08-21", "How many pills go on the scale?", answer: $"{Method}; 325 pills");

        await Grader().IsCorrectAsync(mixed, "300 pills");

        Assert.Empty(_jev.Asked);
    }

    [Theory]
    [InlineData("Weigh 1 of the first type and so on", false)]      // 9 words: a short answer
    [InlineData("Weigh 1 of the first type and so on up", true)]    // 10: a method
    public async Task An_explanation_starts_at_ten_words(string accepted, bool asked)
    {
        _jev.Chance = _ => 0.99;
        var teaser = TeaserFactory.On("2026-08-21", "How can you find the heavy type with one reading?", answer: accepted);

        await Grader().IsCorrectAsync(teaser, "Every 0.1g over 325g is one heavy pill");

        Assert.Equal(asked, _jev.Asked.Count == 1);
    }

    [Theory]
    [InlineData("Weigh 1 of the first type and so on - ...", false)]  // a dash and dots aren't words
    [InlineData("Weigh 1 of the first type and so on up", true)]
    public void Only_words_with_a_letter_or_digit_count(string accepted, bool explanation) =>
        Assert.Equal(explanation, TeaserFactory.On("2026-08-21", "How?", answer: accepted).IsExplanationQuestion());

    [Theory]
    [InlineData(Method, "the solution", null)]       // the solution walks through the method
    [InlineData(Method, null, Method)]               // with no solution, the method is all there is
    [InlineData("48; 48 mph", "the solution", "48")]
    public void The_answer_shown_above_the_solution(string answer, string? solution, string? shown) =>
        Assert.Equal(shown, TeaserFactory.On("2026-08-21", "How?", answer: answer, solution: solution).AnswerToShow());

    [Fact]
    public void An_aside_in_a_method_is_not_an_answer_on_its_own()
    {
        var teaser = TeaserFactory.On("2026-08-21", "How can you find the heavy type with one reading?",
            answer: "Put 1 pill of type 1, 2 of type 2 and so on (325 pills in all), and weigh them at once");

        Assert.False(teaser.AcceptsAnswer("325 pills in all"));
        Assert.True(teaser.AcceptsAnswer("Put 1 pill of type 1, 2 of type 2 and so on (325 pills in all), and weigh them at once"));
    }

    [Fact]
    public async Task Where_every_answer_is_words_a_number_can_still_be_asked_about()
    {
        // No accepted number to hold it to. Jev itself says no: "1st place" scored 0.04 to 0.06
        // in the trial of 2026-10-28.
        var wordsOnly = TeaserFactory.On("2026-08-12", Place.Question, answer: "second; second place");

        await Grader().IsCorrectAsync(wordsOnly, "1st place");

        Assert.Single(_jev.Asked);
    }

    [Fact]
    public async Task A_verdict_on_one_number_is_never_reused_for_another()
    {
        // PR 74 review: "2-1" and "21" once shared a key, so Jev's yes to one passed the other.
        _jev.Chance = typed => typed is "2-1" or "2.5 hrs" ? 0.95 : 0.05;
        var grader = Grader();

        Assert.True(await grader.IsCorrectAsync(Train, "2-1"));
        Assert.True(await grader.IsCorrectAsync(Hours, "2.5 hrs"));

        Assert.False(await grader.IsCorrectAsync(Train, "21"));
        Assert.False(await grader.IsCorrectAsync(Hours, "25 hrs"));
        Assert.Equal(["2-1", "2.5 hrs"], _jev.Asked);
    }

    [Fact]
    public async Task A_kept_verdict_is_reused_only_where_Jev_could_be_asked()
    {
        // As if kept under a key that let "21" share "2-1"'s verdict, the way they once did.
        _env.WriteDataFile(JudgedAnswerStore.FileName, JsonSerializer.Serialize(new[]
        {
            new JudgedAnswer { TeaserId = Train.Id, Submission = "21", Chance = 0.95, Against = Train.Fingerprint() },
        }));

        Assert.False(await Grader().IsCorrectAsync(Train, "21"));
        Assert.Empty(_jev.Asked);
    }

    [Theory]
    [InlineData("⌨️")]
    [InlineData("?")]
    [InlineData("...")]
    public async Task An_answer_with_no_letters_or_digits_is_wrong_and_never_sent(string typed)
    {
        // Each would have had the same empty key, so one yes would have passed them all.
        _jev.Chance = _ => 0.99;

        Assert.False(await Grader().IsCorrectAsync(Keyboard, typed));
        Assert.Empty(_jev.Asked);
    }

    [Fact]
    public async Task Switched_off_Jevs_earlier_verdicts_go_too()
    {
        // Removing the key is the emergency switch, so it must stop the kept yeses as well.
        _jev.Chance = _ => 0.95;
        Assert.True(await Grader().IsCorrectAsync(Place, "right behind the leader"));

        Assert.False(await Grader(new JevOptions { Enabled = false, ApiKey = "test-key-not-real" }).IsCorrectAsync(Place, "right behind the leader"));
        Assert.False(await Grader(new JevOptions { Enabled = true, ApiKey = "" }).IsCorrectAsync(Place, "right behind the leader"));
    }

    [Fact]
    public async Task Editing_the_question_or_its_answers_means_Jev_is_asked_again()
    {
        var before = TeaserFactory.On("2026-08-12", Place.Question, answer: "third; 3rd");   // a mistake
        _jev.Chance = _ => 0.95;
        Assert.True(await Grader().IsCorrectAsync(before, "in front of the runner I passed"));

        var fixedUp = TeaserFactory.On("2026-08-12", Place.Question, answer: Place.Answer);
        fixedUp.Id = before.Id;
        _jev.Chance = _ => 0.05;

        Assert.False(await Grader().IsCorrectAsync(fixedUp, "in front of the runner I passed"));
        Assert.False(await Grader().IsCorrectAsync(fixedUp, "in front of the runner I passed"));   // the new verdict is kept
        Assert.Equal(2, _jev.Asked.Count);
    }

    [Fact]
    public async Task Editing_the_solution_or_picture_keeps_the_verdicts()
    {
        _jev.Chance = _ => 0.95;
        var teaser = TeaserFactory.On("2026-08-12", Place.Question, answer: Place.Answer);
        Assert.True(await Grader().IsCorrectAsync(teaser, "right behind the leader"));

        teaser.Solution = "You take their place, not the leader's.";
        teaser.ImageFileName = "race.png";
        teaser.NotAccepted = "first";

        Assert.True(await Grader().IsCorrectAsync(teaser, "right behind the leader"));
        Assert.Single(_jev.Asked);
    }

    [Fact]
    public async Task Each_address_has_its_own_share_of_the_day()
    {
        _jev.Chance = _ => 0.95;
        var grader = Grader(GradingTestServices.On(maxPerDay: 10, maxPerAddressPerDay: 2));

        Assert.True(await grader.IsCorrectAsync(Place, "right behind the leader", "203.0.113.7"));
        Assert.True(await grader.IsCorrectAsync(Place, "just behind first", "203.0.113.7"));
        Assert.False(await grader.IsCorrectAsync(Place, "behind the front runner", "203.0.113.7"));

        // Someone else's share is untouched, and the same answer from them is now kept
        Assert.True(await grader.IsCorrectAsync(Place, "behind the front runner", "198.51.100.4"));
        Assert.True(await grader.IsCorrectAsync(Place, "behind the front runner", "203.0.113.7"));
        Assert.Equal(3, _jev.Asked.Count);
    }

    [Fact]
    public async Task Visitors_with_no_known_address_share_one_share()
    {
        // PR 74 review: a page connected by polling has no address, and a script can connect
        // that way on purpose. Without a share of their own, one machine could spend the day.
        _jev.Chance = _ => 0.95;
        var grader = Grader(GradingTestServices.On(maxPerDay: 10, maxPerAddressPerDay: 2));

        Assert.True(await grader.IsCorrectAsync(Place, "right behind the leader", visitor: null));
        Assert.True(await grader.IsCorrectAsync(Place, "just behind first", visitor: null));
        Assert.False(await grader.IsCorrectAsync(Place, "behind the front runner", visitor: null));

        Assert.True(await grader.IsCorrectAsync(Place, "behind the front runner", "203.0.113.7"));
        Assert.Equal(3, _jev.Asked.Count);
    }

    [Fact]
    public async Task A_kept_verdict_spends_none_of_the_share()
    {
        _jev.Chance = _ => 0.95;
        var grader = Grader(GradingTestServices.On(maxPerAddressPerDay: 2));

        await grader.IsCorrectAsync(Place, "right behind the leader", "203.0.113.7");
        await grader.IsCorrectAsync(Place, "right behind the leader", "203.0.113.7");
        await grader.IsCorrectAsync(Place, "Right behind the leader!", "203.0.113.7");

        Assert.True(await grader.IsCorrectAsync(Place, "just behind first", "203.0.113.7"));
        Assert.Equal(2, _jev.Asked.Count);
    }

    [Fact]
    public async Task A_verdict_that_cant_be_saved_still_counts()
    {
        // PR 74 review: the failed save used to end the visitor's page, after the call was paid for.
        _jev.Chance = _ => 0.95;
        var grader = Grader();
        // Where the file goes is now a file, not a folder, so the save fails as on a full disk.
        var dataDir = Path.Combine(_env.ContentRootPath, "App_Data");
        Directory.Delete(dataDir, recursive: true);
        File.WriteAllText(dataDir, "");

        Assert.True(await grader.IsCorrectAsync(Place, "right behind the leader"));

        // Held in memory, so it isn't paid for twice before a restart
        Assert.True(await grader.IsCorrectAsync(Place, "Right behind the leader!"));
        Assert.Single(_jev.Asked);
    }

    [Fact]
    public async Task The_authors_ruling_beats_an_earlier_yes_from_Jev()
    {
        _jev.Chance = _ => 0.95;
        var teaser = TeaserFactory.On("2026-08-12", Place.Question, answer: Place.Answer);
        Assert.True(await Grader().IsCorrectAsync(teaser, "right behind the leader"));

        teaser.NotAccepted = "right behind the leader";

        Assert.False(await Grader().IsCorrectAsync(teaser, "Right behind the leader"));
        Assert.Single(_jev.Asked);
    }

    [Fact]
    public async Task Past_the_daily_cap_the_checker_alone_decides()
    {
        _jev.Chance = _ => 0.95;
        var grader = Grader(GradingTestServices.On(maxPerDay: 2));

        Assert.True(await grader.IsCorrectAsync(Place, "right behind the leader"));
        Assert.True(await grader.IsCorrectAsync(Place, "just behind first"));
        Assert.False(await grader.IsCorrectAsync(Place, "behind the front runner"));
        Assert.Equal(2, _jev.Asked.Count);
    }

    [Theory]
    [InlineData(true, "")]                  // on, but no key
    [InlineData(false, "test-key-not-real")] // a key, but switched off
    public async Task Without_both_a_key_and_the_switch_Jev_is_never_asked(bool enabled, string key)
    {
        _jev.Chance = _ => 0.99;

        Assert.False(await Grader(new JevOptions { Enabled = enabled, ApiKey = key }).IsCorrectAsync(Place, "right behind the leader"));
        Assert.Empty(_jev.Asked);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, ".gitignore")))
        {
            dir = dir.Parent;
        }
        return dir?.FullName ?? throw new InvalidOperationException("Couldn't find the repo root.");
    }

    public void Dispose() => _env.Dispose();
}
