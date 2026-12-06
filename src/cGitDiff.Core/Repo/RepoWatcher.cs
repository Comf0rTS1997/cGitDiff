using System.Diagnostics;

namespace cGitDiff.Core.Repo;

/// <summary>Watches a worktree and its git dirs and raises one debounced, coalesced Changed event per burst.</summary>
public sealed class RepoWatcher : IDisposable
{
    public static readonly TimeSpan DefaultDebounce = TimeSpan.FromMilliseconds(300);

    private const int WatcherBufferSize = 64 * 1024;
    private static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(2);

    private readonly object gate = new();
    private readonly List<FileSystemWatcher> watchers = [];
    private readonly Timer timer;
    private readonly TimeSpan debounce;
    private int pending;
    private long? firstEventTimestamp;
    private bool immediate;
    private bool disposed;

    public RepoWatcher(RepoContext repo, TimeSpan debounce)
    {
        this.debounce = debounce;
        timer = new Timer(_ => Flush(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        AddWorktreeWatcher(repo.WorktreeRoot);
        AddGitDirWatcher(repo.GitDir, repo.WorktreeRoot);

        if (!string.Equals(repo.CommonDir, repo.GitDir, StringComparison.OrdinalIgnoreCase))
        {
            AddGitDirWatcher(repo.CommonDir, repo.WorktreeRoot);
        }
    }

    public event EventHandler<RepoChangedEventArgs>? Changed;

    public void Notify(RepoChangeFlags flags)
    {
        if (flags == RepoChangeFlags.None)
        {
            return;
        }

        Interlocked.Or(ref pending, (int)flags);
        ScheduleFlush();
    }

    /// <summary>Raises Changed at once with the pending flags and these, for a refresh the app asks for itself rather than a burst of file events.</summary>
    public void NotifyNow(RepoChangeFlags flags)
    {
        if (flags == RepoChangeFlags.None)
        {
            return;
        }

        Interlocked.Or(ref pending, (int)flags);

        lock (gate)
        {
            if (disposed)
            {
                return;
            }

            // The timer fires the flush at once on its own thread, so the event is raised the way a debounced one is.
            immediate = true;
            timer.Change(TimeSpan.Zero, Timeout.InfiniteTimeSpan);
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
        }

        foreach (FileSystemWatcher watcher in watchers)
        {
            watcher.Dispose();
        }

        timer.Dispose();
    }

    private void AddWorktreeWatcher(string root)
    {
        FileSystemWatcher watcher = CreateWatcher(root);
        watcher.Created += (_, e) => Notify(RepoChangeClassifier.ClassifyWorktreePath(Path.GetRelativePath(root, e.FullPath)));
        watcher.Changed += (_, e) => Notify(RepoChangeClassifier.ClassifyWorktreePath(Path.GetRelativePath(root, e.FullPath)));
        watcher.Deleted += (_, e) => Notify(RepoChangeClassifier.ClassifyWorktreePath(Path.GetRelativePath(root, e.FullPath)));
        watcher.Renamed += (_, e) => Notify(
            RepoChangeClassifier.ClassifyWorktreePath(Path.GetRelativePath(root, e.OldFullPath))
            | RepoChangeClassifier.ClassifyWorktreePath(Path.GetRelativePath(root, e.FullPath)));
        Start(watcher);
    }

    private void AddGitDirWatcher(string gitDir, string worktreeRoot)
    {
        if (IsUnder(gitDir, worktreeRoot))
        {
            return;
        }

        FileSystemWatcher watcher = CreateWatcher(gitDir);
        watcher.Created += (_, e) => Notify(RepoChangeClassifier.ClassifyGitDirPath(Path.GetRelativePath(gitDir, e.FullPath)));
        watcher.Changed += (_, e) => Notify(RepoChangeClassifier.ClassifyGitDirPath(Path.GetRelativePath(gitDir, e.FullPath)));
        watcher.Deleted += (_, e) => Notify(RepoChangeClassifier.ClassifyGitDirPath(Path.GetRelativePath(gitDir, e.FullPath)));
        watcher.Renamed += (_, e) => Notify(
            RepoChangeClassifier.ClassifyGitDirPath(Path.GetRelativePath(gitDir, e.OldFullPath))
            | RepoChangeClassifier.ClassifyGitDirPath(Path.GetRelativePath(gitDir, e.FullPath)));
        Start(watcher);
    }

    private FileSystemWatcher CreateWatcher(string path)
    {
        var watcher = new FileSystemWatcher(path)
        {
            IncludeSubdirectories = true,
            InternalBufferSize = WatcherBufferSize,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
        };

        watcher.Error += (_, _) => Notify(RepoChangeFlags.All);
        return watcher;
    }

    private void Start(FileSystemWatcher watcher)
    {
        watchers.Add(watcher);
        watcher.EnableRaisingEvents = true;
    }

    private void ScheduleFlush()
    {
        lock (gate)
        {
            // An immediate flush is already on its way and will carry these flags too.
            if (disposed || immediate)
            {
                return;
            }

            long now = Stopwatch.GetTimestamp();
            firstEventTimestamp ??= now;
            TimeSpan waited = Stopwatch.GetElapsedTime(firstEventTimestamp.Value, now);
            TimeSpan remainingWait = MaxWait - waited;
            TimeSpan due = debounce < remainingWait ? debounce : remainingWait;
            timer.Change(due < TimeSpan.Zero ? TimeSpan.Zero : due, Timeout.InfiniteTimeSpan);
        }
    }

    private void Flush()
    {
        RepoChangeFlags flags;

        lock (gate)
        {
            if (disposed)
            {
                return;
            }

            flags = (RepoChangeFlags)Interlocked.Exchange(ref pending, 0);
            firstEventTimestamp = null;
            immediate = false;
        }

        if (flags != RepoChangeFlags.None)
        {
            Changed?.Invoke(this, new RepoChangedEventArgs(flags));
        }
    }

    private static bool IsUnder(string path, string root)
    {
        string prefix = Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }
}
