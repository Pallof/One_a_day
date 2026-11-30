using System.Text.Json;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// The offline replay of Jev's kept verdicts against other bars (PRD 02, issue 75), scored
/// against the author's own rulings. Every question and answer here is made up.
/// </summary>
public sealed class JevReplayTests : IDisposable
{
    private readonly TestEnvironment _env = new();

    private static readonly BrainTeaser Pear = new()
    {
        Id = Guid.Parse("6b2d3f40-5c7e-4f90-8b1c-2d3e4f5a6b71"), Question = "Which fruit did the farmer leave in the barn?",
        Answer = "the pear; pear", NotAccepted = "the apple",
    };

    private static readonly BrainTeaser Spiders = new()
    {
        Id = Guid.Parse("6b2d3f40-5c7e-4f90-8b1c-2d3e4f5a6b72"), Question = "How many legs do three spiders have between them?",
        Answer = "24; 24 legs",
    };

    /// <summary><see cref="Spiders"/> after the author accepted "24 of them" with Accept….</summary>
    private static readonly BrainTeaser SpidersNow = new()
    {
        Id = Spiders.Id, Question = Spiders.Question, Answer = "24; 24 legs; 24 of them",
    };

    private static readonly BrainTeaser Coins = new()
    {
        Id = Guid.Parse("6b2d3f40-5c7e-4f90-8b1c-2d3e4f5a6b73"), Question = "How can you find the one light coin among nine in two weighings?",
        Answer = "Split the coins into three groups of three and weigh two of the groups",
    };

    private static JudgedAnswer Verdict(BrainTeaser teaser, string typed, double chance, int day = 1) => new()
    {
        TeaserId = teaser.Id, Submission = typed, Chance = chance, Against = teaser.Fingerprint(),
        JudgedAt = new DateTime(2026, 9, day, 8, 0, 0),
    };

    private static AgreedVerdict Agreed(JudgedAnswer verdict, bool? countedAsRight, bool accepted = false, JevQuestionKind? kind = null) => new()
    {
        TeaserId = verdict.TeaserId, Submission = verdict.Submission, Chance = verdict.Chance,
        Against = verdict.Against, JudgedAt = verdict.JudgedAt, CountedAsRight = countedAsRight,
        Accepted = accepted, Kind = kind,
    };

    /// <summary><see cref="Spiders"/> after the author accepted a word wording, which makes it a word question.</summary>
    private static readonly BrainTeaser SpidersInWords = new()
    {
        Id = Spiders.Id, Question = Spiders.Question, Answer = "24; 24 legs; a couple dozen; 24 of them",
    };

    private static readonly JevOptions Shipped = new();   // 0.7 / 0.8 / 0.7

    private static ReplayResult Only(ReplayReport report) => Assert.Single(report.Results);

    private static ReplayReport Run(IReadOnlyList<JudgedAnswer> judged, IReadOnlyList<AgreedVerdict> agreed,
        ReplayScheme scheme, params BrainTeaser[] teasers) =>
        JevReplay.Run(teasers.Length > 0 ? teasers : [Pear, SpidersNow, Coins], judged, agreed, Shipped, [scheme]);

    public void Dispose() => _env.Dispose();

    [Fact]
    public void Each_scheme_is_scored_against_the_authors_rulings()
    {
        var agreedRight = Verdict(Pear, "a ripe pear", 0.75);
        var agreedWrong = Verdict(Coins, "pile them all on together", 0.62);
        var judged = new[]
        {
            agreedRight,                              // agreed with, counted right: right
            Verdict(Pear, "the apple", 0.66),         // ruled wrong since: wrong
            Verdict(Spiders, "24 of them", 0.72),     // accepted since (so made before an edit): right
            agreedWrong,                              // agreed with, counted wrong: wrong
            Verdict(Pear, "a pear tree", 0.95),       // no ruling: not scored
        };
        var agreed = new[] { Agreed(agreedRight, true), Agreed(agreedWrong, false) };

        var strict = Only(Run(judged, agreed, ReplayScheme.Of("strict", 0.7, 0.8, 0.7)));
        var lenient = Only(Run(judged, agreed, ReplayScheme.Of("lenient", 0.6, 0.7, 0.6)));

        // Strict fails the 0.72 the author accepted. Lenient passes it, and also the 0.66 they
        // ruled wrong and the 0.62 they agreed was wrong.
        Assert.Equal((3, 0, 1, 0), (strict.Agrees, strict.PassesRuledWrong, strict.FailsRuledRight, strict.FlipsStanding));
        Assert.Equal((2, 2, 0), (lenient.Agrees, lenient.PassesRuledWrong, lenient.FailsRuledRight));
        Assert.Equal(3, lenient.Passed[JevQuestionKind.Word]);
        Assert.Equal(1, lenient.Passed[JevQuestionKind.Number]);
        Assert.Equal(1, lenient.Passed[JevQuestionKind.Explanation]);
    }

