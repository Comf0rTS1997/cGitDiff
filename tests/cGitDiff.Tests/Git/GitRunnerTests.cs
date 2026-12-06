using System.Diagnostics;
using System.Text;

namespace cGitDiff.Tests.Git;

public sealed class GitRunnerTests : IDisposable
{
    private const string HelloBlobId = "ce013625030ba8dba906f756967f9e9ca394464a";
    private const string SleepAlias = "alias.slow=!sleep 30";
    private static readonly TimeSpan PromptKill = TimeSpan.FromSeconds(10);

    private readonly GitTestContext context = GitTestContext.Shared;
    private readonly TempRepo repo = TempRepo.Init();

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task Stream_of_a_nul_delimited_log_yields_one_record_per_commit()
    {
        repo.ImportGeneratedHistory(3000);
        int expected = int.Parse(repo.Git("rev-list", "--count", "--all"));
        GitRequest request = repo.ReadRequestFor("log", "-z", "--format=%H%x1f%an%x1f%s", "--all") with { Delimiter = GitDelimiter.Nul };

        int count = 0;
        await foreach (GitRecord record in context.Clients.Unscoped.StreamAsync(request, CancellationToken.None))
        {
            int fieldCount = 0;

            foreach (ReadOnlySpan<byte> field in record.Fields((byte)0x1f))
            {
                Assert.False(field.IsEmpty);
                fieldCount++;
            }

            Assert.Equal(3, fieldCount);
            count++;
        }

        Assert.True(expected >= 3000);
        Assert.Equal(expected, count);
    }

    [Fact]
    public async Task A_single_record_larger_than_every_buffer_comes_back_whole()
    {
        string big = new('x', 5 * 1024 * 1024);
        repo.CommitFile("big.txt", big, "big file");
        GitRequest request = repo.ReadRequestFor("cat-file", "blob", "HEAD:big.txt") with { Delimiter = GitDelimiter.LineFeed };

        var lengths = new List<int>();
        await foreach (GitRecord record in context.Clients.Unscoped.StreamAsync(request, CancellationToken.None))
        {
            lengths.Add(record.Data.Length);
        }

        Assert.Equal([big.Length], lengths);
    }

    [Fact]
    public async Task Cancelling_kills_the_whole_process_tree_and_throws()
    {
        GitRequest request = repo.ReadRequestFor("-c", SleepAlias, "slow");
        using var cts = new CancellationTokenSource();
        long start = Stopwatch.GetTimestamp();

        Task<GitResult> run = context.Runner.ExecuteAsync(request, cts.Token);
        await Task.Delay(500);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        Assert.True(Stopwatch.GetElapsedTime(start) < PromptKill, "The cancelled git process did not end promptly, so its children were not killed.");
    }

