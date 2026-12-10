using System.Text.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OneADay.Components.Pages;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// Admin's "Answers Jev judged" (PRD 02): Jev's verdicts still in force that the author hasn't
/// dealt with, "Agree with Jev", which only clears the row, and "Rule it wrong" and "Accept",
/// which go into teasers.json. Nothing a visitor typed becomes an accepted answer as it is:
/// Accept opens a box for the author to reword it in first.
/// </summary>
public class JudgedAnswersAdminTests : BunitContext
{
    private readonly TestEnvironment _env = new();
    private static readonly Guid PlaceId = Guid.Parse("7d0f6a52-2c4e-4c35-9a3e-0c1d5b7e9f11");

    private static readonly BrainTeaser Place = new()
    {
        Id = PlaceId,
        Date = new DateOnly(2026, 9, 1),
        Question = "You pass the runner in second place. Where are you now?",
        Answer = "second; 2nd",
        NotAccepted = "first",
    };

    public JudgedAnswersAdminTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        _env.SeedTeasers(Place);
        _env.WriteDataFile(JudgedAnswerStore.FileName, JsonSerializer.Serialize(new[]
        {
            Judged("right behind the leader", 0.95),
            Judged("2nd!", 0.97),                            // the checker has passed it since
            Judged("First", 0.97),                           // the author has ruled it wrong since
            Judged("second; or first", 0.40),
            Judged("behind the leader", 0.85),
            Judged("near the front", 0.80, against: "0123456789ABCDEF"),   // made before an edit
        }));
        Services.AddSingleton(_env.NewTeaserStore());
        Services.AddSingleton(_env.NewStatsStore());
        Services.AddSingleton(_env.NewSuggestionStore());
        Services.AddSingleton(new ImageStore(_env));
        Services.AddSingleton(_env.NewIssueStore());
        Services.AddSingleton(_env.NewRotationStore());
        Services.AddSingleton<DailySchedule>();
        Services.AddSingleton(_env.NewMetricsStore());
        Services.AddSingleton(new JudgedAnswerStore(_env));
        Services.AddSingleton(new AgreedVerdictStore(_env));
        Services.AddSingleton(Options.Create(new JevOptions()));
    }

    private static JudgedAnswer Judged(string typed, double chance, string? against = null) => new()
    {
        TeaserId = PlaceId,
        Submission = typed,
        Chance = chance,
        Against = against ?? Place.Fingerprint(),
        JudgedAt = new DateTime(2026, 9, 2, 8, 0, 0),
    };

    private BrainTeaser Saved() => Services.GetRequiredService<TeaserStore>().GetById(PlaceId)!;

    private static IEnumerable<string> Listed(IRenderedComponent<Admin> page) =>
        page.FindAll(".jv-judged .jv-typed").Select(p => p.TextContent.Trim());

    private static void Press(IRenderedComponent<Admin> page, int row, string button) =>
        page.FindAll(".jv-judged")[row].QuerySelector($"button.{button}")!.Click();

    [Fact]
    public void Lists_only_the_verdicts_still_in_force_and_waiting()
    {
        var page = Render<Admin>();

        Assert.Equal(["right behind the leader", "second; or first", "behind the leader"], Listed(page));
        var section = page.FindAll("details.oad-admin-section").Single(s => s.TextContent.Contains("Answers Jev judged"));
        // Worded as news, not a chore: nothing here waits on the author (author's decision, 2026-10-28)
        Assert.Contains("3 new from Jev", section.QuerySelector("summary")!.TextContent);
    }

    [Theory]
    // Right or wrong comes from the chance and today's bar, so moving the bar relabels the list
    [InlineData(0.7, "Counts as right", "Counts as wrong", "Counts as right")]
    [InlineData(0.96, "Counts as wrong", "Counts as wrong", "Counts as wrong")]
    [InlineData(0.3, "Counts as right", "Counts as right", "Counts as right")]
    public void Each_verdict_is_labelled_by_todays_bar(double bar, string at95, string at40, string at85)
    {
        Services.AddSingleton(Options.Create(new JevOptions { Threshold = bar }));   // the last registration wins
        var page = Render<Admin>();

        var labels = page.FindAll(".jv-judged .jv-verdict").Select(s => s.TextContent.Trim());

        Assert.Equal([at95, at40, at85], labels);
    }

    [Fact]
    public void Rule_it_wrong_is_offered_only_where_the_answer_counts_as_right()
    {
        // An answer already counted wrong needs no ruling (author's decision, 2026-10-28).
        var page = Render<Admin>();

        var offered = page.FindAll(".jv-judged").Select(row => row.QuerySelector("button.jv-rule-out") is not null);

        Assert.Equal([true, false, true], offered);   // 95%, 40% and 85% at the 70% bar
    }

    [Fact]
    public void No_single_press_puts_what_a_visitor_typed_into_the_accepted_answers()
    {
        // The author's decision, 2026-10-28: accepted answers stay in their own words, so Accept
        // only opens a box to reword it in. Each kind of button is pressed once, each on a fresh
        // page. At the 70% bar the rows show all three kinds between them.
        var kinds = Render<Admin>().FindAll(".jv-judged button").Select(b => b.ClassName!).Distinct().ToList();
        Assert.True(kinds.Count >= 3);

        foreach (var kind in kinds)
        {
            Render<Admin>().FindAll(".jv-judged button").First(b => b.ClassName == kind).Click();
        }

        Assert.Equal(Place.Answer, Saved().Answer);
    }

    [Fact]
    public void Agreeing_with_Jev_clears_the_row_and_changes_nothing_in_the_question()
    {
        var page = Render<Admin>();

        Press(page, 0, "jv-agree");

        Assert.Equal(["second; or first", "behind the leader"], Listed(page));
        Assert.Equal(Place.Answer, Saved().Answer);
        Assert.Equal(Place.NotAccepted, Saved().NotAccepted);
        // Remembered on disk, as after a restart.
        Assert.True(new AgreedVerdictStore(_env).Contains(Judged("right behind the leader", 0.95)));
    }

    [Fact]
    public void An_agreement_is_with_that_verdict_only()
    {
        // Asked again after the question was edited, the new verdict comes back for review.
        var agreed = new AgreedVerdictStore(_env);
        agreed.Add(Judged("right behind the leader", 0.95), countedAsRight: true, JevQuestionKind.Word);

        Assert.True(agreed.Contains(Judged("Right behind the leader!", 0.95)));
        Assert.False(agreed.Contains(Judged("right behind the leader", 0.95, against: "FEDCBA9876543210")));
    }

    [Fact]
    public void Ruling_it_wrong_beats_Jev_and_clears_it_from_the_list()
    {
        var page = Render<Admin>();

        Press(page, 0, "jv-rule-out");

        Assert.True(Saved().RulesOut("right behind the leader"));
        Assert.True(Saved().RulesOut("first"));   // the earlier ruling is kept
        Assert.Equal(["second; or first", "behind the leader"], Listed(page));
    }

    [Fact]
    public void A_semicolon_in_what_was_typed_doesnt_split_it_into_two_rulings()
    {
        // Ruled as typed, "or first" would have become a ruling of its own. At 40% it only
        // counts as right, and so offers the ruling, under a low bar.
        Services.AddSingleton(Options.Create(new JevOptions { Threshold = 0.3 }));
        var page = Render<Admin>();

        Press(page, 1, "jv-rule-out");

        Assert.True(Saved().RulesOut("second; or first"));
        Assert.False(Saved().RulesOut("or first"));
    }

    [Fact]
    public void Brackets_in_what_was_typed_dont_rule_out_each_side_on_its_own()
    {
        // PR 74 review: ruled as typed, "second place (or third)" also ruled out a bare
        // "second place", a right answer, and "or third".
        _env.WriteDataFile(JudgedAnswerStore.FileName, JsonSerializer.Serialize(new[] { Judged("second place (or third)", 0.95) }));
        Services.AddSingleton(new JudgedAnswerStore(_env));
        var page = Render<Admin>();

        Press(page, 0, "jv-rule-out");

        Assert.True(Saved().RulesOut("second place (or third)"));
        Assert.False(Saved().RulesOut("second place"));
        Assert.False(Saved().RulesOut("or third"));
    }

    [Fact]
    public void Editing_and_saving_a_question_keeps_the_answers_ruled_wrong()
    {
        // Edit copies the question into the form field by field; a field left out of the copy
        // is wiped by the next save.
        var page = Render<Admin>();

        page.FindAll("button.oad-btn-plain").First(b => b.TextContent.Trim() == "Edit").Click();
        page.Find("button.oad-btn-green").Click();

        Assert.Equal("first", Saved().NotAccepted);
    }

    [Fact]
    public void A_ruling_made_while_the_question_is_open_in_the_form_survives_saving_it()
    {
        // The form holds its own copy of the question; saving it must not put back the
        // rulings it had before.
        var page = Render<Admin>();
        page.FindAll("button.oad-btn-plain").First(b => b.TextContent.Trim() == "Edit").Click();

        Press(page, 0, "jv-rule-out");
        page.Find("button.oad-btn-green").Click();

        Assert.True(Saved().RulesOut("right behind the leader"));
    }

    // ----- Accept: passing an answer Jev turned down, in the author's own words -----

    private static readonly Guid OtherId = Guid.Parse("3b9e1c44-8a2d-4f6e-b1c7-5d4e3f2a1b09");

    private static readonly BrainTeaser Other = new()
    {
        Id = OtherId,
        Date = new DateOnly(2026, 9, 3),
        Question = "A made-up question for these tests?",
        Answer = "alpha; beta",
    };

    /// <summary>Adds a second question with one verdict of its own, which counts as wrong.</summary>
    private void WithOtherQuestion()
    {
        _env.SeedTeasers(Place, Other);
        _env.WriteDataFile(JudgedAnswerStore.FileName, JsonSerializer.Serialize(new[]
        {
            Judged("right behind the leader", 0.95),
            Judged("second; or first", 0.40),
            Judged("behind the leader", 0.85),
            new JudgedAnswer
            {
                TeaserId = OtherId, Submission = "gamma", Chance = 0.30,
                Against = Other.Fingerprint(), JudgedAt = new DateTime(2026, 9, 1, 8, 0, 0),
            },
        }));
        Services.AddSingleton(_env.NewTeaserStore());       // the last registration wins
        Services.AddSingleton(new JudgedAnswerStore(_env));
    }

    /// <summary>Opens Accept on the 40% row ("second; or first"), which counts as wrong, and types into its box.</summary>
    private static void AcceptAs(IRenderedComponent<Admin> page, string wording, bool add = true)
    {
        var row = page.FindAll(".jv-judged").Single(r => r.QuerySelector(".jv-typed")!.TextContent.Trim() == "second; or first");
        row.QuerySelector("button.jv-accept")!.Click();
        page.Find("textarea.jv-accept-text").Input(wording);
        if (add)
        {
            page.Find("button.jv-accept-add").Click();
        }
    }

    [Fact]
    public void Accept_is_offered_only_where_the_answer_counts_as_wrong()
    {
        // An answer already counted right needs nothing more to pass.
        var page = Render<Admin>();

        var offered = page.FindAll(".jv-judged").Select(row => row.QuerySelector("button.jv-accept") is not null);

        Assert.Equal([false, true, false], offered);   // 95%, 40% and 85% at the 70% bar
    }

    [Fact]
    public void Accept_opens_a_box_filled_in_with_what_was_typed_and_saves_nothing_yet()
    {
        var page = Render<Admin>();
        Assert.Empty(page.FindAll(".jv-accept-box"));

        Press(page, 1, "jv-accept");

        var box = page.FindAll(".jv-judged")[1].QuerySelector(".jv-accept-box")!;
        Assert.Equal("second; or first", box.QuerySelector("textarea.jv-accept-text")!.GetAttribute("value"));
        Assert.Equal(Place.Answer, Saved().Answer);
    }

    [Fact]
    public void Add_does_nothing_without_an_answer()
    {
        var page = Render<Admin>();

        AcceptAs(page, "   ", add: false);
        Assert.True(page.Find("button.jv-accept-add").HasAttribute("disabled"));

        // Brackets become spaces, which leaves nothing the checker could match.
        AcceptAs(page, "( )");
        Assert.Contains("needs a letter or a digit", page.Find(".jv-accept-warning").TextContent);
        Assert.Equal(Place.Answer, Saved().Answer);
    }

    [Fact]
    public void Accepting_saves_the_authors_wording_to_that_question_only_and_says_to_publish()
    {
        WithOtherQuestion();
        var page = Render<Admin>();

        AcceptAs(page, "just behind the leader");

        Assert.Equal(["second", "2nd", "just behind the leader"], Saved().AcceptedAnswers());
        Assert.True(Saved().AcceptsAnswer("Just behind the leader!"));
        Assert.Equal(Other.Answer, Services.GetRequiredService<TeaserStore>().GetById(OtherId)!.Answer);
        Assert.Contains("Publish teasers.json afterwards", page.Find(".jv-accepted-note").TextContent);
        Assert.Empty(page.FindAll(".jv-accept-box"));
    }

    [Fact]
    public void A_semicolon_and_brackets_in_the_box_dont_make_more_than_one_answer()
    {
        // As written, the ';' would have made "trailing" right on its own, and the brackets
        // would have made "just" right, and the wording without it.
        var page = Render<Admin>();

        AcceptAs(page, "the runner (just) behind the leader; trailing");

        Assert.Equal(["second", "2nd", "the runner just behind the leader, trailing"], Saved().AcceptedAnswers());
        Assert.False(Saved().AcceptsAnswer("trailing"));
        Assert.False(Saved().AcceptsAnswer("just"));
        Assert.False(Saved().AcceptsAnswer("the runner behind the leader"));
    }

    [Fact]
    public void An_answer_already_accepted_is_refused()
    {
        // Matched the way the checker matches, so a different typing of "second" counts too.
        var page = Render<Admin>();

        AcceptAs(page, "Second!");

        Assert.Contains("already accepted", page.Find(".jv-accept-warning").TextContent);
        Assert.Equal(Place.Answer, Saved().Answer);
        Assert.Contains("second; or first", Listed(page));   // the box stays open to try again
        Assert.NotEmpty(page.FindAll(".jv-accept-box"));
    }

    [Fact]
    public void An_answer_ruled_wrong_is_refused()
    {
        // Accepted answers are checked first, so this would have quietly undone the ruling.
        var page = Render<Admin>();

        AcceptAs(page, "First");

        Assert.Contains("ruled wrong", page.Find(".jv-accept-warning").TextContent);
        Assert.Equal(Place.Answer, Saved().Answer);
        Assert.Equal(Place.NotAccepted, Saved().NotAccepted);
    }

    [Fact]
    public void Cancel_closes_the_box_and_adds_nothing()
    {
        var page = Render<Admin>();

        AcceptAs(page, "just behind the leader", add: false);
        page.Find("button.jv-accept-cancel").Click();

        Assert.Empty(page.FindAll(".jv-accept-box"));
        Assert.Equal(Place.Answer, Saved().Answer);
    }

    [Fact]
    public void Accepting_clears_every_verdict_on_that_question_and_writes_no_verdicts()
    {
        // New accepted answers change the question's fingerprint, so none of Jev's verdicts on it
        // count any more: they leave the list though the new answer passes none of them. The
        // other question's verdict stays, and the verdicts file is left alone (one writer per file).
        WithOtherQuestion();
        var verdictsBefore = _env.ReadDataFile(JudgedAnswerStore.FileName);
        var page = Render<Admin>();
        Assert.Equal(["right behind the leader", "second; or first", "behind the leader", "gamma"], Listed(page));

        AcceptAs(page, "just behind the leader");

        Assert.False(Saved().AcceptsAnswer("behind the leader"));
        Assert.Equal(["gamma"], Listed(page));
        Assert.Contains("Jev's 2 other verdicts on that question no longer count", page.Find(".jv-accepted-note").TextContent);
        Assert.Equal(verdictsBefore, _env.ReadDataFile(JudgedAnswerStore.FileName));
    }

    [Fact]
    public void An_answer_accepted_while_the_question_is_open_in_the_form_survives_saving_it()
    {
        // The form holds its own copy of the question; saving it must not put back the
        // accepted answers it had before.
        var page = Render<Admin>();
        page.FindAll("button.oad-btn-plain").First(b => b.TextContent.Trim() == "Edit").Click();

        AcceptAs(page, "just behind the leader");
        page.Find("button.oad-btn-green").Click();

        Assert.True(Saved().AcceptsAnswer("just behind the leader"));
    }

    // ----- The warning on a question whose answers are all written-out methods -----

    private static readonly Guid MethodId = Guid.Parse("5c2a7e19-0d4b-4a8f-9e36-b1f0c7d2e844");

    /// <summary>A made-up question whose one accepted answer is a method, 10 words or more.</summary>
    private void WithMethodQuestion(string? solution)
    {
        var method = new BrainTeaser
        {
            Id = MethodId,
            Date = new DateOnly(2026, 9, 4),
            Question = "A made-up question that wants a method?",
            Answer = "count the red marbles first and then the blue ones in the jar",
            Solution = solution,
        };
        Assert.True(method.IsExplanationQuestion());
        _env.SeedTeasers(Place, method);
        _env.WriteDataFile(JudgedAnswerStore.FileName, JsonSerializer.Serialize(new[]
        {
            new JudgedAnswer
            {
                TeaserId = MethodId, Submission = "count them", Chance = 0.20,
                Against = method.Fingerprint(), JudgedAt = new DateTime(2026, 9, 2, 8, 0, 0),
            },
        }));
        Services.AddSingleton(_env.NewTeaserStore());       // the last registration wins
        Services.AddSingleton(new JudgedAnswerStore(_env));
    }

    [Theory]
    // The reveal leaves the answer line out only where there's a solution to show the method in
    [InlineData("Made-up solution.", true)]
    [InlineData(null, false)]
    public void A_short_answer_on_a_method_question_warns_while_it_is_typed(string? solution, bool mentionsReveal)
    {
        WithMethodQuestion(solution);
        var page = Render<Admin>();

        Press(page, 0, "jv-accept");   // the pre-filled "count them" is two words

        var warning = page.Find(".jv-accept-method-warning").TextContent;
        Assert.Contains("some right methods will be marked wrong", warning);
        Assert.Contains("stops requiring a reason", warning);
        Assert.Equal(mentionsReveal, warning.Contains("above the solution"));
        Assert.False(page.Find("button.jv-accept-add").HasAttribute("disabled"));   // a warning, not a refusal

        // Saved as one answer, the ';' doesn't leave a short answer of its own.
        page.Find("textarea.jv-accept-text").Input("count them; the red marbles first and then the blue ones");
        Assert.Empty(page.FindAll(".jv-accept-method-warning"));
    }

    [Fact]
    public void No_method_warning_where_the_answers_are_short_already()
    {
        var page = Render<Admin>();

        AcceptAs(page, "near", add: false);

        Assert.Empty(page.FindAll(".jv-accept-method-warning"));
    }

    // ----- Long answers, shown whole -----

    /// <summary>A written-out answer near the 600 characters a visitor can type on an explanation question.</summary>
    private static readonly string LongAnswer = string.Join(' ', Enumerable.Repeat("then I pass the next runner on the inside", 14)).Trim();

    private void WithLongAnswer()
    {
        Assert.InRange(LongAnswer.Length, 540, 600);
        _env.WriteDataFile(JudgedAnswerStore.FileName, JsonSerializer.Serialize(new[] { Judged(LongAnswer, 0.40) }));
        Services.AddSingleton(new JudgedAnswerStore(_env));   // the last registration wins
    }

    [Fact]
    public void A_long_answer_is_listed_whole()
    {
        WithLongAnswer();
        var page = Render<Admin>();

        Assert.Equal([LongAnswer], Listed(page));
    }

    [Fact]
    public void The_accept_box_shows_a_long_answer_whole()
    {
        // A one-line field showed only the start of a written-out method; a text area wraps it,
        // with a line for each 60 characters or so.
        WithLongAnswer();
        var page = Render<Admin>();

        Press(page, 0, "jv-accept");

        var box = page.Find("textarea.jv-accept-text");
        Assert.Equal(LongAnswer, box.GetAttribute("value"));
        Assert.True(int.Parse(box.GetAttribute("rows")!) * 60 >= LongAnswer.Length);
    }

    [Fact]
    public void The_question_is_shown_whole()
    {
        // It used to stop at 90 characters, and an answer can turn on the end of the question.
        var question = string.Join(' ', Enumerable.Repeat("A made-up question that runs on for a while,", 4)) + " so where does it end?";
        var wordy = new BrainTeaser { Id = OtherId, Date = new DateOnly(2026, 9, 3), Question = question, Answer = "alpha" };
        _env.SeedTeasers(wordy);
        _env.WriteDataFile(JudgedAnswerStore.FileName, JsonSerializer.Serialize(new[]
        {
            new JudgedAnswer
            {
                TeaserId = OtherId, Submission = "gamma", Chance = 0.30,
                Against = wordy.Fingerprint(), JudgedAt = new DateTime(2026, 9, 2, 8, 0, 0),
            },
        }));
        Services.AddSingleton(_env.NewTeaserStore());       // the last registration wins
        Services.AddSingleton(new JudgedAnswerStore(_env));
        Assert.True(question.Length > 150);

        var page = Render<Admin>();

        Assert.Equal(question, page.Find(".jv-judged .jv-question em").TextContent);
    }

    // ----- The bar each row was judged against (issue 75) -----

    private static readonly BrainTeaser Wordy = new()
    {
        Id = Guid.Parse("5a1c2e3f-4b6d-4e8f-9a0b-1c2d3e4f5a61"), Date = new DateOnly(2026, 9, 4),
        Question = "Which fruit did the farmer leave in the barn?", Answer = "the pear; pear",
    };

    private static readonly BrainTeaser Counting = new()
    {
        Id = Guid.Parse("5a1c2e3f-4b6d-4e8f-9a0b-1c2d3e4f5a62"), Date = new DateOnly(2026, 9, 5),
        Question = "How many legs do three spiders have between them?", Answer = "24; 24 legs",
    };

    private static readonly BrainTeaser Method = new()
    {
        Id = Guid.Parse("5a1c2e3f-4b6d-4e8f-9a0b-1c2d3e4f5a63"), Date = new DateOnly(2026, 9, 6),
        Question = "How can you find the one light coin among nine in two weighings?",
        Answer = "Split the coins into three groups of three and weigh two of the groups",
    };

    /// <summary>
    /// One verdict at 75% on each kind of question, newest first in the order word, number,
    /// explanation. At the shipped bars only the number question's counts as wrong.
    /// </summary>
    private void WithEachKindAt75(double numberChance = 0.75)
    {
        _env.SeedTeasers(Wordy, Counting, Method);
        _env.WriteDataFile(JudgedAnswerStore.FileName, JsonSerializer.Serialize(
            new[] { (Wordy, "a ripe pear", 0.75, 3), (Counting, "24 of them", numberChance, 2), (Method, "three piles, weigh two", 0.75, 1) }
                .Select(v => new JudgedAnswer
                {
                    TeaserId = v.Item1.Id, Submission = v.Item2, Chance = v.Item3,
                    Against = v.Item1.Fingerprint(), JudgedAt = new DateTime(2026, 9, 7, v.Item4, 0, 0),
                })));
        Services.AddSingleton(_env.NewTeaserStore());       // the last registration wins
        Services.AddSingleton(new JudgedAnswerStore(_env));
    }

    [Fact]
    public void Each_row_says_which_bar_it_was_judged_against()
    {
        WithEachKindAt75();
        Services.AddSingleton(Options.Create(new JevOptions()));   // the shipped bars

        var page = Render<Admin>();

        Assert.Equal(["Word question, 70% bar", "Number question, 80% bar", "Explanation question, 70% bar"],
            page.FindAll(".jv-judged .jv-bar").Select(s => s.TextContent.Trim()));
        Assert.Equal(["Counts as right", "Counts as wrong", "Counts as right"],
            page.FindAll(".jv-judged .jv-verdict").Select(s => s.TextContent.Trim()));
    }

    [Fact]
    public void Moving_one_kinds_bar_relabels_only_its_rows()
    {
        WithEachKindAt75();
        Services.AddSingleton(Options.Create(new JevOptions { Threshold = 0.9, NumberThreshold = 0.625, ExplanationThreshold = 0.8 }));

        var page = Render<Admin>();

        Assert.Equal(["Word question, 90% bar", "Number question, 62.5% bar", "Explanation question, 80% bar"],
            page.FindAll(".jv-judged .jv-bar").Select(s => s.TextContent.Trim()));
        Assert.Equal(["Counts as wrong", "Counts as right", "Counts as wrong"],
            page.FindAll(".jv-judged .jv-verdict").Select(s => s.TextContent.Trim()));
    }

    [Fact]
    public void Agreeing_keeps_what_the_verdict_counted_as()
    {
        // So the replay knows what the author agreed with after a bar has moved: the same 75%
        // counts as right on the word question and wrong on the number question.
        WithEachKindAt75();
        Services.AddSingleton(Options.Create(new JevOptions()));
        var page = Render<Admin>();

        Press(page, 1, "jv-agree");   // the number question's
        Press(page, 0, "jv-agree");   // the word question's

        var kept = JsonSerializer.Deserialize<List<AgreedVerdict>>(_env.ReadDataFile(AgreedVerdictStore.FileName))!;
        Assert.Equal(
            [("24 of them", (bool?)false, (JevQuestionKind?)JevQuestionKind.Number, false), ("a ripe pear", true, JevQuestionKind.Word, false)],
            kept.Select(a => (a.Submission, a.CountedAsRight, a.Kind, a.Accepted)));
    }

    [Fact]
    public void Accepting_notes_the_verdict_for_the_replay_with_the_kind_it_had()
    {
        // The author's wording seldom matches what was typed, so only this note ties the new
        // accepted answer to Jev's verdict. A word wording makes the number question a word
        // question, and the note keeps the kind it had when Jev judged it.
        WithEachKindAt75();
        Services.AddSingleton(Options.Create(new JevOptions()));
        var page = Render<Admin>();

        page.FindAll(".jv-judged")[1].QuerySelector("button.jv-accept")!.Click();   // the number question's 75%
        page.Find("textarea.jv-accept-text").Input("a couple dozen");
        page.Find("button.jv-accept-add").Click();

        Assert.Equal(JevQuestionKind.Word, JevOptions.KindOf(Services.GetRequiredService<TeaserStore>().GetById(Counting.Id)!));
        var kept = Assert.Single(JsonSerializer.Deserialize<List<AgreedVerdict>>(_env.ReadDataFile(AgreedVerdictStore.FileName))!);
        Assert.Equal(("24 of them", true, (JevQuestionKind?)JevQuestionKind.Number, (bool?)false, true),
            (kept.Submission, kept.Accepted, kept.Kind, kept.CountedAsRight, kept.AuthorSaysRight));
    }

    [Fact]
    public void The_file_keeps_what_was_decided_not_what_follows_from_it()
    {
        // AuthorSaysRight is worked out from the rest each time it's read.
        new AgreedVerdictStore(_env).Add(Judged("right behind the leader", 0.95), countedAsRight: true, JevQuestionKind.Word);

        var text = _env.ReadDataFile(AgreedVerdictStore.FileName);

        Assert.Contains("\"CountedAsRight\": true", text);
        Assert.Contains("\"Kind\": \"Word\"", text);
        Assert.DoesNotContain(nameof(AgreedVerdict.AuthorSaysRight), text);
    }

    [Fact]
    public void A_chance_just_under_the_bar_never_reads_as_reaching_it()
    {
        // 79.6% rounds to 80%, which beside an 80% bar and "Counts as wrong" read as a mistake.
        WithEachKindAt75(numberChance: 0.796);
        Services.AddSingleton(Options.Create(new JevOptions()));

        var page = Render<Admin>();

        var row = page.FindAll(".jv-judged")[1];
        Assert.Equal("Number question, 80% bar", row.QuerySelector(".jv-bar")!.TextContent.Trim());
        Assert.Equal("Counts as wrong", row.QuerySelector(".jv-verdict")!.TextContent.Trim());
        Assert.Equal("Jev: 79.6% same answer", row.QuerySelector(".jv-chance")!.TextContent.Trim());
        Assert.Equal("Jev: 75% same answer", page.FindAll(".jv-judged")[0].QuerySelector(".jv-chance")!.TextContent.Trim());
    }

    [Theory]
    [InlineData(0.75, 0.8, "75%")]       // whole where whole is clear
    [InlineData(0.796, 0.8, "79.6%")]    // not "80%": it fails
    [InlineData(0.8, 0.8, "80%")]        // exactly the bar passes
    [InlineData(0.8049, 0.8, "80%")]     // rounds down, still on the bar
    [InlineData(0.6996, 0.7, "69.96%")]  // two places where one would read 70.0%
    [InlineData(0.824, 0.825, "82%")]    // a bar between whole numbers
    [InlineData(0.8245, 0.8245, "82.5%")]   // passes, so it may round up past the bar
    [InlineData(0.6999999999, 0.7, "just under 70%")]
    public void A_chance_shows_as_many_places_as_its_side_of_the_bar_needs(double chance, double bar, string shown)
    {
        Assert.Equal(shown, Admin.ChanceLabel(chance, bar));
    }

    protected override void Dispose(bool disposing)
    {
        _env.Dispose();
        base.Dispose(disposing);
    }
}
