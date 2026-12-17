using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// What <c>fly deploy</c> uploads. Everything not listed in .dockerignore goes to Fly's builder,
/// so a private file missing from that list leaves the author's machine on every deploy.
/// </summary>
public class DeployFilesTests
{
    [Theory]
    [InlineData("OneADay/App_Data/")]                  // the bank, subscribers and keys
    [InlineData("OneADay/BrainTeaserQuestions.txt")]   // the early draft, answers included
    public void The_deploy_upload_leaves_out_every_private_file(string path)
    {
        // Found missing in the security review of 2026-09-28: the draft was gitignored but
        // not dockerignored, so it went to Fly's builder with every deploy.
        var excluded = File.ReadAllLines(Path.Combine(FindRepoRoot(), ".dockerignore"))
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'));

        Assert.Contains(path, excluded);
    }

    [Fact]
    public void The_build_restores_only_once_the_razor_files_are_in()
    {
        // The SDK decides whether to fetch Blazor's own script by looking for .razor files at
        // restore time. The first deploy restored from the .csproj alone, so the live site had
        // no blazor.web.js and none of its buttons worked.
        var lines = File.ReadAllLines(Path.Combine(FindRepoRoot(), "Dockerfile"))
            .Select(line => line.Trim())
            .ToList();

        var sourceCopied = lines.IndexOf("COPY OneADay/ OneADay/");
        var firstDotnet = lines.FindIndex(line => line.StartsWith("RUN dotnet "));

        Assert.True(sourceCopied >= 0, "The Dockerfile no longer copies the OneADay folder.");
        Assert.True(firstDotnet > sourceCopied,
            $"Line {firstDotnet + 1} runs dotnet before the source is copied in on line {sourceCopied + 1}.");
    }

    [Fact]
    public void The_disk_keeps_a_month_of_snapshots()
    {
        // The daily snapshots are the backup (PRD 11, requirement 8). Fly's default of 5 days is
        // gone before damage noticed at a Monday summary can be undone.
        var mounts = File.ReadAllLines(Path.Combine(FindRepoRoot(), "fly.toml"))
            .Select(line => line.Trim())
            .SkipWhile(line => line != "[[mounts]]")
            .Skip(1)
            .TakeWhile(line => !line.StartsWith('['));

        Assert.Contains("snapshot_retention = 30", mounts);
    }

    [Fact]
    public void The_live_data_download_fetches_exactly_its_allowlist()
    {
        // This machine holds the real Gmail password, so a real subscriber list here could mail
        // real people; keys/ decrypts every visitor's stored note. Neither may ever come down
        // (PRD 16). Runs the real script against a stand-in `fly` that records what it was asked
        // for. The first version only read the FILES= line, so an extra copy line elsewhere in
        // the script passed (code review, 2026-10-07).
        using var run = new DownloadRun(siteRunningHere: false);

        var exit = run.Start(out _);

        Assert.Equal(0, exit);
        Assert.Equal(
            new[]
            {
                "/app/App_Data/metrics.json", "/app/App_Data/stats.json", "/app/App_Data/rotation.json",
                "/app/App_Data/judged-answers.json",
            },
            run.Requested());
        Assert.Equal(new[] { "judged-answers.json", "metrics.json", "rotation.json", "stats.json" }, run.Landed());
    }

    [Fact]
    public void A_site_where_Jev_has_judged_nothing_yet_still_has_a_verdicts_file_to_download()
    {
        // One missing file stops the whole download (set -e), and until Jev's first verdict the
        // live site had none.
        using var env = new TestEnvironment();

        _ = new JudgedAnswerStore(env);

        Assert.Equal("[]", env.ReadDataFile(JudgedAnswerStore.FileName));
    }