    [Fact]
    public async Task Cancelling_before_the_start_throws_without_running_git()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => context.Runner.ExecuteAsync(repo.ReadRequestFor("status"), cts.Token));
    }

    [Fact]
    public async Task Stdin_bytes_reach_git()
    {
        GitRequest request = repo.ReadRequestFor("hash-object", "--stdin") with { Stdin = Encoding.UTF8.GetBytes("hello\n") };

        GitResult result = await context.Runner.RunAsync(request, CancellationToken.None);

        Assert.Equal(HelloBlobId, result.StdoutText.Trim());
    }

    [Fact]
    public async Task A_large_stdin_does_not_deadlock_against_large_stdout()
    {
        byte[] payload = new byte[8 * 1024 * 1024];
        new Random(5).NextBytes(payload);
        GitRequest request = repo.ReadRequestFor("hash-object", "--stdin", "-w") with { Stdin = payload };

        GitResult result = await context.Runner.RunAsync(request, CancellationToken.None);

        Assert.Equal(GitObjectId.Sha1HexLength, result.StdoutText.Trim().Length);
    }

    [Fact]
    public async Task A_stdin_patch_is_applied_by_git_apply()
    {
        repo.CommitFile("a.txt", "one\ntwo\n", "add a");
        const string patch = "--- a/a.txt\n+++ b/a.txt\n@@ -1,2 +1,2 @@\n one\n-two\n+three\n";
        GitRequest request = GitRequest.Write(repo.Path, "apply", "-") with { Stdin = Encoding.UTF8.GetBytes(patch) };

        await context.Runner.RunAsync(request, CancellationToken.None);

        Assert.Equal("one\nthree\n", File.ReadAllText(Path.Combine(repo.Path, "a.txt")));
    }

    [Fact]
    public async Task A_non_zero_exit_throws_GitError_with_the_first_stderr_line()
    {
        GitError error = await Assert.ThrowsAsync<GitError>(
            () => context.Runner.RunAsync(repo.ReadRequestFor("rev-parse", "--verify", "no-such-ref"), CancellationToken.None));

        Assert.NotEqual(0, error.ExitCode);
        Assert.Equal(["rev-parse", "--verify", "no-such-ref"], error.Args);
        Assert.DoesNotContain('\n', error.Message);
    }

    [Fact]
    public async Task Accepted_exit_codes_return_the_result_instead_of_throwing()
    {
        repo.CommitFile("a.txt", "one\n", "add a");
        repo.Write("a.txt", "two\n");
        GitRequest request = repo.ReadRequestFor("diff", "--quiet") with { AcceptedExitCodes = [1] };

        GitResult result = await context.Runner.RunAsync(request, CancellationToken.None);

        Assert.Equal(1, result.ExitCode);
    }

    [Fact]
    public async Task Stderr_progress_lines_are_parsed_and_kept_out_of_stderr_text()
    {
        repo.ImportGeneratedHistory(200);
        string target = Path.Combine(repo.Root, "cloned");
        var reports = new SyncProgress();
        GitRequest request = GitRequest.Write(repo.Root, "clone", "--no-local", "--progress", repo.Path, target) with { Progress = reports };

        GitResult result = await context.Runner.RunAsync(request, CancellationToken.None);

        Assert.Contains(reports.Items, p => p.Phase.Contains("objects", StringComparison.OrdinalIgnoreCase) && p.Percent == 100);
        Assert.DoesNotContain("Receiving objects", result.Stderr);
    }

    [Fact]
    public async Task The_base_environment_is_set_and_optional_locks_are_off_only_for_reads()
    {
        const string args = "alias.e=!env";

        GitResult read = await context.Runner.RunAsync(GitRequest.Read(repo.Path, "-c", args, "e"), CancellationToken.None);
        GitResult write = await context.Runner.RunAsync(GitRequest.Write(repo.Path, "-c", args, "e"), CancellationToken.None);

        Assert.Contains("GIT_TERMINAL_PROMPT=0", read.StdoutText);
        Assert.Contains("LC_ALL=C", read.StdoutText);
        Assert.Contains("LANG=C", read.StdoutText);
        Assert.Contains("GIT_OPTIONAL_LOCKS=0", read.StdoutText);
        Assert.DoesNotContain("GIT_OPTIONAL_LOCKS", write.StdoutText);
    }

    [Fact]
    public async Task Askpass_variables_are_set_only_when_a_path_is_configured()
    {
        var environment = new GitEnvironment();
        GitTestEnvironment.Apply(environment);
        var runner = new GitRunner(environment);
        GitRequest request = GitRequest.Read(repo.Path, "-c", "alias.e=!env", "e");

        GitResult without = await runner.RunAsync(request, CancellationToken.None);
        environment.AskPassPath = @"C:\tools\askpass.exe";
        GitResult with = await runner.RunAsync(request, CancellationToken.None);

        Assert.DoesNotContain("GIT_ASKPASS=", without.StdoutText);
        Assert.Contains("GIT_ASKPASS=", with.StdoutText);
        Assert.Contains("SSH_ASKPASS=", with.StdoutText);
        Assert.Contains("SSH_ASKPASS_REQUIRE=force", with.StdoutText);
    }

    [Fact]
    public async Task Request_environment_overrides_are_applied_and_null_removes_a_variable()
    {
        Dictionary<string, string?> overrides = new() { ["GIT_AUTHOR_NAME"] = "Zed Override", ["GIT_TERMINAL_PROMPT"] = null };
        GitRequest request = repo.ReadRequestFor("-c", "alias.e=!env", "e") with { Environment = overrides };

        GitResult result = await context.Runner.RunAsync(request, CancellationToken.None);

        Assert.Contains("GIT_AUTHOR_NAME=Zed Override", result.StdoutText);
        Assert.DoesNotContain("GIT_TERMINAL_PROMPT", result.StdoutText);
    }

    [Fact]
    public async Task The_isolated_global_config_is_used()
    {
        GitResult result = await context.Runner.RunAsync(repo.ReadRequestFor("config", "--get", "user.email"), CancellationToken.None);

        Assert.Equal("test@example.com", result.StdoutText.Trim());
    }

    [Fact]
    public async Task A_missing_git_executable_throws_GitError_with_a_plain_message()
    {
        var environment = new GitEnvironment { GitPathOverride = Path.Combine(repo.Root, "nope", "git.exe") };
        var runner = new GitRunner(environment);

        GitError error = await Assert.ThrowsAsync<GitError>(() => runner.ExecuteAsync(repo.ReadRequestFor("status"), CancellationToken.None));

        Assert.Equal(GitError.NotStartedExitCode, error.ExitCode);
        Assert.Contains("does not exist", error.Message);
    }

    [Fact]
    public async Task A_missing_working_directory_throws_GitError()
    {
        GitRequest request = GitRequest.Read(Path.Combine(repo.Root, "missing"), "status");

        GitError error = await Assert.ThrowsAsync<GitError>(() => context.Runner.ExecuteAsync(request, CancellationToken.None));

        Assert.Equal(GitError.NotStartedExitCode, error.ExitCode);
    }

    [Fact]
    public async Task Stream_outcome_reports_success_and_a_failed_exit_after_the_records()
    {
        repo.CommitFile("a.txt", "one\n", "add a");
        var good = new GitStreamOutcome();
        var bad = new GitStreamOutcome();

        await foreach (GitRecord unused in context.Runner.StreamAsync(repo.ReadRequestFor("log", "--format=%H") with { Delimiter = GitDelimiter.LineFeed }, good, CancellationToken.None))
        {
        }

        GitError error = await Assert.ThrowsAsync<GitError>(async () =>
        {
            await foreach (GitRecord unused in context.Runner.StreamAsync(repo.ReadRequestFor("log", "no-such-rev") with { Delimiter = GitDelimiter.LineFeed }, bad, CancellationToken.None))
            {
            }
        });

        Assert.Equal(GitRunState.Succeeded, good.State);
        Assert.Equal(0, good.ExitCode);
        Assert.Equal(GitRunState.Failed, bad.State);
        Assert.Equal(error.ExitCode, bad.ExitCode);
    }

    [Fact]
    public async Task Leaving_a_stream_early_kills_git_and_marks_the_outcome_abandoned()
    {
        var outcome = new GitStreamOutcome();
        GitRequest request = repo.ReadRequestFor("-c", "alias.slow=!echo started; sleep 30", "slow") with { Delimiter = GitDelimiter.LineFeed };
        long start = Stopwatch.GetTimestamp();

        await foreach (GitRecord record in context.Runner.StreamAsync(request, outcome, CancellationToken.None))
        {
            Assert.Equal("started", record.Text.Trim());
            break;
        }

        Assert.Equal(GitRunState.Abandoned, outcome.State);
        Assert.True(Stopwatch.GetElapsedTime(start) < PromptKill);
    }

    [Fact]
    public async Task Cancelling_a_stream_throws_and_marks_the_outcome_cancelled()
    {
        var outcome = new GitStreamOutcome();
        using var cts = new CancellationTokenSource();
        GitRequest request = repo.ReadRequestFor("-c", SleepAlias, "slow") with { Delimiter = GitDelimiter.LineFeed };

        Task consume = Task.Run(async () =>
        {
            await foreach (GitRecord unused in context.Runner.StreamAsync(request, outcome, cts.Token))
            {
            }
        });

        await Task.Delay(500);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => consume);
        Assert.Equal(GitRunState.Cancelled, outcome.State);
    }

    private sealed class SyncProgress : IProgress<GitProgress>
    {
        private readonly List<GitProgress> items = [];

        public IReadOnlyList<GitProgress> Items
        {
            get
            {
                lock (items)
                {
                    return items.ToArray();
                }
            }
        }

        public void Report(GitProgress value)
        {
            lock (items)
            {
                items.Add(value);
            }
        }
    }
}
