#:project ../OneADay/OneADay.csproj
#:property PublishAot=false
#:property JsonSerializerIsReflectionEnabledByDefault=true

// Tests how the site grades answers to questions in the bank (PRD 02). Run from the repo folder:
//
//     ~/.dotnet/dotnet run tools/question-tests.cs -- CASES.json
//     ~/.dotnet/dotnet run tools/question-tests.cs -- CASES.json --jev
//     ~/.dotnet/dotnet run tools/question-tests.cs -- CASES.json --jev --parallel 12
//     ~/.dotnet/dotnet run tools/question-tests.cs -- CASES.json --data /some/other/App_Data
//
// CASES.json lists, for each question, answers that must be marked right and answers that must
// be marked wrong. "date" picks the question in teasers.json ("id" works too):
//
//     [ { "date": "2026-12-29", "right": ["...", "..."], "wrong": ["...", "..."] } ]
//
// A cases file quotes the bank, so keep it in App_Data, which git leaves out. Never commit one.
//
// Every answer goes through the same steps as on the site (AnswerGrader): the checker accepts
// it, or the question's not-accepted list turns it down, or, if the question allows a second
// opinion, Jev decides against the question's bar. Without --jev, an answer that would go to
// Jev is counted as undecided and the run can't pass. With --jev, Jev is asked, with the key in
// user-secrets (or the Jev__ApiKey environment variable); its verdicts aren't saved and the
// site's daily caps don't apply. The key is never printed.
//
// Besides the listed answers, it checks for each question that every accepted answer, and the
// usual ways of typing the first one ("Is it ...?", "I think it's ...", capitals, a full stop),
// is marked right, and that every not-accepted answer is marked wrong.
//
// It prints each question's date and level and the answers that went the wrong way, never the
// question. Exit code 0 when every answer was graded as expected.

using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OneADay.Models;
using OneADay.Services;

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
            Console.Error.WriteLine("Usage: dotnet run tools/question-tests.cs -- CASES.json [--jev] [--parallel 1-16] [--data APP_DATA]");
            return 2;
    }
}
if (casesPath is null || !File.Exists(casesPath))
{
    Console.Error.WriteLine($"No cases file{(casesPath is null ? "" : $" at {casesPath}")}. Usage: dotnet run tools/question-tests.cs -- CASES.json [--jev]");
    return 2;
}

var (teasers, _, _) = JevReplay.Load(data);
var settings = new JevOptions();
new ConfigurationBuilder()
    .AddUserSecrets(typeof(JevOptions).Assembly)  // the site's own user-secrets, by the id in OneADay.csproj
    .AddEnvironmentVariables()
    .Build().GetSection(JevOptions.Section).Bind(settings);
settings.Enabled = true;
if (askJev && string.IsNullOrWhiteSpace(settings.ApiKey))
{
    Console.Error.WriteLine("--jev needs Jev's key in user-secrets (Jev:ApiKey) or the Jev__ApiKey environment variable.");
    return 2;
}
IAnswerJudge? jev = askJev
    ? new JevClient(new ServiceCollection().AddHttpClient().BuildServiceProvider().GetRequiredService<IHttpClientFactory>(),
        Options.Create(settings), NullLogger<JevClient>.Instance)
    : null;
using var gate = new SemaphoreSlim(parallel);  // questions to Jev at once
var asked = 0;

