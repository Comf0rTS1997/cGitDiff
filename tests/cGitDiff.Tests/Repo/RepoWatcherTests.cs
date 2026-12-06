using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Repo;

public sealed class RepoWatcherTests : IDisposable
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(900);

    private readonly GitTestContext context = GitTestContext.Shared;
    private readonly TempRepo repo = TempRepo.Init();

    public RepoWatcherTests()
    {
        repo.CommitFile("a.txt", "one\n", "first");
    }

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task A_burst_of_notifications_becomes_one_event_with_the_combined_flags()
    {
        using RepoWatcher watcher = new(await context.OpenAsync(repo.Path), Debounce);
        EventLog log = Collect(watcher);

        for (int i = 0; i < 5; i++)
        {
            watcher.Notify(RepoChangeFlags.WorkingTree);
        }

        watcher.Notify(RepoChangeFlags.Index);
        await Task.Delay(Quiet);

        RepoChangeFlags only = Assert.Single(log.Events);
        Assert.Equal(RepoChangeFlags.WorkingTree | RepoChangeFlags.Index, only);
    }

    [Fact]
    public async Task Bursts_that_are_far_apart_raise_separate_events()
    {
        using RepoWatcher watcher = new(await context.OpenAsync(repo.Path), Debounce);
        EventLog log = Collect(watcher);

        watcher.Notify(RepoChangeFlags.Refs);
        await Task.Delay(Quiet);
        watcher.Notify(RepoChangeFlags.Config);
        await Task.Delay(Quiet);

        Assert.Equal([RepoChangeFlags.Refs, RepoChangeFlags.Config], log.Events);
    }

    [Fact]
    public async Task Notifications_that_keep_arriving_still_get_through_after_the_maximum_wait()
    {
        using RepoWatcher watcher = new(await context.OpenAsync(repo.Path), TimeSpan.FromMilliseconds(400));
        EventLog log = Collect(watcher);
        DateTime stop = DateTime.UtcNow + TimeSpan.FromSeconds(3);

        while (DateTime.UtcNow < stop)
        {
            watcher.Notify(RepoChangeFlags.WorkingTree);
            await Task.Delay(100);
        }

        Assert.NotEmpty(log.Events);
    }

    [Fact]
    public async Task An_immediate_notification_joins_a_pending_debounced_one_into_one_event_before_the_debounce_elapses()
    {
        TimeSpan longDebounce = TimeSpan.FromMilliseconds(1500);
        using RepoWatcher watcher = new(await context.OpenAsync(repo.Path), longDebounce);
        EventLog log = Collect(watcher);
        var started = System.Diagnostics.Stopwatch.StartNew();

        watcher.Notify(RepoChangeFlags.WorkingTree);
        watcher.NotifyNow(RepoChangeFlags.Refs);
        await log.WaitForAsync(RepoChangeFlags.WorkingTree | RepoChangeFlags.Refs);

        Assert.True(started.Elapsed < longDebounce, "The event waited out the debounce.");
        await Task.Delay(longDebounce + Quiet);
        RepoChangeFlags only = Assert.Single(log.Events);
        Assert.Equal(RepoChangeFlags.WorkingTree | RepoChangeFlags.Refs, only);

        watcher.Notify(RepoChangeFlags.Index);
        await log.WaitForAsync(RepoChangeFlags.Index);
        Assert.Equal(2, log.Events.Count);
    }

    [Fact]
    public async Task An_immediate_notification_alone_raises_one_event_at_once_and_nothing_more()
    {
        using RepoWatcher watcher = new(await context.OpenAsync(repo.Path), TimeSpan.FromSeconds(30));
        EventLog log = Collect(watcher);

        watcher.NotifyNow(RepoChangeFlags.All);
        await log.WaitForAsync(RepoChangeFlags.All);
        await Task.Delay(Quiet);

        Assert.Equal([RepoChangeFlags.All], log.Events);
    }

    [Fact]
    public async Task An_immediate_notification_raises_nothing_for_an_empty_flag_set_or_after_dispose()
    {
        RepoWatcher watcher = new(await context.OpenAsync(repo.Path), Debounce);
        EventLog log = Collect(watcher);

        watcher.NotifyNow(RepoChangeFlags.None);
        watcher.Dispose();
        watcher.NotifyNow(RepoChangeFlags.Index);
        await Task.Delay(Quiet);

        Assert.Empty(log.Events);
    }

    [Fact]
    public async Task Nothing_is_raised_after_dispose_or_for_an_empty_flag_set()
    {
        RepoWatcher watcher = new(await context.OpenAsync(repo.Path), Debounce);
        EventLog log = Collect(watcher);

        watcher.Notify(RepoChangeFlags.None);
        watcher.Notify(RepoChangeFlags.Index);
        watcher.Dispose();
        watcher.Notify(RepoChangeFlags.Index);
        await Task.Delay(Quiet);

        Assert.Empty(log.Events);
    }

    [Fact]
    public async Task Editing_a_working_tree_file_raises_WorkingTree()
    {
        using RepoWatcher watcher = new(await context.OpenAsync(repo.Path), Debounce);
        EventLog log = Collect(watcher);

        repo.Write("a.txt", "changed\n");

        await log.WaitForAsync(RepoChangeFlags.WorkingTree);
    }

    [Fact]
    public async Task Staging_raises_Index_and_committing_raises_Refs()
    {
        using RepoWatcher watcher = new(await context.OpenAsync(repo.Path), Debounce);
        EventLog log = Collect(watcher);
        repo.Write("b.txt", "b\n");
        await log.WaitForAsync(RepoChangeFlags.WorkingTree);

        repo.Git("add", "b.txt");
        await log.WaitForAsync(RepoChangeFlags.Index);

        repo.Git("commit", "-m", "second");
        await log.WaitForAsync(RepoChangeFlags.Refs);
    }

    [Fact]
    public async Task Changing_config_raises_Config()
    {
        using RepoWatcher watcher = new(await context.OpenAsync(repo.Path), Debounce);
        EventLog log = Collect(watcher);

        repo.Git("config", "demo.key", "value");

        await log.WaitForAsync(RepoChangeFlags.Config);
    }

    [Fact]
    public async Task A_conflicted_merge_raises_State()
    {
        using RepoWatcher watcher = new(await context.OpenAsync(repo.Path), Debounce);
        EventLog log = Collect(watcher);

        repo.CreateMergeConflict("c.txt", "side");

        await log.WaitForAsync(RepoChangeFlags.State);
    }

    [Fact]
    public async Task Object_writes_and_lock_files_inside_the_git_dir_raise_nothing()
    {
        using RepoWatcher watcher = new(await context.OpenAsync(repo.Path), Debounce);
        EventLog log = Collect(watcher);

        Directory.CreateDirectory(Path.Combine(repo.Path, ".git", "objects", "zz"));
        File.WriteAllText(Path.Combine(repo.Path, ".git", "objects", "zz", "loose"), "x");
        File.WriteAllText(Path.Combine(repo.Path, ".git", "index.lock"), "x");
        File.WriteAllText(Path.Combine(repo.Path, ".git", "logs", "extra"), "x");
        await Task.Delay(Quiet);

        Assert.Empty(log.Events);
    }

    [Fact]
    public async Task A_watcher_on_a_linked_worktree_sees_commits_made_there()
    {
        repo.AddWorktree("linked", "side", true);
        using RepoWatcher watcher = new(await context.OpenAsync(repo.WorktreePath("linked")), Debounce);
        EventLog log = Collect(watcher);

        repo.GitIn(repo.WorktreePath("linked"), "commit", "--allow-empty", "-m", "on side");

        await log.WaitForAsync(RepoChangeFlags.Refs);
    }

    private static EventLog Collect(RepoWatcher watcher)
    {
        var log = new EventLog();
        watcher.Changed += (_, e) => log.Add(e.Flags);
        return log;
    }

    private sealed class EventLog
    {
        private readonly List<RepoChangeFlags> events = [];

        public IReadOnlyList<RepoChangeFlags> Events
        {
            get
            {
                lock (events)
                {
                    return events.ToArray();
                }
            }
        }

        public void Add(RepoChangeFlags flags)
        {
            lock (events)
            {
                events.Add(flags);
            }
        }

        public async Task WaitForAsync(RepoChangeFlags expected)
        {
            DateTime deadline = DateTime.UtcNow + Patience;

            while (DateTime.UtcNow < deadline)
            {
                if (Events.Any(e => (e & expected) == expected))
                {
                    return;
                }

                await Task.Delay(50);
            }

            Assert.Fail($"No change event with {expected} within {Patience.TotalSeconds:F0} s; saw [{string.Join(", ", Events)}].");
        }
    }
}
