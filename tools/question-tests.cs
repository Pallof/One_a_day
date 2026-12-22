#:project ../OneADay/OneADay.csproj
#:property PublishAot=false
#:property JsonSerializerIsReflectionEnabledByDefault=true

// Tests how the site grades answers to questions in the bank (PRD 02). Run from the repo folder:
//
//     sh deploy/pull-live-data.sh        (first, if any of the questions has been live)
//     ~/.dotnet/dotnet run tools/question-tests.cs -- CASES.json
//     ~/.dotnet/dotnet run tools/question-tests.cs -- CASES.json --jev
//     ~/.dotnet/dotnet run tools/question-tests.cs -- CASES.json --jev --parallel 12
//     ~/.dotnet/dotnet run tools/question-tests.cs -- CASES.json --data /some/other/App_Data
//
// CASES.json lists, for each question, answers that must be marked right and answers that must
// be marked wrong. "date" picks the question in teasers.json ("id" works too). "note" is yours:
//
//     [ { "date": "2026-12-29", "note": "...", "right": ["...", "..."], "wrong": ["...", "..."] } ]
//
// A cases file quotes the bank, so keep it in App_Data, which git leaves out. Never commit one.
//
// Every answer is cut to the answer box's length and graded by the site's own AnswerGrader, with
// the settings in appsettings.json: the checker, the question's not-accepted list, a verdict of
// Jev's the site has saved, then Jev. Two things differ from the site. The daily caps are lifted,
// and new verdicts go in a temporary copy of judged-answers.json, so App_Data is only read.
// The site reuses its saved verdicts, so without the live ones a run can pass on an answer the
// site grades the other way. That's what the pull is for.
//
// Without --jev, an answer that would go to Jev is counted as undecided and the run can't pass.
// With --jev, Jev is asked, with the key in user-secrets (or the Jev__ApiKey environment
// variable). The key is never printed.
//
// Besides the listed answers, it checks for each question that every accepted answer, and the
// usual ways of typing the first one ("Is it ...?", "I think it's ...", capitals, a full stop),
// is marked right, and that every not-accepted answer is marked wrong.
//
// It never prints a question, but it does print answers: those graded the wrong way, those left
// undecided and Jev's close calls. So its output is as private as the cases file. Exit code 0
// when every answer was graded as expected, 1 when not, 2 when it couldn't run.

using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OneADay.Models;
using OneADay.Services;

const string Usage = "Usage: dotnet run tools/question-tests.cs -- CASES.json [--jev] [--parallel 1-16] [--data APP_DATA]";
const double CloseToBar = 0.1;

string? casesPath = null;
var data = Path.Combine("OneADay", "App_Data");
var askJev = false;
var parallel = 6;
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--data" when i + 1 < args.Length:
            data = args[++i];
            break;
        case "--jev":
            askJev = true;
            break;
        case "--parallel" when i + 1 < args.Length && int.TryParse(args[i + 1], out var p) && p is >= 1 and <= 16:
            parallel = p;
            i++;
            break;
        case var a when !a.StartsWith("--") && casesPath is null:
            casesPath = a;
            break;
        default:
            return CantRun(Usage);
    }
}
if (casesPath is null)
{
    return CantRun(Usage);
}

