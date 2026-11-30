using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OneADay.Components.Pages;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// Admin's "No closeness meter" tick (PRD 05): off by default, so a question that can have a
/// meter has one, saved with the teaser, and explained under the tick. Every question here is
/// made up.
/// </summary>
public class ClosenessAdminTests : BunitContext
{
    private readonly TestEnvironment _env = new();

    private static readonly BrainTeaser Jar = new()
    {
        Id = Guid.Parse("4b1f0c2e-8a57-4d2b-9c61-1e3f5a7b9d02"),
        Date = new DateOnly(2026, 9, 1),
        Question = "How many marbles are in the jar?",
        Answer = "533; 533 marbles",
    };

    private static readonly BrainTeaser Sequence = new()
    {
        Id = Guid.Parse("9e8d7c6b-5a49-4382-a716-5f4e3d2c1b0a"),
        Date = new DateOnly(2026, 9, 2),
        Question = "What comes next: 2, 12, 1112, ...?",
        Answer = "3112",
        NoClosenessMeter = true,
    };

    private void Start(params BrainTeaser[] teasers)
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        _env.SeedTeasers(teasers);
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

    private BrainTeaser Saved(Guid id) => Services.GetRequiredService<TeaserStore>().GetById(id)!;

    /// <summary>The teaser table's row: the recycling box's Up next list names the question too.</summary>
    private static AngleSharp.Dom.IElement Row(IRenderedComponent<Admin> page, string question) =>
        page.FindAll("tr").Where(row => row.QuerySelector("td.oad-cell-actions") is not null)
            .Single(row => row.TextContent.Contains(question));

    private static void Edit(IRenderedComponent<Admin> page, string question) =>
        Row(page, question).QuerySelectorAll("td.oad-cell-actions button").Single(b => b.TextContent == "Edit").Click();

    private static void Save(IRenderedComponent<Admin> page) =>
        page.Find(".oad-admin-actions button.oad-btn-green").Click();

    private static string Note(IRenderedComponent<Admin> page) => page.Find(".oad-meter-note").TextContent.Trim();

    [Fact]
    public void A_new_question_starts_with_the_meter_on()
    {
        Start(Jar);
        var page = Render<Admin>();

        Assert.False(page.Find("#no-meter").HasAttribute("checked"));
    }

    [Fact]
    public void Ticking_it_saves_it_with_the_teaser()
    {
        Start(Jar);
        var page = Render<Admin>();

        Edit(page, Jar.Question);
        page.Find("#no-meter").Change(true);
        Save(page);

        Assert.True(Saved(Jar.Id).NoClosenessMeter);
        Assert.Contains("\"NoClosenessMeter\": true", _env.ReadDataFile("teasers.json"));
    }

    [Fact]
    public void Editing_a_ticked_question_keeps_the_tick()
    {
        Start(Sequence);
        var page = Render<Admin>();

        Edit(page, Sequence.Question);
        Assert.True(page.Find("#no-meter").HasAttribute("checked"));
        Save(page);

        Assert.True(Saved(Sequence.Id).NoClosenessMeter);
    }

    [Fact]
    public void Unticking_it_turns_the_meter_back_on()
    {
        Start(Sequence);
        var page = Render<Admin>();

        Edit(page, Sequence.Question);
        page.Find("#no-meter").Change(false);
        Save(page);

        Assert.False(Saved(Sequence.Id).NoClosenessMeter);
    }

    [Fact]
    public void The_note_says_what_a_wrong_number_will_get()
    {
        Start(Jar, Sequence);
        var page = Render<Admin>();

        Edit(page, Jar.Question);
        Assert.StartsWith("On. A wrong number gets Cold, Warm or Close, measured from 533.", Note(page));

        page.Find("#no-meter").Change(true);
        Assert.StartsWith("Off.", Note(page));
    }

    [Theory]
    [InlineData("a teapot")]
    [InlineData("9")]
    public void The_note_says_when_the_answer_gets_no_meter_either_way(string answer)
    {
        Start(Jar);
        var page = Render<Admin>();
        page.Find("#answer").Change("533");
        Assert.StartsWith("On.", Note(page));   // so the note below is the answer's doing, not a blank form's

        page.Find("#answer").Change(answer);

        Assert.StartsWith("This answer gets no meter either way", Note(page));
    }

    [Fact]
    public void The_teaser_list_marks_a_question_with_its_meter_off()
    {
        Start(Jar, Sequence);
        var page = Render<Admin>();

        Assert.Equal("no meter", Row(page, Sequence.Question).QuerySelector(".oad-no-meter-chip")?.TextContent);
        Assert.Null(Row(page, Jar.Question).QuerySelector(".oad-no-meter-chip"));
    }

    [Fact]
    public void A_bank_saved_before_the_tick_existed_loads_with_the_meter_on()
    {
        // Beside a teaser saved with the tick, so the field is read from the file, not just defaulted.
        _env.WriteDataFile("teasers.json", """
            [{ "Id": "4b1f0c2e-8a57-4d2b-9c61-1e3f5a7b9d02", "Date": "2026-09-01",
               "Question": "How many marbles are in the jar?", "Answer": "533" },
             { "Id": "9e8d7c6b-5a49-4382-a716-5f4e3d2c1b0a", "Date": "2026-09-02",
               "Question": "What comes next: 2, 12, 1112, ...?", "Answer": "3112", "NoClosenessMeter": true }]
            """);

        var store = _env.NewTeaserStore();

        Assert.True(store.GetById(Jar.Id)!.ShowsClosenessMeter());
        Assert.True(store.GetById(Sequence.Id)!.NoClosenessMeter);
        Assert.False(store.GetById(Sequence.Id)!.ShowsClosenessMeter());
    }
}
