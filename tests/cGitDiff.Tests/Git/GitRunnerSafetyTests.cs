using System.Diagnostics;
using System.Text;

namespace cGitDiff.Tests.Git;

public sealed class GitRunnerSafetyTests : IDisposable
{
    private const int CancelAttempts = 5;
    private const int CheapCancelFactor = 4;
    private const string FilterStarted = "filter-started";
    private const string RunningMarker = "running";

    private readonly GitTestContext context = new();
    private readonly GitTestGate gate = new();
    private readonly TempRepo repo;

    public GitRunnerSafetyTests()
    {
        repo = TempRepo.Init(context);
    }

    public void Dispose()
    {
        repo.Dispose();
        gate.Dispose();
    }

    [Fact]
    public async Task Cancelling_a_running_write_does_not_kill_git_so_no_index_lock_is_left()
    {
        GatedCleanFilter();
        using var cts = new CancellationTokenSource();
        Task<GitResult> run = context.Runner.ExecuteAsync(GatedAdd(), cts.Token);
        await gate.MarkerAsync(FilterStarted);

        await cts.CancelAsync();

        Assert.False(run.IsCompleted, "The add ends only when it is released, so the cancel killed git.");
        gate.Open(GitTestGate.Release);
        GitResult result = await run.WaitAsync(GitTestGate.WaitLimit);
        Assert.Equal(0, result.ExitCode);
        Assert.False(File.Exists(Path.Combine(repo.Path, ".git", "index.lock")));
        repo.Git("config", "--unset", "filter.slow.clean");
        repo.Git("add", "a.txt");
        Assert.Contains("a.txt", repo.Git("diff", "--cached", "--name-only"));
    }