    [Fact]
    public void The_report_counts_verdicts_kinds_and_rulings()
    {
        var agreed = Verdict(Pear, "a ripe pear", 0.75, day: 3);
        var judged = new[]
        {
            agreed,
            Verdict(Pear, "the apple", 0.66, day: 2),
            Verdict(Spiders, "24 of them", 0.72, day: 5),
            Verdict(Coins, "pile them all on together", 0.1, day: 4),
            Verdict(new BrainTeaser { Id = Guid.NewGuid(), Answer = "gone" }, "deleted", 0.9),   // its question is gone
        };

        var report = Run(judged, [Agreed(agreed, true)], ReplayScheme.Of("a", 0.7, 0.8, 0.7));

        Assert.Equal((4, 3, 1), (report.Verdicts, report.Questions, report.Skipped));
        Assert.Equal((new DateTime(2026, 9, 2, 8, 0, 0), new DateTime(2026, 9, 5, 8, 0, 0)), (report.From, report.To));
        Assert.Equal([2, 1, 1], new[] { JevQuestionKind.Word, JevQuestionKind.Number, JevQuestionKind.Explanation }.Select(k => report.ByKind[k]));
        Assert.Equal(3, report.Standing);   // the spiders verdict was made before the edit
        Assert.Equal(2, report.InUse);      // nor is the one ruled wrong ever reused
        Assert.Equal(1, report.KindGuessed);   // the spiders verdict has no note of its kind then
        Assert.Equal((1, 1, 1, 3), (report.Agreed, report.RuledWrong, report.AcceptedSince, report.Rulings));
        var text = JevReplay.Format(report);
        Assert.Contains("1 made before an edit, with no note of their kind then, take the kind their question has now.", text);
        Assert.Contains("Still in force (not made before an edit): 3, of which a visitor can still be given 2.", text);
    }

    [Fact]
    public void A_verdict_made_before_an_edit_is_held_to_the_kind_its_question_had_then()
    {
        // Jev judged "24 of them" on a number question, and at 75% the 80% bar failed it. The
        // author then accepted it along with a word wording, so the question is a word question
        // now. Replayed at today's kind it would pass, as if visitors had been told right.
        var verdict = Verdict(Spiders, "24 of them", 0.75);
        verdict.Kind = JevQuestionKind.Number;

        var report = JevReplay.Run([SpidersInWords], [verdict], [], Shipped, [new ReplayScheme("shipped", Shipped)]);

        Assert.Equal(JevQuestionKind.Word, JevOptions.KindOf(SpidersInWords));
        var result = Only(report);
        Assert.Equal((0, 1, 0), (result.Agrees, result.FailsRuledRight, result.Passed[JevQuestionKind.Word]));
        Assert.Equal((1, 0), (report.ByKind[JevQuestionKind.Number], report.KindGuessed));
    }

    [Fact]
    public void A_reworded_Accept_is_a_ruling_and_keeps_the_kind_it_had()
    {
        // Accepted as "a couple dozen", which the checker doesn't match to what was typed, so
        // only admin's note links them. The verdict itself predates the kind being kept.
        var verdict = Verdict(Spiders, "two dozen, i reckon", 0.75);

        var report = JevReplay.Run([SpidersInWords], [verdict], [Agreed(verdict, false, accepted: true, kind: JevQuestionKind.Number)],
            Shipped, [new ReplayScheme("shipped", Shipped)]);

        Assert.False(SpidersInWords.AcceptsAnswer(verdict.Submission));
        Assert.Equal((1, 1, 0), (report.AcceptedSince, report.Rulings, report.Agreed));
        Assert.Equal((0, 1), (Only(report).Agrees, Only(report).FailsRuledRight));
        Assert.Equal((1, 0), (report.ByKind[JevQuestionKind.Number], report.KindGuessed));
    }

    [Fact]
    public void A_verdict_still_in_force_takes_the_kind_its_question_has_now()
    {
        // As the live site does. A kind noted then can only differ if how kinds are told changed.
        var verdict = Verdict(Pear, "a ripe pear", 0.75);
        verdict.Kind = JevQuestionKind.Number;

        var report = Run([verdict], [], ReplayScheme.Of("a", 0.7, 0.8, 0.7), Pear);

        Assert.Equal((1, 0), (report.ByKind[JevQuestionKind.Word], report.ByKind[JevQuestionKind.Number]));
        Assert.Equal(1, Only(report).Passed[JevQuestionKind.Word]);
    }