List<BrainTeaser> teasers;
try
{
    (teasers, _, _) = JevReplay.Load(data);
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
{
    return CantRun($"Couldn't read {data}: {e.Message}");
}

List<Case?>? cases;
try
{
    cases = JsonSerializer.Deserialize<List<Case?>>(File.ReadAllText(casesPath), new JsonSerializerOptions(JsonSerializerDefaults.Web));
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
{
    return CantRun($"Couldn't read {casesPath}: {e.Message}");
}
if (cases is not { Count: > 0 })
{
    return CantRun($"{casesPath} lists no questions, so there's nothing to test.");
}
if (cases.Any(c => c is null || (c.Id ?? c.Date) is null || (c.Right ?? []).Concat(c.Wrong ?? []).Any(a => a is null)))
{
    return CantRun($"{casesPath} has an entry with no date or id, or an empty (null) answer.");
}

// The site's settings, and only the key from this machine: a bar or a model tried out in
// user-secrets isn't what the live site grades by.
var settings = new JevOptions();
new ConfigurationBuilder()
    .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"))
    .Build().GetSection(JevOptions.Section).Bind(settings);
settings.MaxPerDay = settings.MaxPerAddressPerDay = int.MaxValue;
settings.ApiKey = new ConfigurationBuilder()
    .AddUserSecrets(typeof(JevOptions).Assembly)  // the site's own user-secrets, by the id in OneADay.csproj
    .AddEnvironmentVariables()
    .Build()[$"{JevOptions.Section}:{nameof(JevOptions.ApiKey)}"] ?? "";
if (askJev && string.IsNullOrWhiteSpace(settings.ApiKey))
{
    return CantRun("--jev needs Jev's key in user-secrets (Jev:ApiKey) or the Jev__ApiKey environment variable.");
}
if (!settings.Enabled)
{
    Console.WriteLine("Jev is switched off in appsettings.json, so the checker alone decides, as on the site.");
}
IAnswerJudge? jev = askJev
    ? new JevClient(new ServiceCollection().AddHttpClient().BuildServiceProvider().GetRequiredService<IHttpClientFactory>(),
        Options.Create(settings), NullLogger<JevClient>.Instance)
    : null;
if (!askJev)
{
    settings.ApiKey = "none: nothing is sent";  // so the grader gets as far as asking, and Listener notes that it did
}

// The store writes each new verdict to its file, so it gets a temporary folder of its own.
var scratch = Directory.CreateTempSubdirectory("question-tests-");
try
{
    var kept = Path.Combine(data, JudgedAnswerStore.FileName);
    var scratchData = Directory.CreateDirectory(Path.Combine(scratch.FullName, "App_Data"));
    if (File.Exists(kept))
    {
        File.Copy(kept, Path.Combine(scratchData.FullName, JudgedAnswerStore.FileName));
    }
    var judged = new JudgedAnswerStore(new Folder(scratch.FullName));
    Console.WriteLine($"Jev verdicts saved in {data}: {judged.Count}");
    using var listener = new Listener(jev, parallel);
    var grader = new AnswerGrader(listener, judged, Options.Create(settings), NullLogger<AnswerGrader>.Instance);
    return await Run(new Site(grader, judged, listener, settings, AppTime.NowPacific));
}
finally
{
    scratch.Delete(recursive: true);
}

int CantRun(string why)
{
    Console.Error.WriteLine(why);
    return 2;
}

async Task<int> Run(Site site)
{
    int wrongWay = 0, undecided = 0, noVerdict = 0, badCases = 0;
    foreach (var c in cases)
    {
        var key = (c!.Id ?? c.Date)!;
        var matches = teasers.Where(t => c.Id is null ? Day(t) == key : t.Id.ToString().Equals(key, StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches.Count != 1 || matches[0].AcceptedAnswers().Count == 0)
        {
            Console.WriteLine($"{key}: {matches.Count switch { 0 => "no question", 1 => "no accepted answer on the question", var n => $"{n} questions" }} with that date or id");
            badCases++;
            continue;
        }
        var t = matches[0];

        var right = new List<string>();
        var wrong = new List<string>();
        foreach (var a in t.AcceptedAnswers())
        {
            right.AddRange([a, a.ToUpperInvariant(), a.ToLowerInvariant(), a + ".", a + "!", "  " + a + "  "]);
        }
        var first = t.AcceptedAnswers()[0];
        right.AddRange([$"Is it {first}?", $"is it {first}", $"I think it's {first}", $"The answer is {first}", $"{first}?"]);
        foreach (var n in (t.NotAccepted ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            wrong.AddRange([n, n.ToUpperInvariant(), n + "."]);
        }
        right = right.Concat(c.Right ?? []).Select(a => a!).Distinct().ToList();
        wrong = wrong.Concat(c.Wrong ?? []).Select(a => a!).Distinct().ToList();
        var both = right.Intersect(wrong).ToList();

        var graded = await Task.WhenAll(right.Select(s => Grade(site, t, s, true)).Concat(wrong.Select(s => Grade(site, t, s, false))));
        int Count(Outcome o) => graded.Count(g => g.Outcome == o);
        wrongWay += Count(Outcome.WrongWay);
        undecided += Count(Outcome.Undecided);
        noVerdict += Count(Outcome.NoVerdict);
        badCases += both.Count;

        string[] trouble =
        [
            .. Tally(Count(Outcome.WrongWay), "wrong way"), .. Tally(Count(Outcome.Undecided), "undecided"),
            .. Tally(Count(Outcome.NoVerdict), "without a verdict"), .. Tally(both.Count, "in both lists"),
        ];
        var byJev = graded.Count(g => g.ByJev);
        Console.WriteLine($"{Day(t)} {t.Difficulty,-6} {JevOptions.KindOf(t),-11} {right.Count,3} right, {wrong.Count,3} wrong: " +
                          (trouble.Length == 0 ? "all as expected" : string.Join(", ", trouble)) + (byJev > 0 ? $" ({byJev} decided by Jev)" : ""));
        foreach (var line in both.Select(s => $"in both lists: [{s}]").Concat(graded.Where(g => g.Note is not null).OrderBy(g => g.Outcome).Select(g => g.Note)))
        {
            Console.WriteLine($"    {line}");
        }
    }

    Console.WriteLine();
    if (askJev)
    {
        Console.WriteLine($"Asked Jev {site.Listener.Asked} times.");
    }
    string[] failures =
    [
        .. Tally(wrongWay, "graded the wrong way"), .. Tally(undecided, "would go to Jev (run with --jev to decide them)"),
        .. Tally(noVerdict, "got no verdict from Jev (run it again)"), .. Tally(badCases, "to fix in the cases file"),
    ];
    Console.WriteLine(failures.Length == 0 ? "PASS" : $"FAIL: {string.Join(", ", failures)}");
    return failures.Length == 0 ? 0 : 1;
}

// The verdict is always the site's own grader's. What follows it only works out who decided, for the
// report. A Jev verdict that went the right way but near the bar is a close call: Jev doesn't always
// score an answer the same, so it could go the other way another day.
async Task<Graded> Grade(Site site, BrainTeaser t, string typed, bool shouldPass)
{
    // As ChallengeView does before grading: a blank box isn't sent, and a long answer is cut.
    var s = typed.Length > t.MaxSubmissionLength() ? typed[..t.MaxSubmissionLength()] : typed;
    var passes = !string.IsNullOrWhiteSpace(typed) && await site.Grader.IsCorrectAsync(t, s);

    var shown = s.Length == typed.Length ? $"[{typed}]" : $"[{typed}] (cut to {s.Length} characters)";
    var asWanted = passes == shouldPass;
    var want = shouldPass ? "right" : "wrong";
    if (site.Listener.Heard.TryGetValue((t.Question, s), out var heard) && heard is null)
    {
        return site.Listener.AsksJev
            ? new(Outcome.NoVerdict, $"Jev gave no verdict, should be {want}: {shown}")
            : new(Outcome.Undecided, $"goes to Jev, should be {want}: {shown}");
    }

    // A step added to the grader later shows up here as the unknown reason, never as a pass.
    var unknown = $"the site's grader {(passes ? "accepts it" : "turns it down")}, for a reason this report doesn't know";
    var chance = heard;
    string who;
    if (string.IsNullOrWhiteSpace(typed))
    {
        who = "a blank answer isn't sent";
    }
    else if (heard is not null)
    {
        who = $"Jev {(passes ? "passes" : "fails")} it";
    }
    else if (t.AcceptsAnswer(s))
    {
        who = passes ? "the checker accepts it" : unknown;
    }
    else if (t.RulesOut(s))
    {
        who = passes ? unknown : "the not-accepted list turns it down";
    }
    else if (t.AllowsSecondOpinion(s) && site.Judged.Find(t.Id, s) is { } earlier && earlier.StillStandsFor(t))
    {
        chance = earlier.Chance;
        who = (earlier.JudgedAt < site.Started
            ? $"Jev's verdict saved on {earlier.JudgedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} " : "Jev ") + (passes ? "passes it" : "fails it");
    }
    else
    {
        who = passes ? unknown : "the checker turns it down and Jev isn't asked";
    }

    var bar = site.Settings.BarFor(t);
    var score = chance is { } v ? string.Create(CultureInfo.InvariantCulture, $" at {v:0.00}, the bar is {bar:0.00}") : "";
    if (!asWanted)
    {
        return new(Outcome.WrongWay, $"should be {want}, {who}{score}: {shown}", heard is not null);
    }
    var close = chance is { } near && Math.Abs(near - bar) < CloseToBar;
    return new(Outcome.AsExpected, close ? $"close call: {who}{score}: {shown}" : null, heard is not null);
}

static string Day(BrainTeaser t) => t.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

static IEnumerable<string> Tally(int count, string what) => count > 0 ? [$"{count} {what}"] : [];

/// <summary>One question's cases. A misspelt field is an error: its answers would go untested.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
record Case(string? Id, string? Date, string? Note, List<string?>? Right, List<string?>? Wrong);

/// <summary>In the order they're reported.</summary>
enum Outcome { WrongWay, NoVerdict, Undecided, AsExpected }

record Graded(Outcome Outcome, string? Note, bool ByJev = false);

/// <summary>The site's grader, and what's needed to report on it.</summary>
record Site(AnswerGrader Grader, JudgedAnswerStore Judged, Listener Listener, JevOptions Settings, DateTime Started);

/// <summary>Passes the grader's questions on to Jev, a few at once, and keeps what came back. With no Jev, it only notes them.</summary>
sealed class Listener(IAnswerJudge? jev, int atOnce) : IAnswerJudge, IDisposable
{
    private readonly SemaphoreSlim _gate = new(atOnce);
    private int _asked;

    public ConcurrentDictionary<(string Question, string Submission), double?> Heard { get; } = new();

    public bool AsksJev => jev is not null;

    public int Asked => _asked;

    public async Task<double?> ChanceSameAnswerAsync(
        string question, IReadOnlyList<string> accepted, string submission, string instructions, CancellationToken cancellationToken)
    {
        double? chance = null;
        if (jev is not null)
        {
            await _gate.WaitAsync(cancellationToken);
            try
            {
                Interlocked.Increment(ref _asked);
                chance = await jev.ChanceSameAnswerAsync(question, accepted, submission, instructions, cancellationToken);
            }
            finally
            {
                _gate.Release();
            }
        }
        Heard[(question, submission)] = chance;
        return chance;
    }

    public void Dispose() => _gate.Dispose();
}

/// <summary>Only so <see cref="JudgedAnswerStore"/> can find its folder.</summary>
sealed class Folder(string root) : IWebHostEnvironment
{
    public string ContentRootPath { get; set; } = root;
    public string WebRootPath { get; set; } = root;
    public string ApplicationName { get; set; } = nameof(OneADay);
    public string EnvironmentName { get; set; } = "Production";
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
}
