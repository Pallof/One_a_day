using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// Jev's bar by kind of question (PRD 02, issue 75): number questions are held to a higher bar
/// than word and explanation questions, and a kept verdict is judged against its own question's
/// bar today. Every question here is made up.
/// </summary>
public sealed class JevBarTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private readonly FakeJudge _jev = new();

    private static readonly BrainTeaser Pear = TeaserFactory.On("2026-09-01", "Which fruit did the farmer leave in the barn?",
        answer: "the pear; pear");
    private static readonly BrainTeaser Spiders = TeaserFactory.On("2026-09-02", "How many legs do three spiders have between them?",
        answer: "24; 24 legs");
    private static readonly BrainTeaser Coins = TeaserFactory.On("2026-09-03", "How can you find the one light coin among nine in two weighings?",
        answer: "Split the coins into three groups of three and weigh two of the groups; " +
                "Weigh three coins against three others, then two coins from the lighter group");
    private static readonly BrainTeaser Twice = TeaserFactory.On("2026-09-04", "How much faster is the hare than the tortoise?",
        answer: "2; twice");

    /// <summary>A different bar for each kind, so a question held to the wrong one shows.</summary>
    private static JevOptions Bars(double word = 0.6, double number = 0.8, double explanation = 0.5)
    {
        var options = GradingTestServices.On(threshold: word);
        options.NumberThreshold = number;
        options.ExplanationThreshold = explanation;
        return options;
    }

    private AnswerGrader Grader(JevOptions options) =>
        new(_jev, new JudgedAnswerStore(_env), Options.Create(options), NullLogger<AnswerGrader>.Instance);

    public void Dispose() => _env.Dispose();

    [Theory]
    [InlineData("24", true)]
    [InlineData("24; 24 legs; twenty-four", true)]
    [InlineData("forty-eight", true)]
    [InlineData("1,000; 1000 coins", true)]
    [InlineData("-3; -3 degrees", true)]
    [InlineData("50%", true)]                        // a symbol after
    [InlineData("$5", true)]                         // a symbol before
    [InlineData("-3°C", true)]
    [InlineData("10kg; 30mph", true)]                // a unit stuck on
    [InlineData("12th floor", true)]
    [InlineData("12 metres per second", true)]          // up to three words after the number
    [InlineData("one hundred and one dalmatians", true)]   // the whole number, not just its first word
    [InlineData("seven seas", true)]                 // can't be told from "seven days" (author's decision, 2026-11-27)
    [InlineData("48 miles an hour roughly", false)]  // four words after it
    [InlineData("blue", false)]
    [InlineData("2; twice", false)]                  // one word answer among them
    [InlineData("12 (a dozen)", false)]              // the bracket makes "a dozen" an answer of its own
    [InlineData("2:1", false)]                       // a ratio
    [InlineData("2 : 1", false)]
    [InlineData("3 to 1", false)]
    [InlineData("6 red and 4 blue", false)]          // two amounts
    [InlineData("1 cat is worth 3 bags of flour", false)]   // a sentence
    [InlineData("3:15", false)]                      // a time
    [InlineData("5*(5-(1/5))", false)]               // a formula
    [InlineData("8 / (3 - (8/3))", false)]           // a formula whose first part reads as a number
    [InlineData("3 weighings, splitting the coins into groups and comparing the two lighter piles", false)]   // a method
    [InlineData("3; 3 weighings, splitting the coins into groups and comparing the two lighter piles", false)]   // a number and a method
    [InlineData("", false)]
    public void A_number_question_is_one_whose_every_answer_is_one_amount(string answer, bool numberQuestion)
    {
        Assert.Equal(numberQuestion, new BrainTeaser { Answer = answer }.IsNumberQuestion());
    }

    [Theory]
    [InlineData("50%", 50.0)]                          // a symbol after
    [InlineData("$25", 25.0)]                          // a symbol before
    [InlineData("10kg", 10.0)]                         // a unit stuck on
    [InlineData("16th", 16.0)]
    [InlineData("35 mph", 35.0)]
    [InlineData("12 metres per second", 12.0)]         // up to three words after the number
    [InlineData("24 legs, two spiders", null)]       // three words, but one is another number
    [InlineData("one hundred and one dalmatians", 101.0)]
    [InlineData("fifteen million", 15_000_000.0)]      // a scale word that is part of the number in words
    [InlineData("40 miles an hour roughly", null)]   // four words after it
    [InlineData("15 million", null)]                 // would read as 15
    [InlineData("3 thousand marbles", null)]
    [InlineData("15 and twenty", null)]              // a second number, in words
    [InlineData("fifteen and twenty", null)]         // both in words: two numbers, not 35
    [InlineData("25 to 1", null)]                    // a ratio
    [InlineData("12 : 30", null)]
    [InlineData("10am", null)]                       // a time
    [InlineData("11 p.m.", null)]
    [InlineData("Room 101", null)]                   // words before the number
    public void One_amount_means_the_same_to_the_bar_and_the_meter(string answer, double? amount)
    {
        // One test of it, so the 80% bar and the closeness meter never disagree on an answer.
        var teaser = new BrainTeaser { Answer = answer };

        Assert.Equal((amount is not null, (decimal?)amount), (teaser.IsNumberQuestion(), teaser.ClosenessAnswer()));
    }

    [Theory]
    [InlineData("12 (a dozen)", false, 12.0)]          // "a dozen" on its own is a word answer
    [InlineData("101; Room 101", false, 101.0)]
    [InlineData("25; 25%", true, 25.0)]                // the same number again
    [InlineData("25; 40%", true, null)]              // another accepted number stops the meter
    public void Each_keeps_its_own_rule_on_the_other_answers(string answer, bool numberQuestion, double? meter)
    {
        // The bar wants every accepted answer to be an amount; the meter only the first, with no
        // other answer giving a different number.
        var teaser = new BrainTeaser { Answer = answer };

        Assert.Equal((numberQuestion, (decimal?)meter), (teaser.IsNumberQuestion(), teaser.ClosenessAnswer()));
    }

    [Fact]
    public void The_meter_knows_an_amount_with_a_symbol_is_the_right_number()
    {
        // Else "about 50%", graded wrong, would read Close instead of "That number's right".
        Assert.True(new BrainTeaser { Answer = "50%" }.IsAcceptedNumber(50));
        Assert.False(new BrainTeaser { Answer = "50%" }.IsAcceptedNumber(45));
    }

    [Theory]
    [InlineData("50%", "half", true, true)]                        // a word typed for a symbol amount still reaches Jev
    [InlineData("6 red and 4 blue", "lots of red ones", false, false)]   // must name a number, though a word question
    public void Whether_an_answer_must_name_a_number_is_its_own_rule(string answer, string typed, bool numberQuestion, bool jevAsked)
    {
        // The rule on what Jev may be asked is older and looser than the kind, and unchanged by it.
        var teaser = new BrainTeaser { Answer = answer };

        Assert.Equal((numberQuestion, jevAsked), (teaser.IsNumberQuestion(), teaser.AllowsSecondOpinion(typed)));
    }

    [Fact]
    public void Each_question_takes_one_kind_and_its_bar()
    {
        var bars = Bars();

        Assert.Equal(
            [(JevQuestionKind.Word, 0.6), (JevQuestionKind.Number, 0.8), (JevQuestionKind.Explanation, 0.5), (JevQuestionKind.Word, 0.6)],
            new[] { Pear, Spiders, Coins, Twice }.Select(t => (JevOptions.KindOf(t), bars.BarFor(t))));
    }

    [Theory]
    [InlineData("word", 0.6)]
    [InlineData("number", 0.8)]
    [InlineData("explanation", 0.5)]
    [InlineData("word and number answers", 0.6)]
    public async Task Each_kind_of_question_is_held_to_its_own_bar(string kind, double bar)
    {
        // Exactly the bar passes and a hair under fails. The bars all differ, so a question held
        // to another kind's bar gets one of the two wrong.
        var (teaser, atBar, under) = kind switch
        {
            "word" => (Pear, "a ripe pear", "the green pear"),
            "number" => (Spiders, "24 of them", "about 24"),
            "explanation" => (Coins, "make three piles and compare two of them first", "three groups, weigh two, then two coins"),
            _ => (Twice, "two times the pace", "two times as fast"),
        };
        _jev.Chance = typed => typed == atBar ? bar : bar - 0.01;
        var grader = Grader(Bars());

        Assert.True(await grader.IsCorrectAsync(teaser, atBar));
        Assert.False(await grader.IsCorrectAsync(teaser, under));
        Assert.Equal([atBar, under], _jev.Asked);   // both reached Jev: the checker passed neither
    }

    [Fact]
    public async Task A_new_verdict_notes_the_kind_its_question_was()
    {
        // For the replay: an accepted answer added later can change the question's kind.
        _jev.Chance = _ => 0.75;
        var grader = new AnswerGrader(_jev, new JudgedAnswerStore(_env), Options.Create(Bars()), NullLogger<AnswerGrader>.Instance);

        await grader.IsCorrectAsync(Spiders, "24 of them");
        await grader.IsCorrectAsync(Pear, "a ripe pear");

        var kept = new JudgedAnswerStore(_env);   // read back from the file, as after a restart
        Assert.Equal([JevQuestionKind.Number, JevQuestionKind.Word],
            new[] { kept.Find(Spiders.Id, "24 of them"), kept.Find(Pear.Id, "a ripe pear") }.Select(v => v!.Kind));
    }

    [Fact]
    public async Task A_kept_verdict_is_judged_against_its_questions_bar_today()
    {
        // One chance kept for each, then the number bar moves. Only the number question's
        // verdict changes, and Jev isn't asked again.
        _jev.Chance = _ => 0.75;
        var before = Grader(Bars(word: 0.7, number: 0.8, explanation: 0.7));
        Assert.True(await before.IsCorrectAsync(Pear, "a ripe pear"));
        Assert.False(await before.IsCorrectAsync(Spiders, "24 of them"));

        var after = Grader(Bars(word: 0.7, number: 0.7, explanation: 0.7));
        Assert.True(await after.IsCorrectAsync(Pear, "a ripe pear"));
        Assert.True(await after.IsCorrectAsync(Spiders, "24 of them"));

        var stricter = Grader(Bars(word: 0.7, number: 0.76, explanation: 0.7));
        Assert.False(await stricter.IsCorrectAsync(Spiders, "24 of them"));
        Assert.True(await stricter.IsCorrectAsync(Pear, "a ripe pear"));

        Assert.Equal(2, _jev.Asked.Count);
    }

    [Theory]
    [InlineData(nameof(JevOptions.Threshold), 80)]              // meant as 0.8
    [InlineData(nameof(JevOptions.NumberThreshold), 80)]
    [InlineData(nameof(JevOptions.ExplanationThreshold), -0.1)]
    [InlineData(nameof(JevOptions.NumberThreshold), double.NaN)]
    [InlineData(nameof(JevOptions.Threshold), double.PositiveInfinity)]
    public void A_bar_that_isnt_a_chance_is_refused_by_name(string setting, double value)
    {
        var options = new JevOptions();
        typeof(JevOptions).GetProperty(setting)!.SetValue(options, value);

        var result = new JevBarsCheck().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains($"Jev:{setting} is ", result.FailureMessage);
        Assert.Equal(1, result.Failures!.Count());
    }

    [Theory]
    [InlineData(0.7, 0.8, 0.7)]   // the shipped bars
    [InlineData(0, 1, 0.5)]       // both ends are chances
    public void Bars_from_0_to_1_are_fine(double word, double number, double explanation)
    {
        var options = new JevOptions { Threshold = word, NumberThreshold = number, ExplanationThreshold = explanation };

        Assert.True(new JevBarsCheck().Validate(null, options).Succeeded);
    }

    [Fact]
    public async Task The_site_wont_start_with_a_bar_that_isnt_a_chance()
    {
        // As registered by Program.cs: checked as the site starts, not when the first answer
        // reaches Jev and fails without a word.
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Jev:NumberThreshold"] = "80" });
        JevOptions.Register(builder.Services, builder.Configuration);
        using var host = builder.Build();

        var refused = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync());

        Assert.Contains("Jev:NumberThreshold is 80", refused.Message);
    }

    [Fact]
    public void Program_registers_the_settings_with_the_check()
    {
        var program = File.ReadAllText(Path.Combine(FindRepoRoot(), "OneADay", "Program.cs"));

        Assert.Contains("JevOptions.Register(builder.Services, builder.Configuration);", program);
        Assert.DoesNotContain("Configure<JevOptions>", program);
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
}
