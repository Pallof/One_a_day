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
                "/app/App_Data/judged-answers.json", "/app/App_Data/twentyfour-blitz-games.json",
            },
            run.Requested());
        Assert.Equal(
            new[] { "judged-answers.json", "metrics.json", "rotation.json", "stats.json", "twentyfour-blitz-games.json" },
            run.Landed());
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
        Assert.Contains("app.Services.GetRequiredService<BlitzReviewStore>();", startup);
    }

    [Fact]
    public void A_site_with_no_Blitz_games_yet_still_has_a_games_file_to_download()
    {
        using var env = new TestEnvironment();

        _ = new BlitzReviewStore(env, Microsoft.Extensions.Logging.Abstractions.NullLogger<BlitzReviewStore>.Instance);

        Assert.Equal("[]", env.ReadDataFile(BlitzReviewStore.FileName));
    }

    [Fact]
    public void Publish_decisions_dry_run_accepts_valid_decisions_and_rejects_malformed_json()
    {
        var tempRepo = Path.Combine(Path.GetTempPath(), "oad-pub-dec-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(tempRepo, "deploy"));
            Directory.CreateDirectory(Path.Combine(tempRepo, "OneADay", "App_Data"));
            File.WriteAllText(Path.Combine(tempRepo, "fly.toml"), "app = 'stumpty'\n");
            File.Copy(
                Path.Combine(FindRepoRoot(), "deploy", "publish-decisions.sh"),
                Path.Combine(tempRepo, "deploy", "publish-decisions.sh"));

            var decisionsPath = Path.Combine(tempRepo, "OneADay", "App_Data", BlitzDecisionStore.FileName);
            File.WriteAllText(decisionsPath, """
                {
                  "Decisions": { "11111111-1111-4111-8111-111111111111": "Approved" },
                  "ClearedPlayers": [ "22222222-2222-4222-8222-222222222222" ]
                }
                """);

            var (okCode, okOut) = RunScript(tempRepo, "deploy/publish-decisions.sh", "--dry-run");
            Assert.Equal(0, okCode);
            Assert.Contains("Dry run OK", okOut);

            string[] badPayloads =
            [
                """{ "Decisions": { "11111111-1111-4111-8111-111111111111": "Banned" }, "ClearedPlayers": [] }""",
                """{ "Decisions": { "11111111111141118111111111111111": "Approved" }, "ClearedPlayers": [] }""",
                """{ "Decisions": { "{11111111-1111-4111-8111-111111111111}": "Approved" }, "ClearedPlayers": [] }""",
                """{ "Decisions": { "11111111-1111-4111-8111-111111111111\n": "Approved" }, "ClearedPlayers": [] }""",
                """{ "decisions": { "11111111-1111-4111-8111-111111111111": "Approved" } }""",
                """{ "Decisions": { "11111111-1111-4111-8111-111111111111": "Approved", "11111111-1111-4111-8111-111111111111": "Rejected" } }""",
                """{ "Decisions": {}, "ClearedPlayers": [ "not-a-guid" ] }""",
            ];
            foreach (var bad in badPayloads)
            {
                File.WriteAllText(decisionsPath, bad);
                var (badCode, _) = RunScript(tempRepo, "deploy/publish-decisions.sh", "--dry-run");
                Assert.NotEqual(0, badCode);
            }

            // Malformed JSON prints a clean error message (no Python traceback).
            File.WriteAllText(decisionsPath, "{ broken json");
            var (malCode, malOut) = RunScript(tempRepo, "deploy/publish-decisions.sh", "--dry-run");
            Assert.NotEqual(0, malCode);
            Assert.Contains("Invalid JSON", malOut);
            Assert.DoesNotContain("Traceback", malOut);

            // Unknown option fails with usage.
            var (argCode, argOut) = RunScript(tempRepo, "deploy/publish-decisions.sh", "--bogus");
            Assert.NotEqual(0, argCode);
            Assert.Contains("Unknown option", argOut);
        }
        finally
        {
            if (Directory.Exists(tempRepo))
            {
                Directory.Delete(tempRepo, recursive: true);
            }
        }
    }

    [Fact]
    public void Publish_decisions_handles_crlf_banners_eof_cleanup_failure_paths_and_lock_contention()
    {
        var tempRepo = Path.Combine(Path.GetTempPath(), "oad-pub-dec-fly-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(tempRepo, "deploy"));
            Directory.CreateDirectory(Path.Combine(tempRepo, "OneADay", "App_Data"));
            var remoteAppData = Path.Combine(tempRepo, "remote_app_data");
            Directory.CreateDirectory(remoteAppData);
            var fakeBin = Path.Combine(tempRepo, "fake_bin");
            Directory.CreateDirectory(fakeBin);
            var flyLog = Path.Combine(tempRepo, "fly.log");
            var lockPath = Path.Combine(tempRepo, "publish-decisions.lock");

            File.WriteAllText(Path.Combine(tempRepo, "fly.toml"), "app = 'stumpty'\n");
            File.Copy(
                Path.Combine(FindRepoRoot(), "deploy", "publish-decisions.sh"),
                Path.Combine(tempRepo, "deploy", "publish-decisions.sh"));

            var decisionsPath = Path.Combine(tempRepo, "OneADay", "App_Data", BlitzDecisionStore.FileName);
            File.WriteAllText(decisionsPath, """
                {
                  "Decisions": { "11111111-1111-4111-8111-111111111111": "Approved" },
                  "ClearedPlayers": []
                }
                """);

            // Stand-in `fly` that emits realistic CRLF (\r\n) console banners & output and maps
            // /app/App_Data to remoteAppData.
            var fakeFly = Path.Combine(fakeBin, "fly");
            File.WriteAllText(fakeFly,
                "#!/bin/sh\n" +
                "echo \"$*\" >> \"" + flyLog + "\"\n" +
                "if [ \"$1\" = \"ssh\" ] && [ \"$2\" = \"sftp\" ] && [ \"$3\" = \"put\" ]; then\n" +
                "  dst=\"$(echo \"$5\" | sed 's|^/app/App_Data|" + remoteAppData + "|')\"\n" +
                "  cp \"$4\" \"$dst\"\n" +
                "  if [ \"${FAKE_FLY_FAIL_PUT:-0}\" = \"1\" ]; then exit 1; fi\n" +
                "  exit 0\n" +
                "fi\n" +
                "if [ \"$1\" = \"ssh\" ] && [ \"$2\" = \"console\" ] && [ \"$3\" = \"-C\" ]; then\n" +
                "  printf 'Connecting to fdaa:0:1::1... complete\\r\\n'\n" +
                "  cmd=\"$4\"\n" +
                "  if [ \"${FAKE_FLY_SKIP_MV:-0}\" = \"1\" ] && echo \"$cmd\" | grep -q '^mv '; then\n" +
                "    exit 0\n" +
                "  fi\n" +
                "  if [ \"${FAKE_FLY_EMPTY_LIVE_PROBE:-0}\" = \"1\" ] && echo \"$cmd\" | grep -q 'twentyfour-blitz-decisions.json\"'; then\n" +
                "    exit 1\n" +
                "  fi\n" +
                "  mapped=\"$(echo \"$cmd\" | sed 's|/app/App_Data|" + remoteAppData + "|g')\"\n" +
                "  out=$(sh -c \"$mapped\")\n" +
                "  rc=$?\n" +
                "  if [ -n \"$out\" ]; then\n" +
                "    printf '%s\\n' \"$out\" | sed 's|" + remoteAppData + "|/app/App_Data|g' | awk '{ printf \"%s\\r\\n\", $0 }'\n" +
                "  fi\n" +
                "  if [ \"${FAKE_FLY_MV_EXIT1:-0}\" = \"1\" ] && echo \"$cmd\" | grep -q '^mv '; then\n" +
                "    exit 1\n" +
                "  fi\n" +
                "  exit $rc\n" +
                "fi\n" +
                "if [ \"$1\" = \"apps\" ] && [ \"$2\" = \"restart\" ]; then\n" +
                "  exit 0\n" +
                "fi\n" +
                "exit 1\n");
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(fakeFly, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            // Stand-in sha256sum (macOS has shasum -a 256).
            var fakeSha = Path.Combine(fakeBin, "sha256sum");
            File.WriteAllText(fakeSha, "#!/bin/sh\nshasum -a 256 \"$1\"\n");
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(fakeSha, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            var envVars = new Dictionary<string, string>
            {
                ["PATH"] = fakeBin + ":" + Environment.GetEnvironmentVariable("PATH"),
                ["PUBLISH_DECISIONS_LOCK"] = lockPath,
            };

            // 1. Failed sftp put cleans up any partial .tmp and aborts.
            envVars["FAKE_FLY_FAIL_PUT"] = "1";
            var (putCode, putOut) = RunScript(tempRepo, "deploy/publish-decisions.sh", "", envVars);
            Assert.NotEqual(0, putCode);
            Assert.Contains("Upload failed", putOut);
            Assert.Empty(Directory.GetFiles(remoteAppData));
            envVars["FAKE_FLY_FAIL_PUT"] = "0";

            // 2. First-publish io.EOF (mv exits 0 without running) with CRLF output: fails AND cleans up .tmp.
            envVars["FAKE_FLY_SKIP_MV"] = "1";
            var (eofCode, eofOut) = RunScript(tempRepo, "deploy/publish-decisions.sh", "", envVars);
            Assert.NotEqual(0, eofCode);
            Assert.Contains("Swap failed", eofOut);
            Assert.Contains("MISSING_TARGET", eofOut);
            Assert.Empty(Directory.GetFiles(remoteAppData));
            Assert.False(Directory.Exists(lockPath));

            // 3. Lock contention: pre-existing lock refuses immediately.
            Directory.CreateDirectory(lockPath);
            envVars["FAKE_FLY_SKIP_MV"] = "0";
            var (lockCode, lockOut) = RunScript(tempRepo, "deploy/publish-decisions.sh", "", envVars);
            Assert.NotEqual(0, lockCode);
            Assert.Contains("in progress", lockOut);
            Directory.Delete(lockPath);

            // 4. Happy path with CRLF banners + --no-restart: publishes cleanly and skips restart.
            File.WriteAllText(flyLog, "");
            var (noRestartCode, noRestartOut) = RunScript(tempRepo, "deploy/publish-decisions.sh", "--no-restart", envVars);
            Assert.Equal(0, noRestartCode);
            Assert.Contains("Published", noRestartOut);
            Assert.Contains("Skipped restart", noRestartOut);
            Assert.True(File.Exists(Path.Combine(remoteAppData, BlitzDecisionStore.FileName)));
            Assert.DoesNotContain("apps restart", File.ReadAllLines(flyLog));

            // 5. Re-publishing unchanged file when mv silently no-ops still cleans up orphaned .tmp.
            envVars["FAKE_FLY_SKIP_MV"] = "1";
            var (idemCode, _) = RunScript(tempRepo, "deploy/publish-decisions.sh", "--no-restart", envVars);
            Assert.Equal(0, idemCode);
            Assert.Single(Directory.GetFiles(remoteAppData));
            envVars["FAKE_FLY_SKIP_MV"] = "0";

            // 6. Swap runs mv on remote then connection drops (exit 1): confirmed by checksum and restarts.
            File.WriteAllText(flyLog, "");
            envVars["FAKE_FLY_MV_EXIT1"] = "1";
            var (okCode, okOut) = RunScript(tempRepo, "deploy/publish-decisions.sh", "", envVars);
            Assert.Equal(0, okCode);
            Assert.Contains("Published", okOut);
            var logLines = File.ReadAllLines(flyLog);
            Assert.Contains("apps restart", logLines);
            Assert.DoesNotContain(logLines, l => l.Contains("apps restart stumpty"));
            Assert.False(Directory.Exists(lockPath));
            envVars["FAKE_FLY_MV_EXIT1"] = "0";

            // 7. Empty live probe after swap (connection dropped before verify): reports unconfirmed, exits 1.
            envVars["FAKE_FLY_EMPTY_LIVE_PROBE"] = "1";
            var (probeCode, probeOut) = RunScript(tempRepo, "deploy/publish-decisions.sh", "--no-restart", envVars);
            Assert.NotEqual(0, probeCode);
            Assert.Contains("could not be confirmed", probeOut);
        }
        finally
        {
            if (Directory.Exists(tempRepo))
            {
                Directory.Delete(tempRepo, recursive: true);
            }
        }
    }

    private static (int ExitCode, string Output) RunScript(
        string workDir, string script, string arg, Dictionary<string, string>? extraEnv = null)
    {
        var startInfo = new System.Diagnostics.ProcessStartInfo("sh", string.IsNullOrEmpty(arg) ? $"\"{script}\"" : $"\"{script}\" {arg}")
        {
            WorkingDirectory = workDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        if (extraEnv is not null)
        {
            foreach (var (k, v) in extraEnv)
            {
                startInfo.Environment[k] = v;
            }
        }
        using var proc = new System.Diagnostics.Process { StartInfo = startInfo };
        proc.Start();
        var stdOutTask = proc.StandardOutput.ReadToEndAsync();
        var stdErrTask = proc.StandardError.ReadToEndAsync();
        Assert.True(proc.WaitForExit(10_000), "Script timed out.");
        return (proc.ExitCode, stdOutTask.GetAwaiter().GetResult() + stdErrTask.GetAwaiter().GetResult());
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
    public void Fly_defines_a_top_level_HTTP_health_check_on_health_without_service_routing_cutout()
    {
        var lines = File.ReadAllLines(Path.Combine(FindRepoRoot(), "fly.toml"))
            .Select(line => line.Trim())
            .ToList();

        // Top-level [checks.alive] verifies health without pulling this single machine out of
        // Fly's traffic routing during a brief slow spell.
        Assert.DoesNotContain("[[http_service.checks]]", lines);
        var checks = lines
            .SkipWhile(line => line != "[checks.alive]")
            .Skip(1)
            .TakeWhile(line => !line.StartsWith('['));

        Assert.Contains("type = \"http\"", checks);
        Assert.Contains("port = 8080", checks);
        Assert.Contains("path = \"/health\"", checks);
        Assert.Contains("method = \"GET\"", checks);
    }

    private const string Q1 = """{ "Id": "11111111-1111-1111-1111-111111111111", "Date": "2026-10-06", "Question": "Q1?", "Answer": "a1", "ImageFileName": "existing.png" }""";
    private const string Q2 = """{ "Id": "22222222-2222-2222-2222-222222222222", "Date": "2026-10-07", "Question": "Q2?", "Answer": "a2", "ImageFileName": "fresh.png" }""";
    private const string Plain1 = """{ "Id": "11111111-1111-1111-1111-111111111111", "Date": "2026-10-06", "Question": "Q1?", "Answer": "a1" }""";

    private static string Bank(params string[] teasers) => "[\n" + string.Join(",\n", teasers) + "\n]\n";

    [Fact]
    public void Publish_bank_uploads_only_teasers_and_missing_pictures_verifies_sha_and_restarts()
    {
        using var run = new PublishRun(liveBank: Bank(Q1), liveImages: new() { ["existing.png"] = "old-bytes" });
        run.WriteImage("existing.png", "old-bytes");
        run.WriteImage("fresh.png", "new-bytes");
        run.WriteBank(Bank(Q1, Q2));
        // Live-owned files sitting in App_Data must never be uploaded.
        run.WriteExtraAppData("subscribers.json", "[]");
        run.WriteExtraAppData("rotation.json", "{}");

        var exit = run.Start(out var stdout, out var stderr);

        Assert.Equal(0, exit);
        Assert.Equal("", stderr);
        Assert.Contains("Live check OK: the live site has 1 question, and this bank has all of them, with 1 new and 0 changed.", stdout);
        Assert.Contains("Published 2 teasers (1 new picture)", stdout);

        var puts = run.PutCalls();
        Assert.Equal(2, puts.Length);
        Assert.Contains(puts, line => line.StartsWith("OneADay/App_Data/teaser-images/fresh.png -> /app/App_Data/teaser-images/fresh.png.uploading."));
        Assert.Contains(puts, line => line.StartsWith("OneADay/App_Data/teasers.json -> /app/App_Data/teasers.json.uploading."));
        Assert.DoesNotContain(puts, line => line.Contains("existing.png"));
        Assert.DoesNotContain(puts, line => line.Contains("subscribers.json"));
        Assert.DoesNotContain(puts, line => line.Contains("rotation.json"));

        // What's live now: this bank, the new picture, and the old bank kept beside it.
        Assert.Equal(Bank(Q1, Q2), run.Live("teasers.json"));
        Assert.Equal(Bank(Q1), run.Live("teasers.json.prev"));
        Assert.Equal("new-bytes", run.Live("teaser-images/fresh.png"));
        Assert.Contains("apps restart", run.AllCalls());
    }

    [Fact]
    public void Publish_bank_uploads_multiple_new_pictures_even_when_fly_drains_stdin()
    {
        // Real `fly ssh` inherits stdin and can swallow remaining lines of a `while read` loop.
        // The fake fly drains stdin on every ssh call; both pictures must still land on the live disk.
        var q3 = """{ "Id": "33333333-3333-3333-3333-333333333333", "Date": "2026-10-08", "Question": "Q3?", "Answer": "a3", "ImageFileName": "second.png" }""";
        using var run = new PublishRun(liveBank: Bank(Q1), liveImages: new() { ["existing.png"] = "old-bytes" }, drainStdin: true);
        run.WriteImage("existing.png", "old-bytes");
        run.WriteImage("fresh.png", "first-new-bytes");
        run.WriteImage("second.png", "second-new-bytes");
        run.WriteBank(Bank(Q1, Q2, q3));

        var exit = run.Start(out var stdout, out var stderr);

        Assert.Equal(0, exit);
        Assert.Equal("", stderr);
        Assert.Contains("Published 3 teasers (2 new pictures)", stdout);
        Assert.Equal("first-new-bytes", run.Live("teaser-images/fresh.png"));
        Assert.Equal("second-new-bytes", run.Live("teaser-images/second.png"));
        Assert.Empty(run.OrphanUploads());
    }

    [Fact]
    public void Publish_bank_reuploads_a_picture_edited_in_place()
    {
        using var run = new PublishRun(liveBank: Bank(Q1), liveImages: new() { ["existing.png"] = "old-bytes" });
        run.WriteImage("existing.png", "smaller-updated-bytes");
        run.WriteBank(Bank(Q1));

        var exit = run.Start(out var stdout, out var stderr);

        Assert.Equal(0, exit);
        Assert.Equal("", stderr);
        Assert.Contains("Published 1 teaser (1 new picture)", stdout);
        Assert.Equal("smaller-updated-bytes", run.Live("teaser-images/existing.png"));
    }

    [Fact]
    public void Publish_bank_refuses_a_bank_missing_questions_that_are_live()
    {
        // A worktree's made-up bank, or an out-of-date copy: published questions are never removed,
        // so a live one missing here means this isn't the bank to publish.
        using var run = new PublishRun(liveBank: Bank(Q1, Q2), liveImages: new() { ["existing.png"] = "old-bytes", ["fresh.png"] = "new-bytes" });
        run.WriteImage("existing.png", "old-bytes");
        run.WriteBank(Bank(Q1));

        var exit = run.Start(out _, out var stderr);

        Assert.NotEqual(0, exit);
        Assert.Contains("This bank is missing 1 of the 2 questions on the live site", stderr);
        Assert.Contains("2026-10-07  22222222-2222-2222-2222-222222222222", stderr);
        Assert.Empty(run.PutCalls());
        Assert.DoesNotContain("apps restart", run.AllCalls());
        Assert.Equal(Bank(Q1, Q2), run.Live("teasers.json"));
    }

    [Fact]
    public void Publish_bank_refuses_non_array_json_on_the_live_disk()
    {
        using var run = new PublishRun(liveBank: "{}");
        run.WriteBank(Bank(Plain1));

        var exit = run.Start(out _, out var stderr);

        Assert.NotEqual(0, exit);
        Assert.Contains("isn't a JSON array", stderr);
        Assert.Empty(run.PutCalls());
    }

    [Fact]
    public void Publish_bank_counts_changed_questions_as_well_as_new_ones()
    {
        using var run = new PublishRun(liveBank: Bank(Plain1));
        run.WriteBank(Bank(Plain1.Replace("\"a1\"", "\"a1; one\"")));

        var exit = run.Start(out var stdout, out _);

        Assert.Equal(0, exit);
        Assert.Contains("this bank has all of them, with 0 new and 1 changed.", stdout);
    }

    [Fact]
    public void Publish_bank_refuses_when_the_live_bank_cannot_be_read()
    {
        using var run = new PublishRun(liveBank: null);
        run.WriteBank(Bank(Plain1));

        var exit = run.Start(out _, out var stderr);

        Assert.NotEqual(0, exit);
        Assert.Contains("Couldn't read the live bank", stderr);
        Assert.Empty(run.PutCalls());
        Assert.DoesNotContain("apps restart", run.AllCalls());
    }

    [Fact]
    public void Publish_bank_publishes_to_a_disk_with_no_bank_only_when_told_it_is_the_first()
    {
        using var run = new PublishRun(liveBank: null);
        run.WriteBank(Bank(Plain1));

        var exit = run.Start(out var stdout, out _, "--first-publish");

        Assert.Equal(0, exit);
        Assert.Contains("No live bank to check against", stdout);
        Assert.Equal(Bank(Plain1), run.Live("teasers.json"));
    }

    [Fact]
    public void Publish_bank_first_publish_refuses_if_live_bank_exists_despite_sftp_get_failure()
    {
        // A transient `fly ssh sftp get` failure with --first-publish must still verify the live
        // file truly does not exist, rather than overwriting an existing production bank.
        using var run = new PublishRun(liveBank: Bank(Q1, Q2), failSftpGet: true);
        run.WriteBank(Bank(Plain1));

        var exit = run.Start(out _, out var stderr, "--first-publish");

        Assert.NotEqual(0, exit);
        Assert.Contains("Cannot use --first-publish", stderr);
        Assert.Equal(Bank(Q1, Q2), run.Live("teasers.json"));
        Assert.Empty(run.PutCalls());
    }

    [Fact]
    public void Publish_bank_supports_dry_run_without_lock_no_restart_and_rejects_unknown_flags()
    {
        using var run = new PublishRun(liveBank: Bank(Plain1));
        run.WriteBank(Bank(Plain1));
        // Dry run is offline/read-only and must succeed even while another publish holds the lock.
        run.HoldLock(Path.Combine("OneADay", "App_Data", ".publish-bank.lock"));

        Assert.Equal(0, run.Start(out var dryOut, out _, "--dry-run"));
        Assert.Contains("Dry run OK: 1 teaser, 0 referenced pictures", dryOut);
        Assert.Empty(run.AllCalls());

        Assert.NotEqual(0, run.Start(out _, out var badErr, "--bogus"));
        Assert.Contains("Unknown option: --bogus", badErr);
        Assert.Empty(run.AllCalls());

        run.ReleaseLock(Path.Combine("OneADay", "App_Data", ".publish-bank.lock"));
        Assert.Equal(0, run.Start(out var noRestartOut, out _, "--no-restart"));
        Assert.Contains("Restart skipped (--no-restart)", noRestartOut);
        Assert.DoesNotContain("apps restart", run.AllCalls());
    }

    [Fact]
    public void Publish_bank_ignores_extra_fly_console_banner_lines_and_aborts_on_console_failure()
    {
        var updated = Bank(Plain1.Replace("\"a1\"", "\"a1; one\""));
        using (var bannerRun = new PublishRun(liveBank: Bank(Plain1), extraConsoleBanner: true))
        {
            bannerRun.WriteBank(updated);
            var exit = bannerRun.Start(out _, out var stderr);
            Assert.Equal(0, exit);
            Assert.Equal("", stderr);
            Assert.Equal(updated, bannerRun.Live("teasers.json"));
        }

        using (var failRun = new PublishRun(liveBank: Bank(Q1), failConsole: true))
        {
            failRun.WriteImage("existing.png", "old-bytes");
            failRun.WriteBank(Bank(Q1));
            var exit = failRun.Start(out _, out _);
            Assert.NotEqual(0, exit);
            Assert.Empty(failRun.PutCalls());
        }
    }

    [Fact]
    public void Publish_bank_does_not_swap_when_the_live_bank_changed_while_publishing()
    {
        // Another publish landed between the check and the swap: this bank was checked against an
        // old live bank, so swapping it in could remove what the other one added.
        using var run = new PublishRun(liveBank: Bank(Plain1), liveChangesDuringUpload: true);
        run.WriteBank(Bank(Plain1, Q2.Replace(", \"ImageFileName\": \"fresh.png\"", "")));

        var exit = run.Start(out _, out var stderr);

        Assert.NotEqual(0, exit);
        Assert.Contains("The live bank changed while this was publishing", stderr);
        Assert.Equal(PublishRun.OtherPublish, run.Live("teasers.json"));
        Assert.DoesNotContain("apps restart", run.AllCalls());
        Assert.Empty(run.OrphanUploads());
    }

    [Fact]
    public void Publish_bank_preserves_backup_and_skips_swap_when_bank_is_already_live()
    {
        // Case 1: Re-running after an unconfirmed swap (or picture-only update) where LOCAL_SHA == LIVE_SHA.
        // Must preserve teasers.json.prev and skip re-uploading teasers.json, while still restarting.
        var oldBackup = Bank(Plain1.Replace("\"a1\"", "\"older-backup\""));
        using (var alreadyLive = new PublishRun(liveBank: Bank(Q1), liveImages: new() { ["existing.png"] = "old-bytes" }))
        {
            alreadyLive.WriteLive("teasers.json.prev", oldBackup);
            alreadyLive.WriteImage("existing.png", "updated-bytes");
            alreadyLive.WriteBank(Bank(Q1));

            var exit = alreadyLive.Start(out var stdout, out var stderr);

            Assert.Equal(0, exit);
            Assert.Equal("", stderr);
            Assert.Contains("skipping bank swap and preserving teasers.json.prev", stdout);
            Assert.Equal(oldBackup, alreadyLive.Live("teasers.json.prev"));
            Assert.Equal("updated-bytes", alreadyLive.Live("teaser-images/existing.png"));
            Assert.DoesNotContain(alreadyLive.PutCalls(), line => line.Contains("teasers.json"));
            Assert.Contains("apps restart", alreadyLive.AllCalls());
            Assert.Empty(alreadyLive.OrphanUploads());
        }

        // Case 2: Mid-upload race where the exact same bank lands on live before NOW_SHA check.
        // Must skip backup & swap, clean up $REMOTE_BANK_TMP, preserve teasers.json.prev, and restart.
        var updated = Bank(Plain1, Q2.Replace(", \"ImageFileName\": \"fresh.png\"", ""));
        using (var midUploadSame = new PublishRun(liveBank: Bank(Plain1), liveBecomesLocalDuringUpload: true))
        {
            midUploadSame.WriteLive("teasers.json.prev", oldBackup);
            midUploadSame.WriteBank(updated);

            var exit = midUploadSame.Start(out var stdout, out var stderr);

            Assert.Equal(0, exit);
            Assert.Equal("", stderr);
            Assert.Contains("skipping backup and swap", stdout);
            Assert.Equal(oldBackup, midUploadSame.Live("teasers.json.prev"));
            Assert.Equal(updated, midUploadSame.Live("teasers.json"));
            Assert.Contains("apps restart", midUploadSame.AllCalls());
            Assert.Empty(midUploadSame.OrphanUploads());
        }
    }

    [Fact]
    public void Publish_bank_confirms_picture_move_by_checksum_and_aborts_if_mv_was_skipped()
    {
        // Picture mv exits 0 without moving (flyctl io.EOF): must abort BEFORE touching the bank,
        // clean up the temp upload, and never restart.
        using (var skipped = new PublishRun(liveBank: Bank(Q1), liveImages: new() { ["existing.png"] = "old-bytes" }, pictureMvSkipsAndExitsZero: true))
        {
            skipped.WriteImage("existing.png", "old-bytes");
            skipped.WriteImage("fresh.png", "new-bytes");
            skipped.WriteBank(Bank(Q1, Q2));

            var exit = skipped.Start(out _, out var stderr);

            Assert.NotEqual(0, exit);
            Assert.Contains("Picture fresh.png couldn't be confirmed after move", stderr);
            Assert.Equal(Bank(Q1), skipped.Live("teasers.json"));
            Assert.DoesNotContain("apps restart", skipped.AllCalls());
            Assert.Empty(skipped.OrphanUploads());
        }

        // Picture mv runs then exits 1 (dropped connection after mv): checksum confirms it landed.
        using (var exitedOne = new PublishRun(liveBank: Bank(Q1), liveImages: new() { ["existing.png"] = "old-bytes" }, pictureMvRunsThenExitsOne: true))
        {
            exitedOne.WriteImage("existing.png", "old-bytes");
            exitedOne.WriteImage("fresh.png", "new-bytes");
            exitedOne.WriteBank(Bank(Q1, Q2));

            var exit = exitedOne.Start(out _, out var stderr);

            Assert.Equal(0, exit);
            Assert.Equal("", stderr);
            Assert.Equal("new-bytes", exitedOne.Live("teaser-images/fresh.png"));
            Assert.Equal(Bank(Q1, Q2), exitedOne.Live("teasers.json"));
            Assert.Empty(exitedOne.OrphanUploads());
        }
    }

    [Fact]
    public void Publish_bank_cleans_up_partial_temp_file_after_failed_bank_upload()
    {
        using var run = new PublishRun(liveBank: Bank(Plain1), failBankPutLeavingPartial: true);
        run.WriteBank(Bank(Plain1, Q2.Replace(", \"ImageFileName\": \"fresh.png\"", "")));

        var exit = run.Start(out _, out _);

        Assert.NotEqual(0, exit);
        Assert.Equal(Bank(Plain1), run.Live("teasers.json"));
        Assert.DoesNotContain("apps restart", run.AllCalls());
        Assert.Empty(run.OrphanUploads());
    }

    [Fact]
    public void Publish_bank_first_publish_guards_against_mid_upload_bank_silent_noop_and_existing_bank()
    {
        // 1. Live bank already exists and is readable: --first-publish must refuse loudly.
        using (var existing = new PublishRun(liveBank: Bank(Plain1)))
        {
            existing.WriteBank(Bank(Plain1));
            var exit = existing.Start(out _, out var stderr, "--first-publish");
            Assert.NotEqual(0, exit);
            Assert.Contains("Cannot use --first-publish", stderr);
            Assert.Empty(existing.PutCalls());
        }

        // 2. Empty disk at start, but another bank appears on live disk before the swap:
        //    `[ ! -e /app/App_Data/teasers.json ] && mv` must refuse to overwrite it.
        using (var appeared = new PublishRun(liveBank: null, liveChangesDuringUpload: true))
        {
            appeared.WriteBank(Bank(Plain1));
            var exit = appeared.Start(out _, out var stderr, "--first-publish");
            Assert.NotEqual(0, exit);
            Assert.Contains("live bank was not replaced", stderr);
            Assert.Equal(PublishRun.OtherPublish, appeared.Live("teasers.json"));
            Assert.DoesNotContain("apps restart", appeared.AllCalls());
            Assert.Empty(appeared.OrphanUploads());
        }

        // 3. Empty disk and swap exits 0 without running mv: MISSING_TARGET distinguishes confirmed
        //    absence from connection loss, cleans up the temp upload, and does not say "may already be live".
        using (var noop = new PublishRun(liveBank: null, swapSkipsAndExitsZero: true))
        {
            noop.WriteBank(Bank(Plain1));
            var exit = noop.Start(out _, out var stderr, "--first-publish");
            Assert.NotEqual(0, exit);
            Assert.Contains("live bank was not replaced", stderr);
            Assert.DoesNotContain("may already be live", stderr);
            Assert.DoesNotContain("apps restart", noop.AllCalls());
            Assert.Empty(noop.OrphanUploads());
        }
    }

    [Fact]
    public void Publish_bank_aborts_swap_and_cleans_up_when_backup_copy_fails()
    {
        using var run = new PublishRun(liveBank: Bank(Plain1), failBackupCopy: true);
        run.WriteBank(Bank(Plain1, Q2.Replace(", \"ImageFileName\": \"fresh.png\"", "")));

        var exit = run.Start(out _, out var stderr);

        Assert.NotEqual(0, exit);
        Assert.Contains("Backup or swap failed", stderr);
        Assert.Equal(Bank(Plain1), run.Live("teasers.json"));
        Assert.DoesNotContain("apps restart", run.AllCalls());
        Assert.Empty(run.OrphanUploads());
    }

    [Fact]
    public void Publish_bank_succeeds_when_swap_runs_but_fly_exits_one()
    {
        // A dropped SSH connection after remote `mv` already succeeded can exit 1; confirming
        // the live file's SHA-256 proves the swap landed so publish carries on to restart.
        var updated = Bank(Plain1, Q2.Replace(", \"ImageFileName\": \"fresh.png\"", ""));
        using var run = new PublishRun(liveBank: Bank(Plain1), swapRunsThenExitsOne: true);
        run.WriteBank(updated);

        var exit = run.Start(out var stdout, out var stderr);

        Assert.Equal(0, exit);
        Assert.Equal("", stderr);
        Assert.Contains("Published 2 teasers", stdout);
        Assert.Equal(updated, run.Live("teasers.json"));
        Assert.Contains("apps restart", run.AllCalls());
        Assert.Empty(run.OrphanUploads());
    }

    [Fact]
    public void Publish_bank_fails_and_cleans_up_when_fly_exits_zero_without_running_swap()
    {
        // flyctl can exit 0 on a dropped connection (io.EOF) without running the remote command.
        // Confirming the live file's SHA-256 catches the silent no-op instead of reporting success.
        var updated = Bank(Plain1, Q2.Replace(", \"ImageFileName\": \"fresh.png\"", ""));
        using var run = new PublishRun(liveBank: Bank(Plain1), swapSkipsAndExitsZero: true);
        run.WriteBank(updated);

        var exit = run.Start(out _, out var stderr);

        Assert.NotEqual(0, exit);
        Assert.Contains("live bank was not replaced", stderr);
        Assert.Equal(Bank(Plain1), run.Live("teasers.json"));
        Assert.DoesNotContain("apps restart", run.AllCalls());
        Assert.Empty(run.OrphanUploads());
    }

    [Fact]
    public void Publish_bank_reports_unconfirmed_when_post_swap_sha_cannot_be_read()
    {
        var updated = Bank(Plain1, Q2.Replace(", \"ImageFileName\": \"fresh.png\"", ""));
        using var run = new PublishRun(liveBank: Bank(Plain1), failPostSwapSha: true);
        run.WriteBank(updated);

        var exit = run.Start(out _, out var stderr);

        Assert.NotEqual(0, exit);
        Assert.Contains("couldn't be confirmed", stderr);
        Assert.Contains("may already be live", stderr);
        Assert.DoesNotContain("apps restart", run.AllCalls());
    }

    [Fact]
    public void Publish_bank_distinguishes_unreachable_live_bank_on_pre_swap_recheck()
    {
        var updated = Bank(Plain1, Q2.Replace(", \"ImageFileName\": \"fresh.png\"", ""));
        using var run = new PublishRun(liveBank: Bank(Plain1), failPreSwapRecheck: true);
        run.WriteBank(updated);

        var exit = run.Start(out _, out var stderr);

        Assert.NotEqual(0, exit);
        Assert.Contains("Couldn't read the live bank before swapping", stderr);
        Assert.DoesNotContain("changed while this was publishing", stderr);
        Assert.Equal(Bank(Plain1), run.Live("teasers.json"));
        Assert.DoesNotContain("apps restart", run.AllCalls());
        Assert.Empty(run.OrphanUploads());
    }

    [Fact]
    public void Publish_bank_accepts_a_real_bank_saved_by_TeaserStore()
    {
        // Round-trip parity check: serialize real BrainTeaser records through TeaserStore (all 14
        // properties, every Difficulty enum, populated and null optional fields) and confirm
        // publish-bank.sh --dry-run accepts the exact JSON format the app produces.
        using var env = new TestEnvironment();
        env.SeedTeasers(
            new OneADay.Models.BrainTeaser
            {
                Date = new DateOnly(2026, 10, 6),
                Pinned = true,
                Difficulty = OneADay.Models.Difficulty.Easy,
                Tags = ["wordplay", "short"],
                ImageFileName = "sample.png",
                ImageAlt = "A small diagram",
                Question = "Q easy?",
                Answer = "yes; y",
                Hint = "A hint",
                Solution = "Because yes.",
                NotAccepted = "no",
                SuggestedBy = "Alex",
                NoClosenessMeter = true,
            },
            new OneADay.Models.BrainTeaser
            {
                Date = new DateOnly(2026, 10, 7),
                Difficulty = OneADay.Models.Difficulty.Medium,
                Question = "Q medium?",
                Answer = "42",
            },
            new OneADay.Models.BrainTeaser
            {
                Date = new DateOnly(2026, 10, 8),
                Difficulty = OneADay.Models.Difficulty.Hard,
                Question = "Q hard?",
                Answer = "7",
            },
            new OneADay.Models.BrainTeaser
            {
                Date = new DateOnly(2026, 10, 9),
                Difficulty = OneADay.Models.Difficulty.Diabolical,
                Question = "Q diabolical?",
                Answer = "99",
            });
        // Re-save through TeaserStore to exercise its exact JsonSerializerOptions.
        var store = env.NewTeaserStore();
        store.Save(store.GetAll()[0]);
        var realJson = env.ReadDataFile("teasers.json");

        using var run = new PublishRun(liveBank: null);
        run.WriteImage("sample.png", "png-bytes");
        run.WriteBank(realJson);

        var exit = run.Start(out var stdout, out var stderr, "--dry-run");

        Assert.Equal(0, exit);
        Assert.Equal("", stderr);
        Assert.Contains("Dry run OK: 4 teasers, 1 referenced picture", stdout);
    }

    [Theory]
    [InlineData("[]", "non-empty JSON array")]
    [InlineData("[{\"Id\":\"not-a-guid\",\"Date\":\"2026-10-06\",\"Question\":\"Q?\",\"Answer\":\"A\"}]", "invalid Guid")]
    [InlineData("[{\"Id\":\"11111111-1111-1111-1111-111111111111\\n\",\"Date\":\"2026-10-06\",\"Question\":\"Q?\",\"Answer\":\"A\"}]", "invalid Guid")]
    [InlineData("[{\"Id\":\"11111111111111111111111111111111\",\"Date\":\"2026-10-06\",\"Question\":\"Q?\",\"Answer\":\"A\"}]", "invalid Guid")]
    [InlineData("[{\"Id\":\"{11111111-1111-1111-1111-111111111111}\",\"Date\":\"2026-10-06\",\"Question\":\"Q?\",\"Answer\":\"A\"}]", "invalid Guid")]
    [InlineData("[{\"Id\":\"11111111-1111-1111-1111-111111111111\",\"Date\":\"10/06/2026\",\"Question\":\"Q?\",\"Answer\":\"A\"}]", "invalid Date")]
    [InlineData("[{\"Id\":\"11111111-1111-1111-1111-111111111111\",\"Date\":\"20300101\",\"Question\":\"Q?\",\"Answer\":\"A\"}]", "invalid Date")]
    [InlineData("[{\"Id\":\"11111111-1111-1111-1111-111111111111\",\"Date\":\"2026-W41-2\",\"Question\":\"Q?\",\"Answer\":\"A\"}]", "invalid Date")]
    [InlineData("[{\"Id\":\"11111111-1111-1111-1111-111111111111\",\"Date\":\"2026-10-06\",\"Difficulty\":\"Impossible\",\"Question\":\"Q?\",\"Answer\":\"A\"}]", "invalid Difficulty")]
    [InlineData("[{\"Id\":\"11111111-1111-1111-1111-111111111111\",\"Date\":\"2026-10-06\",\"Difficulty\":null,\"Question\":\"Q?\",\"Answer\":\"A\"}]", "invalid Difficulty")]
    [InlineData("[{\"Id\":\"11111111-1111-1111-1111-111111111111\",\"Date\":\"2026-10-06\",\"Difficulty\":\"\",\"Question\":\"Q?\",\"Answer\":\"A\"}]", "invalid Difficulty")]
    [InlineData("[{\"Id\":\"11111111-1111-1111-1111-111111111111\",\"Date\":\"2026-10-06\",\"Difficulty\":4,\"Question\":\"Q?\",\"Answer\":\"A\"}]", "invalid Difficulty")]
    [InlineData("[{\"Id\":\"11111111-1111-1111-1111-111111111111\",\"Date\":\"2026-10-06\",\"Difficulty\":true,\"Question\":\"Q?\",\"Answer\":\"A\"}]", "invalid Difficulty")]
    [InlineData("[{\"Id\":\"11111111-1111-1111-1111-111111111111\",\"Date\":\"2026-10-06\",\"Pinned\":null,\"Question\":\"Q?\",\"Answer\":\"A\"}]", "Pinned must be true or false")]
    [InlineData("[{\"Id\":\"11111111-1111-1111-1111-111111111111\",\"Date\":\"2026-10-06\",\"Tags\":null,\"Question\":\"Q?\",\"Answer\":\"A\"}]", "Tags must be a list of strings")]
    [InlineData("[{\"Id\":\"11111111-1111-1111-1111-111111111111\",\"Date\":\"2026-10-06\",\"Hint\":42,\"Question\":\"Q?\",\"Answer\":\"A\"}]", "Hint must be a string or null")]
    [InlineData("[{\"Id\":\"11111111-1111-1111-1111-111111111111\",\"Date\":\"2026-10-06\",\"NotAccepted\":[\"a\",\"b\"],\"Question\":\"Q?\",\"Answer\":\"A\"}]", "NotAccepted must be a string or null")]
    [InlineData("[{\"Id\":\"11111111-1111-1111-1111-111111111111\",\"Date\":\"2026-10-06\",\"date\":\"bad\",\"Question\":\"Q?\",\"Answer\":\"A\"}]", "duplicate key")]
    [InlineData("[{\"Id\":\"11111111-1111-1111-1111-111111111111\",\"Date\":\"bad\",\"Date\":\"2026-10-06\",\"Question\":\"Q?\",\"Answer\":\"A\"}]", "duplicate key")]
    [InlineData("[{\"Id\":\"11111111-1111-1111-1111-111111111111\",\"Date\":\"2026-10-06\",\"Hint\":NaN,\"Question\":\"Q?\",\"Answer\":\"A\"}]", "Invalid JSON")]
    [InlineData("[{\"Id\":\"11111111-1111-1111-1111-111111111111\",\"Date\":\"2026-10-06\",\"Question\":\"Q1?\",\"Answer\":\"A\"},{\"Id\":\"11111111-1111-1111-1111-111111111111\",\"Date\":\"2026-10-07\",\"Question\":\"Q2?\",\"Answer\":\"A\"}]", "duplicate Id")]
    [InlineData("[{\"Id\":\"11111111-1111-1111-1111-111111111111\",\"Date\":\"2026-10-06\",\"Question\":\"Q?\",\"Answer\":\"A\",\"ImageFileName\":\"-dash.png\"}]", "unsafe ImageFileName")]
    [InlineData("[{\"Id\":\"11111111-1111-1111-1111-111111111111\",\"Date\":\"2026-10-06\",\"Question\":\"Q?\",\"Answer\":\"A\",\"ImageFileName\":\"../escape.png\"}]", "unsafe ImageFileName")]
    [InlineData("[{\"Id\":\"11111111-1111-1111-1111-111111111111\",\"Date\":\"2026-10-06\",\"Question\":\"Q?\",\"Answer\":\"A\",\"ImageFileName\":\" padded.png \"}]", "unsafe ImageFileName")]
    public void Publish_bank_rejects_malformed_teaser_schema_before_touching_Fly(string json, string expectedError)
    {
        using var run = new PublishRun(liveBank: Bank(Plain1));
        run.WriteBank(json);

        var exit = run.Start(out _, out var stderr);

        Assert.NotEqual(0, exit);
        Assert.Contains(expectedError, stderr);
        Assert.Empty(run.AllCalls());
    }

    [Fact]
    public void Publish_bank_refuses_when_a_referenced_picture_is_missing_or_empty()
    {
        using var run = new PublishRun(liveBank: Bank(Plain1));
        run.WriteImage("zero.png", "");
        run.WriteBank(Bank(Plain1.Replace(" }", ", \"ImageFileName\": \"zero.png\" }")));

        var exit = run.Start(out _, out var stderr);

        Assert.NotEqual(0, exit);
        Assert.Contains("missing picture", stderr);
        Assert.Empty(run.AllCalls());
    }

    [Fact]
    public void Publish_bank_refuses_invalid_json_before_touching_Fly()
    {
        using var run = new PublishRun(liveBank: Bank(Plain1));
        run.WriteBank("{ not valid json");

        var exit = run.Start(out _, out var stderr);

        Assert.NotEqual(0, exit);
        Assert.Contains("Invalid JSON", stderr);
        Assert.Empty(run.AllCalls());
    }

    [Fact]
    public void Publish_bank_refuses_when_another_publish_holds_the_lock_outside_git()
    {
        using var run = new PublishRun(liveBank: Bank(Plain1));
        run.WriteBank(Bank(Plain1));
        run.HoldLock(Path.Combine("OneADay", "App_Data", ".publish-bank.lock"));

        var exit = run.Start(out _, out var stderr);

        Assert.NotEqual(0, exit);
        Assert.Contains("Another publish is already running", stderr);
        Assert.Empty(run.AllCalls());
    }

    [Fact]
    public void Publish_bank_refuses_while_a_session_in_another_worktree_is_publishing()
    {
        // Each worktree has an App_Data of its own, so the lock lives in the git folder they share.
        using var run = new PublishRun(liveBank: Bank(Plain1), inWorktree: true);
        run.WriteBank(Bank(Plain1));
        run.HoldLockInMainCheckout();

        var exit = run.Start(out _, out var stderr);

        Assert.NotEqual(0, exit);
        Assert.Contains("Another publish is already running", stderr);
        Assert.Contains(Path.Combine("main", ".git", "publish-bank.lock"), stderr);
        Assert.Empty(run.AllCalls());
    }

    [Fact]
    public void Publish_bank_in_a_worktree_takes_the_shared_lock_and_lets_it_go()
    {
        using var run = new PublishRun(liveBank: Bank(Plain1), inWorktree: true, recordLock: true);
        run.WriteBank(Bank(Plain1.Replace("\"a1\"", "\"a1; one\"")));

        var exit = run.Start(out _, out _);

        Assert.Equal(0, exit);
        Assert.True(run.LockWasHeldDuringUpload, "The shared lock wasn't held while uploading.");
        Assert.False(run.MainCheckoutLockExists, "The shared lock was left behind.");
    }

    [Fact]
    public void Publish_bank_releases_the_shared_lock_on_SIGTERM()
    {
        using var run = new PublishRun(liveBank: Bank(Plain1), inWorktree: true, slowFly: true);
        run.WriteBank(Bank(Plain1));

        var exitCode = run.StartAndTerminateInFlightFly();

        Assert.Equal(143, exitCode);
        Assert.False(run.MainCheckoutLockExists, "SIGTERM left the shared publish lock behind.");
    }

    [Fact]
    public void Publish_bank_aborts_swap_and_cleans_up_on_checksum_mismatch()
    {
        using var run = new PublishRun(liveBank: Bank(Plain1), corruptUpload: true);
        run.WriteBank(Bank(Plain1, Q2.Replace(", \"ImageFileName\": \"fresh.png\"", "")));

        var exit = run.Start(out _, out var stderr);

        Assert.NotEqual(0, exit);
        Assert.Contains("Checksum mismatch", stderr);
        Assert.DoesNotContain(run.AllCalls(), line => line.Contains("mv /app/App_Data/teasers.json.uploading."));
        Assert.DoesNotContain("apps restart", run.AllCalls());
        Assert.Equal(Bank(Plain1), run.Live("teasers.json"));
        Assert.Empty(run.OrphanUploads());
    }

    [Fact]
    public void Publish_bank_aborts_and_cleans_up_on_picture_checksum_mismatch()
    {
        using var run = new PublishRun(liveBank: Bank(Q1), liveImages: new() { ["existing.png"] = "old-bytes" }, corruptImageUpload: true);
        run.WriteImage("existing.png", "old-bytes");
        run.WriteImage("fresh.png", "new-bytes");
        run.WriteBank(Bank(Q1, Q2));

        var exit = run.Start(out _, out var stderr);

        Assert.NotEqual(0, exit);
        Assert.Contains("Checksum mismatch after uploading picture fresh.png", stderr);
        Assert.Equal(Bank(Q1), run.Live("teasers.json"));
        Assert.Empty(run.OrphanUploads());
    }

    /// <summary>
    /// Runs deploy/publish-bank.sh in an isolated scratch folder with a stand-in `fly` that acts on
    /// a folder standing in for the live disk (`/app/App_Data`), so nothing touches the network,
    /// the live site, or this machine's App_Data.
    /// </summary>
    private sealed class PublishRun : IDisposable
    {
        /// <summary>What a publish from elsewhere leaves on the live disk mid-run.</summary>
        public const string OtherPublish = "[{\"Id\": \"from-another-publish\"}]\n";

        private readonly string _root = Path.Combine(Path.GetTempPath(), "oneaday-tests", Guid.NewGuid().ToString("N"));
        private readonly string _folder;
        private string Bin => Path.Combine(_root, "fakebin");
        private string LiveDir => Path.Combine(_root, "live");
        private string Log => Path.Combine(_root, "fly-calls.log");
        private string PutLog => Path.Combine(_root, "fly-puts.log");
        private string LockSeen => Path.Combine(_root, "lock-seen");
        private string FlyStarted => Path.Combine(_root, "fly-started");
        private string MainLock => Path.Combine(_root, "main", ".git", "publish-bank.lock");
        private string AppData => Path.Combine(_folder, "OneADay", "App_Data");
        private string ImagesDir => Path.Combine(AppData, "teaser-images");

        public PublishRun(string? liveBank, Dictionary<string, string>? liveImages = null, bool corruptUpload = false,
                          bool corruptImageUpload = false, bool liveChangesDuringUpload = false, bool liveBecomesLocalDuringUpload = false,
                          bool inWorktree = false, bool recordLock = false, bool extraConsoleBanner = false, bool failConsole = false,
                          bool failSftpGet = false, bool failBackupCopy = false, bool failBankPutLeavingPartial = false,
                          bool drainStdin = false, bool slowFly = false, bool swapRunsThenExitsOne = false,
                          bool swapSkipsAndExitsZero = false, bool pictureMvSkipsAndExitsZero = false,
                          bool pictureMvRunsThenExitsOne = false, bool failPostSwapSha = false, bool failPreSwapRecheck = false)
        {
            Directory.CreateDirectory(Bin);
            Directory.CreateDirectory(Path.Combine(LiveDir, "teaser-images"));
            if (liveBank is not null)
            {
                File.WriteAllText(Path.Combine(LiveDir, "teasers.json"), liveBank);
            }
            foreach (var (image, content) in liveImages ?? [])
            {
                File.WriteAllText(Path.Combine(LiveDir, "teaser-images", image), content);
            }

            if (inWorktree)
            {
                // A checkout with a commit, and a worktree of it, as the app's sessions have.
                var main = Path.Combine(_root, "main");
                Directory.CreateDirectory(main);
                Git(main, "init", "-q");
                File.WriteAllText(Path.Combine(main, "README.md"), "scratch\n");
                Git(main, "add", "README.md");
                Git(main, "-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c", "commit.gpgsign=false", "commit", "-q", "-m", "scratch");
                _folder = Path.Combine(_root, "wt");
                Git(main, "worktree", "add", "-q", _folder);
            }
            else
            {
                _folder = Path.Combine(_root, "repo");
            }

            Directory.CreateDirectory(Path.Combine(_folder, "deploy"));
            Directory.CreateDirectory(ImagesDir);
            File.WriteAllText(Path.Combine(_folder, "fly.toml"), "app = \"stumpty\"\n");
            File.Copy(Path.Combine(FindRepoRoot(), "deploy", "publish-bank.sh"),
                      Path.Combine(_folder, "deploy", "publish-bank.sh"));

            // fly: every call logged; sftp enforces no-overwrite like real flyctl; console maps /app/App_Data.
            var flyScript =
                "#!/bin/sh\n" +
                $"echo \"$*\" >> '{Log}'\n" +
                (drainStdin ? "cat >/dev/null\n" : "") +
                (slowFly ? $"touch '{FlyStarted}'\nexec sleep 10\n" : "") +
                $"live='{LiveDir}'\n" +
                "map() { printf '%s' \"$1\" | sed \"s#/app/App_Data#$live#g\"; }\n" +
                "if [ \"$1 $2 $3\" = \"ssh sftp put\" ]; then\n" +
                $"  echo \"$4 -> $5\" >> '{PutLog}'\n" +
                (recordLock ? $"  [ -d '{MainLock}' ] && touch '{LockSeen}'\n" : "") +
                "  dst=$(map \"$5\")\n" +
                "  [ ! -e \"$dst\" ] || { echo \"Error: file exists\" >&2; exit 1; }\n" +
                "  case \"$5\" in\n" +
                "    */teasers.json.uploading.*)\n" +
                (failBankPutLeavingPartial ? "      printf 'partial' > \"$dst\"\n      echo \"Error: connection reset\" >&2\n      exit 1\n" : "") +
                (corruptUpload ? "      printf 'corrupted' > \"$dst\"\n" : "      cp \"$4\" \"$dst\"\n") +
                (liveChangesDuringUpload ? $"      printf '%s\\n' '{OtherPublish.TrimEnd()}' > \"$live/teasers.json\"\n" : "") +
                (liveBecomesLocalDuringUpload ? "      cp \"$4\" \"$live/teasers.json\"\n" : "") +
                "      ;;\n" +
                "    */teaser-images/*.uploading.*)\n" +
                (corruptImageUpload ? "      printf 'corrupted-img' > \"$dst\"\n" : "      cp \"$4\" \"$dst\"\n") +
                "      ;;\n" +
                "    *) cp \"$4\" \"$dst\" ;;\n" +
                "  esac\n" +
                "  exit 0\n" +
                "fi\n" +
                "if [ \"$1 $2 $3\" = \"ssh sftp get\" ]; then\n" +
                (failSftpGet ? "  echo \"Error: transient wireguard timeout\" >&2; exit 1\n" : "") +
                "  src=$(map \"$4\")\n" +
                "  [ -f \"$src\" ] || { echo \"Error: file does not exist\" >&2; exit 1; }\n" +
                "  [ ! -e \"$5\" ] || { echo \"Error: local file exists\" >&2; exit 1; }\n" +
                "  cp \"$src\" \"$5\"\n" +
                "  exit 0\n" +
                "fi\n" +
                "if [ \"$1 $2 $3\" = \"ssh console -C\" ]; then\n" +
                (failConsole ? "  echo \"Error: ssh failed\" >&2; exit 1\n" : "") +
                (failPreSwapRecheck ? "  if [ \"$4\" = \"sh -c 'sha256sum /app/App_Data/teasers.json'\" ]; then echo \"Error: ssh timeout\" >&2; exit 1; fi\n" : "") +
                (failPostSwapSha ? "  case \"$4\" in *'MISSING_TARGET'*) [ -f \"$live/.swapped\" ] && { echo \"Error: ssh timeout\" >&2; exit 1; } ;; esac\n" : "") +
                (swapSkipsAndExitsZero ? "  case \"$4\" in *'mv /app/App_Data/teasers.json.uploading.'*) exit 0 ;; esac\n" : "") +
                (pictureMvSkipsAndExitsZero ? "  case \"$4\" in *'mv /app/App_Data/teaser-images/'*) exit 0 ;; esac\n" : "") +
                (extraConsoleBanner ? "  echo 'Update available 0.3.99 -> 0.3.100'\n" : "") +
                "  out=$(mktemp)\n" +
                "  set +e\n" +
                "  sh -c \"$(map \"$4\")\" > \"$out\"\n" +
                "  rc=$?\n" +
                "  sed \"s#$live#/app/App_Data#g\" \"$out\"\n" +
                "  rm -f \"$out\"\n" +
                (failPostSwapSha ? "  case \"$4\" in *'mv /app/App_Data/teasers.json.uploading.'*) touch \"$live/.swapped\" ;; esac\n" : "") +
                (swapRunsThenExitsOne ? "  case \"$4\" in *'mv /app/App_Data/teasers.json.uploading.'*) exit 1 ;; esac\n" : "") +
                (pictureMvRunsThenExitsOne ? "  case \"$4\" in *'mv /app/App_Data/teaser-images/'*) exit 1 ;; esac\n" : "") +
                "  exit $rc\n" +
                "fi\n" +
                "exit 0\n";
            WriteTool("fly", flyScript);
            // The live disk is Linux, which has sha256sum; this machine may not.
            WriteTool("sha256sum",
                "#!/bin/sh\n" +
                "python3 -c 'import hashlib,sys\nfor p in sys.argv[1:]:\n  print(hashlib.sha256(open(p,\"rb\").read()).hexdigest() + \"  \" + p)' \"$@\"\n");
            if (failBackupCopy)
            {
                // Only the backup copy fails, as on a full disk; the rest of the remote command still runs.
                WriteTool("cp",
                    "#!/bin/sh\n" +
                    "for last in \"$@\"; do :; done\n" +
                    "case \"$last\" in *teasers.json.prev) echo \"cp: No space left on device\" >&2; exit 1 ;; esac\n" +
                    "exec /bin/cp \"$@\"\n");
            }
        }

        public int StartAndTerminateInFlightFly()
        {
            // Run `/bin/sh deploy/publish-bank.sh` as leader of its own process group so `kill -TERM -pgid`
            // delivers SIGTERM to both the shell and the foreground `fly` child, matching real Ctrl-C/TERM.
            var start = new System.Diagnostics.ProcessStartInfo("python3")
            {
                WorkingDirectory = _folder,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
            };
            start.ArgumentList.Add("-c");
            start.ArgumentList.Add("import os,sys; os.setsid(); os.execvp(sys.argv[1], sys.argv[1:])");
            start.ArgumentList.Add("/bin/sh");
            start.ArgumentList.Add("deploy/publish-bank.sh");
            start.Environment["PATH"] = $"{Bin}:/usr/bin:/bin:/usr/local/bin:/opt/homebrew/bin";
            start.Environment.Remove("PUBLISH_BANK_LOCK");

            using var process = System.Diagnostics.Process.Start(start)!;
            try
            {
                var outRead = process.StandardOutput.ReadToEndAsync();
                var errRead = process.StandardError.ReadToEndAsync();

                var deadline = DateTime.UtcNow.AddSeconds(5);
                while (!File.Exists(FlyStarted) && DateTime.UtcNow < deadline)
                {
                    Thread.Sleep(20);
                }
                Assert.True(File.Exists(FlyStarted), "Expected fly to start before sending SIGTERM.");
                Assert.True(Directory.Exists(MainLock), "Expected the shared lock to be held while fly is running.");

                // Deliver SIGTERM via os.killpg so option parsing works identically on macOS and Linux procps-ng.
                var killer = new System.Diagnostics.ProcessStartInfo("python3");
                killer.ArgumentList.Add("-c");
                killer.ArgumentList.Add("import os, signal, sys; os.killpg(int(sys.argv[1]), signal.SIGTERM)");
                killer.ArgumentList.Add(process.Id.ToString());
                using var kill = System.Diagnostics.Process.Start(killer)!;
                Assert.True(kill.WaitForExit(5_000), "os.killpg helper did not exit.");
                Assert.Equal(0, kill.ExitCode);

                Assert.True(process.WaitForExit(5_000), "publish-bank.sh did not exit promptly after process-group SIGTERM.");
                _ = outRead.Result;
                _ = errRead.Result;
                return process.ExitCode;
            }
            finally
            {
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill(entireProcessTree: true);
                        process.WaitForExit(2_000);
                    }
                }
                catch
                {
                }
            }
        }

        public void ReleaseLock(string relative) => Directory.Delete(Path.Combine(_folder, relative));

        public string[] OrphanUploads() => Directory
            .EnumerateFiles(LiveDir, "*.uploading.*", SearchOption.AllDirectories)
            .ToArray();

        private void WriteTool(string name, string script)
        {
            var path = Path.Combine(Bin, name);
            File.WriteAllText(path, script);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        private static void Git(string where, params string[] args)
        {
            var start = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = where, RedirectStandardError = true, RedirectStandardOutput = true };
            foreach (var arg in args)
            {
                start.ArgumentList.Add(arg);
            }
            using var git = System.Diagnostics.Process.Start(start)!;
            var errors = git.StandardError.ReadToEnd();
            git.StandardOutput.ReadToEnd();
            git.WaitForExit();
            Assert.True(git.ExitCode == 0, $"git {string.Join(' ', args)}: {errors}");
        }

        public void WriteBank(string json) => File.WriteAllText(Path.Combine(AppData, "teasers.json"), json);

        public void WriteImage(string name, string content) => File.WriteAllText(Path.Combine(ImagesDir, name), content);

        public void WriteExtraAppData(string name, string content) => File.WriteAllText(Path.Combine(AppData, name), content);

        /// <summary>A lock held by another publish, at a path in the folder the script runs in.</summary>
        public void HoldLock(string relative) => Directory.CreateDirectory(Path.Combine(_folder, relative));

        /// <summary>A lock held by a publish from the main checkout, in the git folder it shares with the worktree.</summary>
        public void HoldLockInMainCheckout() => Directory.CreateDirectory(MainLock);

        public bool LockWasHeldDuringUpload => File.Exists(LockSeen);

        public bool MainCheckoutLockExists => Directory.Exists(MainLock);

        /// <summary>A file on the stand-in live disk, relative to `/app/App_Data`.</summary>
        public string Live(string relative) => File.ReadAllText(Path.Combine(LiveDir, relative));

        public void WriteLive(string relative, string content) => File.WriteAllText(Path.Combine(LiveDir, relative), content);

        public int Start(out string stdout, out string stderr, string args = "")
        {
            var start = new System.Diagnostics.ProcessStartInfo("/bin/sh", $"deploy/publish-bank.sh {args}".Trim())
            {
                WorkingDirectory = _folder,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
            };
            start.Environment["PATH"] = $"{Bin}:/usr/bin:/bin:/usr/local/bin:/opt/homebrew/bin";
            start.Environment.Remove("PUBLISH_BANK_LOCK");
            using var process = System.Diagnostics.Process.Start(start)!;
            var errorRead = process.StandardError.ReadToEndAsync();
            stdout = process.StandardOutput.ReadToEnd();
            stderr = errorRead.Result;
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
