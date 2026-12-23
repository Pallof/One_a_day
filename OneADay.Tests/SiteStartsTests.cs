using System.Diagnostics;
using System.Net;
using System.Text;

namespace OneADay.Tests;

/// <summary>
/// Starts the real site, Program.cs and all, the way Fly does. The other tests build each service
/// by hand, so a service the site couldn't build passed every one of them and stopped the live
/// site starting (2026-12-22).
/// </summary>
public sealed class SiteStartsTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("site-starts-");

    public void Dispose() => _root.Delete(recursive: true);

    [Fact]
    public async Task The_site_starts_in_production_and_answers_its_health_check()
    {
        var data = _root.CreateSubdirectory("App_Data").FullName;
        File.WriteAllText(Path.Combine(data, "teasers.json"),
            """[{"Id":"00000000-0000-0000-0000-0000000000aa","Date":"2026-01-01","Question":"Which farm animal says moo?","Answer":"cow"}]""");

        // The site's own build beside this one: bin/Debug/net10.0 here is bin/Debug/net10.0 there.
        var here = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        var site = Path.Combine(FindRepoRoot(), "OneADay", "bin", here.Parent!.Name, here.Name, "OneADay.dll");
        var start = new ProcessStartInfo(Environment.ProcessPath!.EndsWith("dotnet") ? Environment.ProcessPath : "dotnet")
        {
            ArgumentList = { site, "--contentRoot", _root.FullName, "--urls", "http://127.0.0.1:0" },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        // Nothing of this machine's settings, so no real key or password can be picked up.
        foreach (var name in start.Environment.Keys.Where(k => k.Contains("__") || k.StartsWith("ASPNETCORE_")).ToList())
        {
            start.Environment.Remove(name);
        }
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        start.Environment["Privacy__IpHashKey"] = "a-test-key-that-is-long-enough-0123456789";
        start.Environment["CloudflareLock__Secret"] = "a-test-secret-that-is-long-enough-0123456789";

        var said = new StringBuilder();
        var address = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Heard(string? line)
        {
            lock (said) { said.AppendLine(line); }
            const string Listening = "Now listening on: ";
            if (line?.IndexOf(Listening, StringComparison.Ordinal) is >= 0 and var at)
            {
                address.TrySetResult(line[(at + Listening.Length)..].Trim());
            }
        }

        using var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => Heard(e.Data);
        process.ErrorDataReceived += (_, e) => Heard(e.Data);
        process.Exited += (_, _) => address.TrySetResult(null);
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            var url = await Task.WhenAny(address.Task, Task.Delay(TimeSpan.FromSeconds(60))) == address.Task ? await address.Task : null;
            if (url is null)
            {
                if (process.HasExited) { process.WaitForExit(); }  // so the last of what it said is in
                lock (said) { Assert.Fail($"The site didn't start:\n{said}"); }
            }

            using var http = new HttpClient();
            using var health = await http.GetAsync($"{url}/health");
            Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        }
        finally
        {
            if (!process.HasExited) { process.Kill(entireProcessTree: true); }
            process.WaitForExit();
        }
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "fly.toml")))
        {
            dir = dir.Parent;
        }
        return dir?.FullName ?? throw new InvalidOperationException("No repo folder above the tests.");
    }
}
