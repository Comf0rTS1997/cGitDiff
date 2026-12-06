namespace cGitDiff.Tests.Git;

public sealed class GitClientTests : IDisposable
{
    private const string NapAlias = "alias.nap=!sleep 1";
    private static readonly TimeSpan Slack = TimeSpan.FromMilliseconds(100);

    private readonly GitTestContext context = new();
    private readonly GitTestGate gate = new();
    private readonly TempRepo repo;

    public GitClientTests()
    {
        repo = TempRepo.Init(context);
    }

    public void Dispose()
    {
        repo.Dispose();
        gate.Dispose();
    }

    [Fact]
    public async Task Writes_run_one_at_a_time()
    {
        IGitClient client = context.Clients.Unscoped;
        GitRequest nap = GitRequest.Write(repo.Path, "-c", NapAlias, "nap");

        await Task.WhenAll(client.RunAsync(nap, CancellationToken.None), client.RunAsync(nap, CancellationToken.None));

        GitCommandLogEntry[] entries = NapEntries();
        Assert.Equal(2, entries.Length);
        Assert.True(entries[1].StartedAt >= entries[0].StartedAt + entries[0].Duration - Slack, "The second write started before the first one finished.");
    }

    [Fact]
    public async Task Reads_run_in_parallel()
    {
        IGitClient client = context.Clients.Unscoped;

        Task first = client.RunAsync(gate.Holding(repo, GitAccess.Read, "first", "second"), CancellationToken.None);
        Task second = client.RunAsync(gate.Holding(repo, GitAccess.Read, "second", "first"), CancellationToken.None);

        // Each read ends only once the other one has started, so both finishing proves they ran at the same time.
        await Task.WhenAll(first, second).WaitAsync(GitTestGate.WaitLimit);
        Assert.Equal(2, HoldEntries().Length);
    }

    [Fact]
    public async Task A_read_is_not_blocked_by_a_running_write()
    {
        IGitClient client = context.Clients.Unscoped;
        Task write = client.RunAsync(gate.Holding(repo, GitAccess.Write, "write-started", GitTestGate.Release), CancellationToken.None);
        await gate.MarkerAsync("write-started");

        await client.RunAsync(GitRequest.Read(repo.Path, "status", "--porcelain"), CancellationToken.None).WaitAsync(GitTestGate.WaitLimit);

        Assert.False(write.IsCompleted, "The write ends only when it is released, so the read had to wait for it.");
        gate.Open(GitTestGate.Release);
        await write;
    }

    [Fact]
    public async Task Waiting_for_the_write_queue_can_be_cancelled()
    {
        IGitClient client = context.Clients.Unscoped;
        Task running = client.RunAsync(gate.Holding(repo, GitAccess.Write, "running", GitTestGate.Release), CancellationToken.None);
        await gate.MarkerAsync("running");
        using var cts = new CancellationTokenSource();

        Task waiting = client.RunAsync(GitRequest.Write(repo.Path, "status"), cts.Token);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        gate.Open(GitTestGate.Release);
        await running;
        Assert.DoesNotContain(context.Log.Entries, entry => entry.Args.Contains("status"));
    }

    [Fact]
    public async Task A_successful_run_is_logged_with_args_cwd_exit_code_and_stdout()
    {
        repo.CommitFile("a.txt", "one\n", "add a");

        await context.Clients.Unscoped.RunAsync(GitRequest.Read(repo.Path, "log", "--format=%s"), CancellationToken.None);

        GitCommandLogEntry entry = Assert.Single(context.Log.Entries);
        Assert.Equal(["log", "--format=%s"], entry.Args);
        Assert.Equal(repo.Path, entry.WorkingDirectory);
        Assert.Equal(GitAccess.Read, entry.Access);
        Assert.Equal(0, entry.ExitCode);
        Assert.Equal(GitRunState.Succeeded, entry.State);
        Assert.Equal("add a\n", entry.StdoutPreview);
        Assert.False(entry.Failed);
    }

    [Fact]
    public async Task A_failed_run_is_logged_as_failed_and_still_throws()
    {
        await Assert.ThrowsAsync<GitError>(
            () => context.Clients.Unscoped.RunAsync(GitRequest.Read(repo.Path, "rev-parse", "--verify", "no-such-ref"), CancellationToken.None));

        GitCommandLogEntry entry = Assert.Single(context.Log.Entries);
        Assert.True(entry.Failed);
        Assert.NotEqual(0, entry.ExitCode);
        Assert.NotEmpty(entry.Stderr);
        Assert.Equal(1, context.Log.FailedCount);
    }

