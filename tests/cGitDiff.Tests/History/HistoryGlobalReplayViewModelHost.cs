using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.History;
using cGitDiff.Picker;
using cGitDiff.Platform;
using cGitDiff.Stash;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Pickers;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.History;

/// <summary>A clock the test moves by hand; the replay timer fires only when the test says so, every other timer is a real one.</summary>
public sealed class HistoryGlobalReplayFakeTime : TimeProvider
{
    private readonly List<FakeTimer> replayTimers = [];
    private long ticks;

    public int ActiveTimers => replayTimers.Count(timer => !timer.IsDisposed);

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override long GetTimestamp()
    {
        return Interlocked.Read(ref ticks);
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        if (period != HistoryGlobalReplayViewModel.TickInterval)
        {
            return base.CreateTimer(callback, state, dueTime, period);
        }

        var timer = new FakeTimer(callback, state);
        replayTimers.Add(timer);
        return timer;
    }

    /// <summary>Moves the clock on by the step and fires every replay timer that is still running once.</summary>
    public void Elapse(TimeSpan step)
    {
        Interlocked.Add(ref ticks, step.Ticks);

        foreach (FakeTimer timer in replayTimers.Where(candidate => !candidate.IsDisposed).ToList())
        {
            timer.Fire();
        }
    }

    /// <summary>Moves the clock on in frames of the tick interval, the way a running replay sees it.</summary>
    public void ElapseFrames(int frames)
    {
        for (int frame = 0; frame < frames; frame++)
        {
            Elapse(HistoryGlobalReplayViewModel.TickInterval);
        }
    }

    private sealed class FakeTimer : ITimer
    {
        private readonly TimerCallback callback;
        private readonly object? state;

        public FakeTimer(TimerCallback callback, object? state)
        {
            this.callback = callback;
            this.state = state;
        }

        public bool IsDisposed { get; private set; }

        public void Fire()
        {
            callback(state);
        }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            return true;
        }

        public void Dispose()
        {
            IsDisposed = true;
        }

        public ValueTask DisposeAsync()
        {
            IsDisposed = true;
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>A Global view model over a real temp repository whose clock is a fake one, so a test plays a replay frame by frame; build it on the WPF thread.</summary>
public sealed class HistoryGlobalReplayTestHost : IDisposable
{
    private const double WindowWidth = 1200;
    private const double WindowHeight = 800;
    private const int GlyphEmSize = 11;

    public HistoryGlobalReplayTestHost(TempRepo repo, HistoryGlobalReplayFakeTime time)
        : this(repo.Context, TestAsync.Run(repo.Context.OpenAsync(repo.Path)), time, new PlatformUiDispatcher())
    {
    }

    public HistoryGlobalReplayTestHost(GitTestContext git, RepoContext context, HistoryGlobalReplayFakeTime time, IPlatformUiDispatcher dispatcher)
    {
        Time = time;
        Inner = new HistoryTestHost([]);
        Inner.Workspace.Focus(context);
        Host = new HistoryGlobalFakeHost(Inner.Details);
        var infoLoader = new HistoryRepoInfoLoader(new RepoRefService(git.Clients), new RepoWorktreeReader(git.Clients), Inner.Remote);
        var refCache = new PickerRefCache(new FakeRefService(), Inner.Workspace);
        var stashActions = new StashActions(Inner.Workspace, new FakeStashService(), Inner.Runner, Inner.Dialogs, Inner.Safety, Inner.Toasts, refCache, new NoServices());

        Model = new HistoryGlobalViewModel(
            Host,
            Inner.Workspace,
            new HistoryGlobalLoader(git.Clients),
            infoLoader,
            Inner.Status,
            Inner.Bisect,
            Inner.Gate,
            dispatcher,
            time,
            Inner.Menu,
            [Inner.RefContributor],
            stashActions,
            Inner.Navigator,
            Inner.Toasts,
            new HistoryGlobalGlyphText(GlyphEmSize));

        Model.Camera.SetViewport(WindowWidth, WindowHeight);
    }

    public HistoryGlobalReplayFakeTime Time { get; }

    public HistoryTestHost Inner { get; }

    public HistoryGlobalFakeHost Host { get; }

    public HistoryGlobalViewModel Model { get; }

    public HistoryGlobalReplayViewModel Replay => Model.Replay;

    /// <summary>Starts the map and waits until the whole history is loaded.</summary>
    public async Task LoadAsync()
    {
        Model.Activate();
        await Model.LoadTask;
        await HistoryGlobalTestHost.WaitUntilAsync(() => Model.Layout is { IsComplete: true } && !Model.IsLoading);
    }

    /// <summary>Opens the replay and waits until its plan is there and it plays.</summary>
    public async Task EnterAsync()
    {
        Replay.ToggleCommand.Execute(null);
        await Replay.EnterTask;
        Assert.True(Replay.IsPlaying, "The replay should be playing after it was opened.");
    }

    public void Dispose()
    {
        Model.Dispose();
        Inner.Dispose();
    }

    private sealed class NoServices : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }
}

/// <summary>Repositories whose commits have dates a test chooses.</summary>
public static class HistoryGlobalReplayRepos
{
    private const string DateFormat = "yyyy-MM-dd'T'HH:mm:ssK";
    private static readonly DateTimeOffset First = new(2024, 1, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>A line of commits a minute apart, which at the slowest speed is about one commit per frame.</summary>
    public static TempRepo Minutes(int commits)
    {
        return Spaced(commits, TimeSpan.FromMinutes(1));
    }

    /// <summary>A line of commits the given time apart.</summary>
    public static TempRepo Spaced(int commits, TimeSpan spacing)
    {
        TempRepo repo = TempRepo.Init();

        for (int index = 0; index < commits; index++)
        {
            CommitAt(repo, $"file{index}.txt", "x", $"commit {index}", First + (spacing * index));
        }

        return repo;
    }

    /// <summary>Two commits, then a gap of ten days, then two more.</summary>
    public static TempRepo WithQuietStretch()
    {
        TempRepo repo = TempRepo.Init();
        CommitAt(repo, "a.txt", "1", "first", First);
        CommitAt(repo, "b.txt", "1", "second", First.AddMinutes(1));
        CommitAt(repo, "c.txt", "1", "third", First.AddDays(10));
        CommitAt(repo, "d.txt", "1", "fourth", First.AddDays(10).AddMinutes(1));
        return repo;
    }

    private static void CommitAt(TempRepo repo, string file, string content, string message, DateTimeOffset when)
    {
        repo.Write(file, content);
        repo.Git("add", "-A");
        string stamp = when.ToString(DateFormat, System.Globalization.CultureInfo.InvariantCulture);
        GitRequest request = GitRequest.Write(repo.Path, "commit", "-m", message) with
        {
            Environment = new Dictionary<string, string?> { ["GIT_AUTHOR_DATE"] = stamp, ["GIT_COMMITTER_DATE"] = stamp },
        };

        GitResult result = TestAsync.Run(repo.Context.Runner.ExecuteAsync(request, CancellationToken.None));
        Assert.Equal(0, result.ExitCode);
    }
}