    [Fact]
    public void The_verdicts_file_is_written_at_startup_not_on_the_first_visit()
    {
        // Made on first use, a download run right after a deploy, before any visitor, found no
        // file and stopped (PR 74 review). Startup creates the store, which writes it.
        var program = File.ReadAllText(Path.Combine(FindRepoRoot(), "OneADay", "Program.cs"));
        var startup = program[program.IndexOf("var app = builder.Build();", StringComparison.Ordinal)..];

        Assert.Contains("app.Services.GetRequiredService<JudgedAnswerStore>();", startup);
    }

    [Fact]
    public void The_live_data_download_refuses_while_the_site_runs_here()
    {
        // The running site holds stats and rotation in memory; its next save would write those
        // old copies straight back over the download.
        using var run = new DownloadRun(siteRunningHere: true);

        var exit = run.Start(out var error);

        Assert.NotEqual(0, exit);
        Assert.Contains("Stop the site", error);
        Assert.Empty(run.Requested());
        Assert.Empty(run.Landed());
    }

    /// <summary>
    /// The download script run in a scratch copy of the repo's layout, with `fly` and `pgrep`
    /// replaced, so nothing touches the network, the live site or this machine's App_Data.
    /// </summary>
    private sealed class DownloadRun : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "oneaday-tests", Guid.NewGuid().ToString("N"));
        private string Bin => Path.Combine(_root, "fakebin");
        private string Log => Path.Combine(_root, "fly-requests.log");
        private string AppData => Path.Combine(_root, "OneADay", "App_Data");

        public DownloadRun(bool siteRunningHere)
        {
            Directory.CreateDirectory(Path.Combine(_root, "deploy"));
            Directory.CreateDirectory(AppData);
            Directory.CreateDirectory(Bin);
            File.WriteAllText(Path.Combine(_root, "fly.toml"), "");
            File.Copy(Path.Combine(FindRepoRoot(), "deploy", "pull-live-data.sh"),
                      Path.Combine(_root, "deploy", "pull-live-data.sh"));

            // `fly ssh sftp get REMOTE LOCAL`: note what was asked for, and hand back a file.
            Script("fly", $"echo \"$4\" >> '{Log}'\necho live > \"$5\"\n");
            Script("pgrep", siteRunningHere ? "exit 0\n" : "exit 1\n");
        }

        private void Script(string name, string body)
        {
            var path = Path.Combine(Bin, name);
            File.WriteAllText(path, "#!/bin/sh\n" + body);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        public int Start(out string error)
        {
            var start = new System.Diagnostics.ProcessStartInfo("/bin/sh", "deploy/pull-live-data.sh")
            {
                WorkingDirectory = _root,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
            };
            start.Environment["PATH"] = $"{Bin}:/usr/bin:/bin";
            using var process = System.Diagnostics.Process.Start(start)!;
            error = process.StandardError.ReadToEnd();
            process.StandardOutput.ReadToEnd();
            Assert.True(process.WaitForExit(10_000), "The download script didn't finish.");
            return process.ExitCode;
        }

        public string[] Requested() => File.Exists(Log) ? File.ReadAllLines(Log) : [];

        public string[] Landed() => Directory.GetFiles(AppData).Select(Path.GetFileName).Order().ToArray()!;

        public void Dispose() => Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void Fly_defines_an_HTTP_health_check_on_health()
    {
        var checks = File.ReadAllLines(Path.Combine(FindRepoRoot(), "fly.toml"))
            .Select(line => line.Trim())
            .SkipWhile(line => line != "[[http_service.checks]]")
            .Skip(1)
            .TakeWhile(line => !line.StartsWith('['));

        Assert.Contains("path = \"/health\"", checks);
        Assert.Contains("method = \"GET\"", checks);
    }

    [Fact]
    public void Publish_bank_uploads_only_teasers_and_missing_pictures_verifies_sha_and_restarts()
    {
        using var run = new PublishRun(remoteImages: ["existing.png"]);
        run.WriteImage("existing.png", "old-bytes");
        run.WriteImage("fresh.png", "new-bytes");
        run.WriteBank("""
            [
              { "Id": "11111111-1111-1111-1111-111111111111", "Date": "2026-10-06", "Question": "Q1?", "Answer": "a1", "ImageFileName": "existing.png" },
              { "Id": "22222222-2222-2222-2222-222222222222", "Date": "2026-10-07", "Question": "Q2?", "Answer": "a2", "ImageFileName": "fresh.png" }
            ]
            """);
        // Live-owned files sitting in App_Data must never be uploaded.
        run.WriteExtraAppData("subscribers.json", "[]");
        run.WriteExtraAppData("rotation.json", "{}");

        var exit = run.Start(out var stdout, out var stderr);

        Assert.Equal(0, exit);
        Assert.Equal("", stderr);
        Assert.Contains("Published 2 teasers (1 new pictures)", stdout);

        var puts = run.PutCalls();
        Assert.Equal(2, puts.Length);
        Assert.Contains(puts, line => line.StartsWith("OneADay/App_Data/teaser-images/fresh.png -> /app/App_Data/teaser-images/fresh.png.uploading."));
        Assert.Contains(puts, line => line.StartsWith("OneADay/App_Data/teasers.json -> /app/App_Data/teasers.json.uploading."));
        Assert.DoesNotContain(puts, line => line.Contains("existing.png"));
        Assert.DoesNotContain(puts, line => line.Contains("subscribers.json"));
        Assert.DoesNotContain(puts, line => line.Contains("rotation.json"));

        var calls = run.AllCalls();
        Assert.Contains(calls, line => line.Contains("mv /app/App_Data/teasers.json.uploading.") && line.Contains("/app/App_Data/teasers.json"));
        Assert.Contains("apps restart", calls);
    }

    [Fact]
    public void Publish_bank_refuses_when_a_referenced_picture_is_missing()
    {
        using var run = new PublishRun();
        run.WriteBank("""
            [
              { "Id": "11111111-1111-1111-1111-111111111111", "Date": "2026-10-06", "Question": "Q1?", "Answer": "a1", "ImageFileName": "missing.png" }
            ]
            """);

        var exit = run.Start(out _, out var stderr);

        Assert.NotEqual(0, exit);
        Assert.Contains("missing picture", stderr);
        Assert.Empty(run.AllCalls());
    }

    [Fact]
    public void Publish_bank_refuses_invalid_json_before_touching_Fly()
    {
        using var run = new PublishRun();
        run.WriteBank("{ not valid json");

        var exit = run.Start(out _, out var stderr);

        Assert.NotEqual(0, exit);
        Assert.Contains("Invalid JSON", stderr);
        Assert.Empty(run.AllCalls());
    }

    [Fact]
    public void Publish_bank_refuses_when_another_publish_holds_the_lock()
    {
        using var run = new PublishRun();
        run.WriteBank("""
            [
              { "Id": "11111111-1111-1111-1111-111111111111", "Date": "2026-10-06", "Question": "Q1?", "Answer": "a1" }
            ]
            """);
        run.CreateExistingLock();

        var exit = run.Start(out _, out var stderr);

        Assert.NotEqual(0, exit);
        Assert.Contains("Another publish is already running", stderr);
        Assert.Empty(run.AllCalls());
    }

    [Fact]
    public void Publish_bank_aborts_swap_on_checksum_mismatch()
    {
        using var run = new PublishRun(wrongRemoteSha: true);
        run.WriteBank("""
            [
              { "Id": "11111111-1111-1111-1111-111111111111", "Date": "2026-10-06", "Question": "Q1?", "Answer": "a1" }
            ]
            """);

        var exit = run.Start(out _, out var stderr);

        Assert.NotEqual(0, exit);
        Assert.Contains("Checksum mismatch", stderr);
        Assert.DoesNotContain(run.AllCalls(), line => line.Contains("mv /app/App_Data/teasers.json.uploading."));
        Assert.DoesNotContain("apps restart", run.AllCalls());
    }

    /// <summary>
    /// Runs deploy/publish-bank.sh in an isolated scratch repo with a stand-in `fly` binary
    /// so nothing touches the network, the live site, or this machine's App_Data.
    /// </summary>
    private sealed class PublishRun : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "oneaday-tests", Guid.NewGuid().ToString("N"));
        private string Bin => Path.Combine(_root, "fakebin");
        private string Log => Path.Combine(_root, "fly-calls.log");
        private string PutLog => Path.Combine(_root, "fly-puts.log");
        private string AppData => Path.Combine(_root, "OneADay", "App_Data");
        private string ImagesDir => Path.Combine(AppData, "teaser-images");

        public PublishRun(string[]? remoteImages = null, bool wrongRemoteSha = false)
        {
            Directory.CreateDirectory(Path.Combine(_root, "deploy"));
            Directory.CreateDirectory(ImagesDir);
            Directory.CreateDirectory(Bin);
            File.WriteAllText(Path.Combine(_root, "fly.toml"), "app = \"stumpty\"\n");
            File.Copy(Path.Combine(FindRepoRoot(), "deploy", "publish-bank.sh"),
                      Path.Combine(_root, "deploy", "publish-bank.sh"));

            var remoteList = string.Join("\n", remoteImages ?? []);
            var shaLine = wrongRemoteSha
                ? "echo '0000000000000000000000000000000000000000000000000000000000000000  /app/App_Data/teasers.json'"
                : $"python3 -c 'import hashlib,sys; print(hashlib.sha256(open(sys.argv[1],\"rb\").read()).hexdigest() + \"  remote\")' '{Path.Combine(AppData, "teasers.json")}'";

            var flyScript =
                "#!/bin/sh\n" +
                $"echo \"$*\" >> '{Log}'\n" +
                "if [ \"$1\" = \"ssh\" ] && [ \"$2\" = \"sftp\" ] && [ \"$3\" = \"put\" ]; then\n" +
                $"  echo \"$4 -> $5\" >> '{PutLog}'\n" +
                "  exit 0\n" +
                "fi\n" +
                "if [ \"$1\" = \"ssh\" ] && [ \"$2\" = \"console\" ]; then\n" +
                "  case \"$*\" in\n" +
                "    *\"ls -1 /app/App_Data/teaser-images\"*)\n" +
                $"      printf '%s\\n' '{remoteList}'\n" +
                "      ;;\n" +
                "    *\"sha256sum\"*)\n" +
                $"      {shaLine}\n" +
                "      ;;\n" +
                "  esac\n" +
                "  exit 0\n" +
                "fi\n" +
                "exit 0\n";

            var flyPath = Path.Combine(Bin, "fly");
            File.WriteAllText(flyPath, flyScript);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(flyPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        public void WriteBank(string json) => File.WriteAllText(Path.Combine(AppData, "teasers.json"), json);

        public void WriteImage(string name, string content) => File.WriteAllText(Path.Combine(ImagesDir, name), content);

        public void WriteExtraAppData(string name, string content) => File.WriteAllText(Path.Combine(AppData, name), content);

        public void CreateExistingLock() => Directory.CreateDirectory(Path.Combine(AppData, ".publish-bank.lock"));

        public int Start(out string stdout, out string stderr, string args = "")
        {
            var start = new System.Diagnostics.ProcessStartInfo("/bin/sh", $"deploy/publish-bank.sh {args}".Trim())
            {
                WorkingDirectory = _root,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
            };
            start.Environment["PATH"] = $"{Bin}:/usr/bin:/bin:/usr/local/bin:/opt/homebrew/bin";
            using var process = System.Diagnostics.Process.Start(start)!;
            stderr = process.StandardError.ReadToEnd();
            stdout = process.StandardOutput.ReadToEnd();
            Assert.True(process.WaitForExit(15_000), "publish-bank.sh didn't finish.");
            return process.ExitCode;
        }

        public string[] AllCalls() => File.Exists(Log) ? File.ReadAllLines(Log) : [];

        public string[] PutCalls() => File.Exists(PutLog) ? File.ReadAllLines(PutLog) : [];

        public void Dispose() => Directory.Delete(_root, recursive: true);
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