var cases = JsonDocument.Parse(File.ReadAllText(casesPath)).RootElement;
var failed = 0;
var undecided = 0;
foreach (var c in cases.EnumerateArray())
{
    var key = c.TryGetProperty("id", out var id) ? id.GetString()! : c.GetProperty("date").GetString()!;
    var matches = teasers.Where(t => t.Id.ToString() == key || t.Date.ToString("yyyy-MM-dd") == key).ToList();
    if (matches.Count != 1)
    {
        Console.WriteLine($"{key}: {(matches.Count == 0 ? "no question" : $"{matches.Count} questions")} with that date or id");
        failed++;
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
    right.AddRange(c.GetProperty("right").EnumerateArray().Select(x => x.GetString()!));
    wrong.AddRange(c.GetProperty("wrong").EnumerateArray().Select(x => x.GetString()!));
    right = right.Distinct().ToList();
    wrong = wrong.Distinct().ToList();
    foreach (var both in right.Intersect(wrong).ToList())
    {
        Console.WriteLine($"    in both lists: [{both}]");
        failed++;
    }

    var results = await Task.WhenAll(right.Select(s => Grade(t, s, true)).Concat(wrong.Select(s => Grade(t, s, false))));
    var problems = results.Where(r => r.Problem is not null).ToList();
    var byJev = results.Count(r => r.Path == "Jev");
    var open = results.Count(r => r.Path == "to Jev");
    failed += problems.Count(r => r.Path != "to Jev");
    undecided += open;
    var kind = JevOptions.KindOf(t);
    Console.WriteLine($"{t.Date:yyyy-MM-dd} {t.Difficulty,-6} {kind,-11} {right.Count,3} right, {wrong.Count,3} wrong: " +
                      (problems.Count == 0 ? "all as expected" : $"{problems.Count(r => r.Path != "to Jev")} wrong way, {open} undecided") +
                      (byJev > 0 ? $" ({byJev} decided by Jev)" : ""));
    foreach (var p in problems.OrderBy(p => p.Path))
    {
        Console.WriteLine($"    {p.Problem}");
    }
    foreach (var r in results.Where(r => r.Close is not null))
    {
        Console.WriteLine($"    close call: {r.Close}");
    }
}
Console.WriteLine();
if (askJev)
{
    Console.WriteLine($"Asked Jev {asked} times.");
}
Console.WriteLine(failed == 0 && undecided == 0 ? "PASS" :
    $"FAIL: {failed} graded the wrong way" + (undecided > 0 ? $", {undecided} would go to Jev (run with --jev to decide them)" : ""));
return failed == 0 && undecided == 0 ? 0 : 1;

// The site's grading, step by step (AnswerGrader.IsCorrectAsync), minus the saved verdicts and caps.
// A Jev verdict that went the right way but within 0.1 of the bar is a close call: Jev doesn't
// always score an answer the same, so it could go the other way another day.
async Task<(string Path, string? Problem, string? Close)> Grade(BrainTeaser t, string s, bool shouldPass)
{
    var want = shouldPass ? "right" : "wrong";
    if (t.AcceptsAnswer(s))
    {
        return ("checker", shouldPass ? null : $"should be wrong, the checker accepts it: [{s}]", null);
    }
    if (t.RulesOut(s))
    {
        return ("not accepted", shouldPass ? $"should be right, the not-accepted list turns it down: [{s}]" : null, null);
    }
    if (!t.AllowsSecondOpinion(s))
    {
        return ("checker", shouldPass ? $"should be right, the checker turns it down and Jev isn't asked: [{s}]" : null, null);
    }
    if (jev is null)
    {
        return ("to Jev", $"goes to Jev, should be {want}: [{s}]", null);
    }
    double? chance;
    await gate.WaitAsync();
    try
    {
        Interlocked.Increment(ref asked);
        chance = await jev.ChanceSameAnswerAsync(t.Question, t.AcceptedAnswers(), s, JevInstructions.For(t), default);
    }
    finally
    {
        gate.Release();
    }
    if (chance is not { } v)
    {
        return ("Jev", $"Jev gave no verdict, should be {want}: [{s}]", null);
    }
    var passes = settings.Passes(v, t);
    var close = passes == shouldPass && Math.Abs(v - settings.BarFor(JevOptions.KindOf(t))) < 0.1
        ? $"Jev {(passes ? "passes" : "fails")} it at {v:0.00}, the bar is {settings.BarFor(JevOptions.KindOf(t)):0.00}: [{s}]" : null;
    return ("Jev", passes == shouldPass ? null : $"should be {want}, Jev {(passes ? "passes" : "fails")} it ({v:0.00}): [{s}]", close);
}
