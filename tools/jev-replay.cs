#:project ../OneADay/OneADay.csproj
#:property PublishAot=false

// Replays Jev's kept verdicts against other bars, to choose between them without asking Jev
// again or changing what visitors see (PRD 02, issue 75). Run from the repo folder:
//
//     ~/.dotnet/dotnet run tools/jev-replay.cs
//     ~/.dotnet/dotnet run tools/jev-replay.cs -- --scheme 0.7,0.85,0.65 --scheme 0.6,0.8,0.6
//     ~/.dotnet/dotnet run tools/jev-replay.cs -- --data /some/other/App_Data
//
// A scheme is the word, number and explanation bars. The shipped bars are always tried first.
// It only reads App_Data (teasers.json, judged-answers.json, agreed-verdicts.json), so the site
// can stay running. For the live verdicts, run sh deploy/pull-live-data.sh first. It prints
// counts and dates, never a typed answer or a question.

using OneADay.Services;

var data = Path.Combine("OneADay", "App_Data");
var extra = new List<ReplayScheme>();
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--data" when i + 1 < args.Length:
            data = args[++i];
            break;
        case "--scheme" when i + 1 < args.Length:
            if (ReplayScheme.Parse(args[++i], $"yours {extra.Count + 1}") is not { } scheme)
            {
                Console.Error.WriteLine($"\"{args[i]}\" isn't a scheme: give three bars from 0 to 1, as 0.7,0.8,0.65.");
                return 1;
            }
            extra.Add(scheme);
            break;
        default:
            Console.Error.WriteLine("Usage: dotnet run tools/jev-replay.cs [-- [--data APP_DATA] [--scheme WORD,NUMBER,EXPLANATION]...]");
            return 1;
    }
}

var shipped = new JevOptions();
var schemes = new List<ReplayScheme> { new("shipped", shipped) };
schemes.AddRange(extra.Count > 0 ? extra :
[
    ReplayScheme.Of("one bar, as before", 0.7, 0.7, 0.7),
    ReplayScheme.Of("issue 75 (number 0.80)", 0.7, 0.8, 0.65),
    ReplayScheme.Of("issue 75 (number 0.85)", 0.7, 0.85, 0.65),
]);

try
{
    var (teasers, judged, agreed) = JevReplay.Load(data);
    Console.Write(JevReplay.Format(JevReplay.Run(teasers, judged, agreed, shipped, schemes)));
    return 0;
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
{
    Console.Error.WriteLine($"Couldn't read {data}: {e.Message}");
    return 1;
}