    [Fact]
    public async Task A_write_that_opts_in_is_killed_when_cancelled()
    {
        GitRequest request = gate.Holding(repo, GitAccess.Write, RunningMarker, GitTestGate.Release) with { CancelKillsWrite = true };
        using var cts = new CancellationTokenSource();
        Task<GitResult> run = context.Runner.ExecuteAsync(request, cts.Token);
        await gate.MarkerAsync(RunningMarker);

        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(GitTestGate.WaitLimit));
    }

    [Fact]
    public async Task A_write_that_was_cancelled_while_running_is_logged_as_done_not_cancelled()
    {
        GatedCleanFilter();
        using var cts = new CancellationTokenSource();
        Task run = context.Clients.Unscoped.RunAsync(GatedAdd(), cts.Token);
        await gate.MarkerAsync(FilterStarted);

        await cts.CancelAsync();
        gate.Open(GitTestGate.Release);
        await run.WaitAsync(GitTestGate.WaitLimit);

        GitCommandLogEntry entry = Assert.Single(context.Log.Entries);
        Assert.Equal(GitRunState.Succeeded, entry.State);
    }

    [Fact]
    public async Task The_thread_that_cancels_a_read_does_not_pay_for_killing_the_process_tree()
    {
        var attempts = new List<(TimeSpan Cancel, TimeSpan Completion)>();

        for (int attempt = 0; attempt < CancelAttempts; attempt++)
        {
            string marker = $"{RunningMarker}-{attempt}";
            using var cts = new CancellationTokenSource();
            Task<GitResult> run = context.Runner.ExecuteAsync(gate.Holding(repo, GitAccess.Read, marker, GitTestGate.Release), cts.Token);
            await gate.MarkerAsync(marker);

            long start = Stopwatch.GetTimestamp();
            cts.Cancel();
            TimeSpan cancel = Stopwatch.GetElapsedTime(start);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(GitTestGate.WaitLimit));
            attempts.Add((cancel, Stopwatch.GetElapsedTime(start)));
        }

        // A cancel that waited for the kill takes about as long as the whole cancellation; a queued kill is a small part of it, whatever the load.
        Assert.Contains(attempts, attempt => attempt.Cancel * CheapCancelFactor <= attempt.Completion);
    }

    [Fact]
    public async Task A_hook_that_leaves_a_child_behind_does_not_hold_the_call_open()
    {
        WriteHookWithAChildThatWaitsForRelease();

        GitResult result = await context.Runner.ExecuteAsync(GatedCommit("with hook"), CancellationToken.None).WaitAsync(GitTestGate.WaitLimit);

        Assert.Equal(0, result.ExitCode);
        gate.Open(GitTestGate.Release);
    }

    [Fact]
    public async Task A_queued_write_is_not_held_up_by_a_hook_child_of_the_one_before_it()
    {
        WriteHookWithAChildThatWaitsForRelease();
        IGitClient client = context.Clients.Unscoped;

        Task first = client.RunAsync(GatedCommit("one"), CancellationToken.None);
        Task second = client.RunAsync(repo.WriteRequestFor("status"), CancellationToken.None);
        await Task.WhenAll(first, second).WaitAsync(GitTestGate.WaitLimit);

        gate.Open(GitTestGate.Release);
    }

    [Fact]
    public async Task A_broken_stdin_pipe_is_thrown_and_leaves_a_failed_log_entry()
    {
        GitRequest request = repo.ReadRequestFor("--version") with { Stdin = new byte[8 * 1024 * 1024] };

        await Assert.ThrowsAnyAsync<IOException>(() => context.Clients.Unscoped.RunAsync(request, CancellationToken.None));

        GitCommandLogEntry entry = Assert.Single(context.Log.Entries);
        Assert.True(entry.Failed);
        Assert.Equal(["--version"], entry.Args);
    }

    [Fact]
    public async Task A_non_interactive_request_drops_the_askpass_helper_and_turns_prompts_off()
    {
        var environment = new GitEnvironment { AskPassPath = @"C:\tools\askpass.exe" };
        GitTestEnvironment.Apply(environment);
        var runner = new GitRunner(environment);
        GitRequest request = GitRequest.Write(repo.Path, "-c", "alias.e=!env", "e");

        GitResult interactive = await runner.RunAsync(request, CancellationToken.None);
        GitResult quiet = await runner.RunAsync(request with { NonInteractive = true }, CancellationToken.None);

        Assert.Contains("GIT_ASKPASS=", interactive.StdoutText);
        Assert.DoesNotContain("GIT_ASKPASS=", quiet.StdoutText);
        Assert.DoesNotContain("SSH_ASKPASS=", quiet.StdoutText);
        Assert.DoesNotContain("SSH_ASKPASS_REQUIRE", quiet.StdoutText);
        Assert.Contains("GCM_INTERACTIVE=never", quiet.StdoutText);
        Assert.Contains("GIT_TERMINAL_PROMPT=0", quiet.StdoutText);
    }

    [Fact]
    public async Task A_diff_that_refreshes_the_index_waits_for_writes_but_pure_reads_do_not()
    {
        IGitClient client = context.Clients.Unscoped;
        Task write = client.RunAsync(gate.Holding(repo, GitAccess.Write, "write", GitTestGate.Release), CancellationToken.None);
        await gate.MarkerAsync("write");

        Task refresh = client.RunAsync(gate.Holding(repo, GitAccess.ReadRefreshingIndex, "refresh", "write"), CancellationToken.None);

        Assert.False(refresh.IsCompleted);
        gate.Open(GitTestGate.Release);
        await Task.WhenAll(write, refresh).WaitAsync(GitTestGate.WaitLimit);
        GitCommandLogEntry written = Assert.Single(context.Log.Entries, entry => entry.Access == GitAccess.Write);
        GitCommandLogEntry refreshed = Assert.Single(context.Log.Entries, entry => entry.Access == GitAccess.ReadRefreshingIndex);
        Assert.True(written.Id < refreshed.Id, "The index-refreshing read ran beside a write.");
    }

    [Fact]
    public async Task A_diff_that_refreshes_the_index_runs_with_optional_locks_off()
    {
        GitRequest request = repo.ReadRequestFor("-c", "alias.e=!env", "e") with { Access = GitAccess.ReadRefreshingIndex };

        GitResult result = await context.Runner.RunAsync(request, CancellationToken.None);

        Assert.Contains("GIT_OPTIONAL_LOCKS=0", result.StdoutText);
    }

    [Fact]
    public void A_request_cannot_cancel_a_write_unless_it_says_so()
    {
        Assert.False(repo.WriteRequestFor("add").CancelKillsProcess);
        Assert.True((repo.WriteRequestFor("fetch") with { CancelKillsWrite = true }).CancelKillsProcess);
        Assert.True(repo.ReadRequestFor("log").CancelKillsProcess);
        Assert.False((repo.ReadRequestFor("diff") with { Access = GitAccess.ReadRefreshingIndex }).CancelKillsProcess);
    }

    private GitRequest GatedAdd()
    {
        return repo.WriteRequestFor("add", "a.txt") with { Environment = gate.Environment() };
    }

    private GitRequest GatedCommit(string message)
    {
        return repo.WriteRequestFor("commit", "--allow-empty", "-m", message) with { Environment = gate.Environment() };
    }

    // The clean filter touches a marker and then waits for the release file, so the add runs exactly as long as the test wants.
    private void GatedCleanFilter()
    {
        repo.CommitFile(".gitattributes", "*.txt filter=slow\n", "attributes");
        repo.CommitFile("a.txt", "one\n", "a");
        repo.Git("config", "filter.slow.clean", GitTestGate.TouchThenWaitForRelease(FilterStarted) + "; cat");
        repo.Write("a.txt", "two\n");
    }

    // The hook leaves a child that keeps git's stderr pipe open until the test releases it.
    private void WriteHookWithAChildThatWaitsForRelease()
    {
        string hook = Path.Combine(repo.Path, ".git", "hooks", "post-commit");
        File.WriteAllText(hook, "#!/bin/sh\ncd /\n( " + GitTestGate.WaitForRelease + " ) >/dev/null &\n", new UTF8Encoding(false));
    }
}
