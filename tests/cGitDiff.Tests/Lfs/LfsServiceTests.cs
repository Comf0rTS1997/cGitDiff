using cGitDiff.Core.Lfs;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Lfs;

public sealed class LfsServiceTests : IDisposable
{
    private readonly GitTestContext context = new();
    private readonly TempRepo repo;
    private readonly LfsFakeClock clock = new();
    private readonly LfsFakeLockReader reader;
    private readonly LfsLockCache cache;
    private readonly LfsService service;

    public LfsServiceTests()
    {
        repo = TempRepo.Init(context);
        reader = new LfsFakeLockReader(clock);
        cache = new LfsLockCache(reader, clock);
        service = new LfsService(context.Clients, new LfsStatusReader(context.Clients), new LfsAttributesReader(context.Clients), cache);
        repo.CommitFile("seed.txt", "seed\n", "seed");
    }

    public void Dispose()
    {
        cache.Dispose();
        repo.Dispose();
    }

    [Fact]
    public async Task Status_before_install_says_the_filter_and_every_hook_are_missing()
    {
        RepoContext repoContext = await context.OpenAsync(repo.Path);

        LfsStatus status = await service.GetStatusAsync(repoContext, CancellationToken.None);

        Assert.True(status.IsAvailable);
        Assert.StartsWith("3.", status.Version);
        Assert.False(status.IsFilterInstalled);
        Assert.False(status.AreHooksInstalled);
        Assert.Contains("pre-push", status.MissingHooks);
    }

    [Fact]
    public async Task Status_after_install_has_the_filter_and_the_hooks()
    {
        repo.Git("lfs", "install", "--local");
        RepoContext repoContext = await context.OpenAsync(repo.Path);

        LfsStatus status = await service.GetStatusAsync(repoContext, CancellationToken.None);

        Assert.True(status.IsFilterInstalled);
        Assert.True(status.AreHooksInstalled);
        Assert.Empty(status.MissingHooks);
    }

    [Fact]
    public async Task Track_writes_gitattributes_and_patterns_lists_it_until_untrack()
    {
        repo.Git("lfs", "install", "--local");
        RepoContext repoContext = await context.OpenAsync(repo.Path);

        await service.TrackAsync(repoContext, "*.psd", CancellationToken.None);
        IReadOnlyList<LfsPattern> tracked = await service.GetPatternsAsync(repoContext, CancellationToken.None);

        LfsPattern pattern = Assert.Single(tracked);
        Assert.Equal("*.psd", pattern.Pattern);
        Assert.Equal(".gitattributes", pattern.Source);
        Assert.Contains("*.psd filter=lfs", File.ReadAllText(Path.Combine(repo.Path, ".gitattributes")));

        await service.UntrackAsync(repoContext, pattern, CancellationToken.None);

        Assert.Empty(await service.GetPatternsAsync(repoContext, CancellationToken.None));
    }

    [Fact]
    public async Task Patterns_of_a_nested_gitattributes_file_are_found_and_untracked_in_place()
    {
        repo.Git("lfs", "install", "--local");
        repo.Write("art/.gitattributes", "*.tif filter=lfs diff=lfs merge=lfs -text\n");
        repo.Write(".gitattributes", "*.psd filter=lfs diff=lfs merge=lfs -text lockable\n");
        RepoContext repoContext = await context.OpenAsync(repo.Path);

        IReadOnlyList<LfsPattern> patterns = await service.GetPatternsAsync(repoContext, CancellationToken.None);

        Assert.Equal([".gitattributes", "art/.gitattributes"], patterns.Select(pattern => pattern.Source));
        Assert.True(patterns[0].IsLockable);

        await service.UntrackAsync(repoContext, patterns[1], CancellationToken.None);

        Assert.DoesNotContain("tif", File.ReadAllText(Path.Combine(repo.Path, "art", ".gitattributes")));
        Assert.Contains("*.psd", File.ReadAllText(Path.Combine(repo.Path, ".gitattributes")));
    }

    [Fact]
    public async Task Track_refuses_a_pattern_that_looks_like_an_option()
    {
        RepoContext repoContext = await context.OpenAsync(repo.Path);

        await Assert.ThrowsAsync<GitError>(() => service.TrackAsync(repoContext, "--lockable", CancellationToken.None));
    }

    [Fact]
    public async Task Lock_runs_git_lfs_lock_for_the_path_and_reports_the_server_failure()
    {
        RepoContext repoContext = await context.OpenAsync(repo.Path);

        await Assert.ThrowsAsync<GitError>(() => service.LockAsync(repoContext, "art/logo.psd", CancellationToken.None));

        Assert.Contains(LoggedArguments(), arguments => arguments == "lfs lock art/logo.psd");
    }

    [Fact]
    public async Task Unlock_and_force_unlock_pass_their_switches()
    {
        RepoContext repoContext = await context.OpenAsync(repo.Path);

        await Assert.ThrowsAsync<GitError>(() => service.UnlockAsync(repoContext, "a.psd", false, CancellationToken.None));
        await Assert.ThrowsAsync<GitError>(() => service.UnlockAsync(repoContext, "b.psd", true, CancellationToken.None));

        IReadOnlyList<string> logged = LoggedArguments();
        Assert.Contains("lfs unlock a.psd", logged);
        Assert.Contains("lfs unlock --force b.psd", logged);
    }

    [Fact]
    public async Task Locks_come_from_the_cache_and_raise_the_changed_event()
    {
        RepoContext repoContext = await context.OpenAsync(repo.Path);
        reader.Locks = [new LfsLock("1", "a.psd", "Alice", false, null)];
        var raised = new TaskCompletionSource<RepoContext>();
        service.LocksChanged += (_, e) => raised.TrySetResult(e.Repo);

        Assert.Null(service.PeekLocks(repoContext));
        LfsLockSnapshot snapshot = await service.GetLocksAsync(repoContext, CancellationToken.None);

        Assert.Equal("Alice", snapshot.Find("a.psd")?.Owner);
        Assert.Same(snapshot, service.PeekLocks(repoContext));
        Assert.Equal(repoContext, await raised.Task.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task The_real_reader_reads_an_empty_lock_list_when_the_repository_has_no_lock_server_to_ask()
    {
        RepoContext repoContext = await context.OpenAsync(repo.Path);
        var realReader = new LfsLockReader(context.Clients, TimeProvider.System);

        LfsLockSnapshot snapshot = await realReader.ReadAsync(repoContext, CancellationToken.None);

        Assert.Null(snapshot.Error);
        Assert.Empty(snapshot.Locks);
    }

    private IReadOnlyList<string> LoggedArguments()
    {
        return [.. context.Log.Entries.Select(entry => string.Join(' ', entry.Args))];
    }
}