    [Theory]
    [InlineData("a ripe pear", 1)]       // reused for visitors: it flips
    [InlineData("the apple", 0)]         // ruled wrong: the ruling is checked first
    [InlineData("PEAR!", 0)]             // the checker passes it before Jev's verdict is looked at
    public void Flips_count_only_what_a_visitor_can_still_be_given(string typed, int flips)
    {
        // 66% passes a 60% word bar and fails the shipped 70% one.
        var result = Only(Run([Verdict(Pear, typed, 0.66)], [], ReplayScheme.Of("lenient", 0.6, 0.8, 0.7), Pear));

        Assert.Equal(flips, result.FlipsStanding);
    }

    [Fact]
    public void Flips_leave_out_answers_Jev_may_no_longer_be_asked_about()
    {
        // A number question, where a typed answer must name a number: "lots" never reaches the
        // bar. Kept from before that rule, say.
        var judged = new[] { Verdict(Spiders, "lots", 0.66), Verdict(Spiders, "24 in all", 0.66) };

        var result = Only(Run(judged, [], ReplayScheme.Of("lenient", 0.7, 0.6, 0.7), Spiders));

        Assert.Equal(1, result.FlipsStanding);
    }

    [Fact]
    public void A_ruling_beats_an_earlier_agreement()
    {
        // Agreed with as right, then ruled wrong: the ruling is the author's latest word.
        var verdict = Verdict(Pear, "the apple", 0.9);

        var result = Only(Run([verdict], [Agreed(verdict, true)], ReplayScheme.Of("a", 0.7, 0.8, 0.7)));

        Assert.Equal((0, 1), (result.Agrees, result.PassesRuledWrong));
    }

    [Theory]
    [InlineData(0.75, null, true)]    // agreed before the split, at the one 70% bar
    [InlineData(0.70, null, true)]    // exactly that bar
    [InlineData(0.6999, null, false)]
    [InlineData(0.65, null, false)]
    [InlineData(0.75, false, false)]  // what it counted as when agreed wins over any bar
    [InlineData(0.65, true, true)]
    public void An_agreement_is_with_what_the_verdict_counted_as_then(double chance, bool? countedAsRight, bool authorSaysRight)
    {
        var verdict = Verdict(Pear, "a ripe pear", chance);

        // A scheme that fails everything: it agrees exactly when the author said wrong.
        var result = Only(Run([verdict], [Agreed(verdict, countedAsRight)], ReplayScheme.Of("none", 1, 1, 1)));

        Assert.Equal(authorSaysRight ? 0 : 1, result.Agrees);
        Assert.Equal(authorSaysRight ? 1 : 0, result.FailsRuledRight);
    }

    [Fact]
    public void Each_verdict_is_held_to_its_own_questions_bar()
    {
        // The same 75% on a word and a number question: only the number bar moves between schemes.
        var judged = new[] { Verdict(Pear, "a ripe pear", 0.75), Verdict(Spiders, "24 of them", 0.75) };

        var level = Only(Run(judged, [], ReplayScheme.Of("a", 0.7, 0.7, 0.9), Pear, Spiders));
        var higher = Only(Run(judged, [], ReplayScheme.Of("b", 0.7, 0.8, 0.9), Pear, Spiders));

        Assert.Equal((1, 1), (level.Passed[JevQuestionKind.Word], level.Passed[JevQuestionKind.Number]));
        Assert.Equal((1, 0), (higher.Passed[JevQuestionKind.Word], higher.Passed[JevQuestionKind.Number]));
    }

    [Fact]
    public void Flips_count_only_verdicts_still_in_force()
    {
        // Against the shipped 0.8 number bar a 0.75 flips under a 0.7 one, but one made before an
        // edit is asked about again rather than reused, so it can't flip for a visitor.
        var standing = Verdict(Spiders, "about 24", 0.75);
        var stale = Verdict(Spiders, "24 or so", 0.75);
        stale.Against = "0123456789ABCDEF";

        var result = Only(Run([standing, stale], [], ReplayScheme.Of("a", 0.7, 0.7, 0.7), Spiders));

        Assert.Equal(2, result.Passed[JevQuestionKind.Number]);
        Assert.Equal(1, result.FlipsStanding);
    }

    [Fact]
    public void Chances_are_counted_in_bands_from_each_lower_edge()
    {
        var judged = new[] { 0.0, 0.49, 0.5, 0.69, 0.7, 0.85, 0.9, 1.0 }
            .Select((chance, i) => Verdict(Pear, $"answer {i}", chance)).ToList();

        var bands = Run(judged, [], ReplayScheme.Of("a", 0.7, 0.8, 0.7), Pear).Bands[JevQuestionKind.Word];

        // Edges 0, 0.5, 0.6, 0.65, 0.7, 0.75, 0.8, 0.85, 0.9
        Assert.Equal([2, 1, 0, 1, 1, 0, 0, 1, 2], bands);
    }