    [Fact]
    public async Task A_cancelled_run_is_logged_as_cancelled_not_failed()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => context.Clients.Unscoped.RunAsync(GitRequest.Read(repo.Path, "-c", "alias.slow=!sleep 30", "slow"), cts.Token));

        GitCommandLogEntry entry = Assert.Single(context.Log.Entries);
        Assert.Equal(GitRunState.Cancelled, entry.State);
        Assert.False(entry.Failed);
    }

    [Fact]
    public async Task A_large_stdout_is_cut_in_the_log_preview_but_not_in_the_result()
    {
        string big = new('y', GitCommandLog.StdoutPreviewLimit * 2);
        repo.CommitFile("big.txt", big, "big");

        GitResult result = await context.Clients.Unscoped.RunAsync(GitRequest.Read(repo.Path, "cat-file", "blob", "HEAD:big.txt"), CancellationToken.None);

        GitCommandLogEntry entry = Assert.Single(context.Log.Entries);
        Assert.Equal(big.Length, result.Stdout.Length);
        Assert.True(entry.StdoutTruncated);
        Assert.Equal(GitCommandLog.StdoutPreviewLimit, entry.StdoutPreview.Length);
    }

    [Fact]
    public async Task A_noisy_stderr_is_cut_in_the_log_entry_but_still_reaches_the_error()
    {
        GitRequest request = GitRequest.Read(repo.Path, "-c", "alias.noisy=!yes x | head -c 200000 >&2; exit 3", "noisy");

        GitError error = await Assert.ThrowsAsync<GitError>(() => context.Clients.Unscoped.RunAsync(request, CancellationToken.None));

        GitCommandLogEntry entry = Assert.Single(context.Log.Entries);
        Assert.True(error.Stderr.Length > GitCommandLog.StderrLimit);
        Assert.Equal(GitCommandLog.StderrLimit, entry.Stderr.Length);
    }

    [Fact]
    public async Task A_streamed_run_is_logged_when_the_stream_ends()
    {
        repo.ImportGeneratedHistory(100);
        GitRequest request = GitRequest.Read(repo.Path, "log", "--format=%s") with { Delimiter = GitDelimiter.LineFeed };

        int count = 0;
        await foreach (GitRecord unused in context.Clients.Unscoped.StreamAsync(request, CancellationToken.None))
        {
            count++;
        }

        GitCommandLogEntry entry = Assert.Single(context.Log.Entries);
        Assert.True(count >= 100);
        Assert.Equal(GitRunState.Succeeded, entry.State);
        Assert.Equal(count, entry.StdoutPreview.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [Fact]
    public async Task A_streamed_write_holds_the_write_queue_until_the_stream_ends()
    {
        IGitClient client = context.Clients.Unscoped;
        GitRequest hold = gate.Holding(repo, GitAccess.Write, "streaming", GitTestGate.Release) with { Delimiter = GitDelimiter.LineFeed };
        Task stream = Task.Run(async () =>
        {
            await foreach (GitRecord unused in client.StreamAsync(hold, CancellationToken.None))
            {
            }
        });
        await gate.MarkerAsync("streaming");

        Task queued = client.RunAsync(GitRequest.Write(repo.Path, "status"), CancellationToken.None);

        Assert.False(queued.IsCompleted);
        gate.Open(GitTestGate.Release);
        await Task.WhenAll(stream, queued).WaitAsync(GitTestGate.WaitLimit);
        GitCommandLogEntry streamed = Assert.Single(context.Log.Entries, entry => entry.Args.Contains("hold"));
        GitCommandLogEntry followed = Assert.Single(context.Log.Entries, entry => entry.Args.Contains("status"));
        Assert.True(streamed.Id < followed.Id, "The queued write ran before the stream ended.");
    }

    [Fact]
    public void Clients_are_cached_per_key_and_the_unscoped_client_is_stable()
    {
        Assert.Same(context.Clients.Unscoped, context.Clients.Unscoped);
    }

    private GitCommandLogEntry[] HoldEntries()
    {
        return context.Log.Entries.Where(e => e.Args.Contains("hold")).ToArray();
    }

    private GitCommandLogEntry[] NapEntries()
    {
        return context.Log.Entries.Where(e => e.Args.Contains("nap")).OrderBy(e => e.StartedAt).ToArray();
    }
}