    [Fact]
    public void The_report_never_shows_a_typed_answer_or_a_question()
    {
        // It's meant to be pasted anywhere, and the bank is never published.
        var agreed = Verdict(Pear, "zebra crossing", 0.75);
        var judged = new[] { agreed, Verdict(Pear, "the apple", 0.66), Verdict(Spiders, "24 of them", 0.72), Verdict(Coins, "quokka method", 0.6) };
        var report = JevReplay.Run([Pear, SpidersNow, Coins], judged, [Agreed(agreed, true)], Shipped,
            [new ReplayScheme("shipped", Shipped), ReplayScheme.Of("other", 0.6, 0.7, 0.6)]);

        var text = JevReplay.Format(report);

        Assert.Contains("4 kept verdicts on 3 questions, judged 2026-09-01 to 2026-09-01.", text);
        Assert.Contains("shipped", text);
        foreach (var secret in new[] { "zebra", "apple", "24 of them", "quokka", "farmer", "spiders", "coin", "pear", "legs" })
        {
            Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData("0.7,0.8,0.65", 0.7, 0.8, 0.65)]
    [InlineData(" 0.6 , 0.85 , 0.6 ", 0.6, 0.85, 0.6)]
    [InlineData("0,1,0.5", 0, 1, 0.5)]
    public void A_scheme_is_three_bars_word_number_explanation(string text, double word, double number, double explanation)
    {
        var bars = ReplayScheme.Parse(text)!.Bars;

        Assert.Equal((word, number, explanation), (bars.Threshold, bars.NumberThreshold, bars.ExplanationThreshold));
    }

    [Theory]
    [InlineData("0.7,0.8")]
    [InlineData("0.7,0.8,0.65,0.9")]
    [InlineData("0.7,0.8,1.2")]
    [InlineData("0.7,-0.1,0.6")]
    [InlineData("NaN,NaN,NaN")]
    [InlineData("high,low,mid")]
    public void Anything_else_isnt_a_scheme(string text)
    {
        Assert.Null(ReplayScheme.Parse(text));
    }

    [Fact]
    public void Loading_only_reads_App_Data()
    {
        // Run on the author's real folder, so it must change nothing there: no agreed file is
        // created where there is none, and the others are left exactly as they were.
        var verdict = Verdict(Pear, "a ripe pear", 0.75);
        _env.SeedTeasers(Pear, Spiders);
        _env.WriteDataFile(JudgedAnswerStore.FileName, JsonSerializer.Serialize(new[] { verdict }));
        var folder = Path.Combine(_env.ContentRootPath, "App_Data");
        var before = Directory.GetFiles(folder).ToDictionary(f => f, f => (File.ReadAllText(f), File.GetLastWriteTimeUtc(f)));

        var (teasers, judged, agreed) = JevReplay.Load(folder);

        Assert.Equal([Pear.Id, Spiders.Id], teasers.Select(t => t.Id));
        Assert.Equal("a ripe pear", Assert.Single(judged).Submission);
        Assert.Empty(agreed);
        Assert.Equal(before, Directory.GetFiles(folder).ToDictionary(f => f, f => (File.ReadAllText(f), File.GetLastWriteTimeUtc(f))));
    }

    [Fact]
    public void Loading_reads_agreements_from_before_the_split_too()
    {
        // agreed-verdicts.json written before CountedAsRight existed.
        _env.SeedTeasers(Pear);
        _env.WriteDataFile(AgreedVerdictStore.FileName, JsonSerializer.Serialize(new[] { Verdict(Pear, "a ripe pear", 0.75) }));

        var (_, judged, agreed) = JevReplay.Load(Path.Combine(_env.ContentRootPath, "App_Data"));

        Assert.Empty(judged);
        var old = Assert.Single(agreed);
        Assert.Null(old.CountedAsRight);
        Assert.True(old.AuthorSaysRight);
    }

    [Fact]
    public void An_Accept_says_right_whatever_the_verdict_counted_as()
    {
        Assert.True(new AgreedVerdict { Chance = 0.3, CountedAsRight = false, Accepted = true }.AuthorSaysRight);
        Assert.False(new AgreedVerdict { Chance = 0.3, CountedAsRight = false }.AuthorSaysRight);
    }

    [Fact]
    public void Loading_a_folder_with_no_bank_says_so()
    {
        Assert.Throws<FileNotFoundException>(() => JevReplay.Load(Path.Combine(_env.ContentRootPath, "App_Data")));
    }
}
