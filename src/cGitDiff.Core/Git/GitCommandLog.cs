namespace cGitDiff.Core.Git;

/// <summary>A thread-safe ring of the git commands the app ran, capped by entry count and by the memory their texts hold.</summary>
public sealed class GitCommandLog
{
    public const int DefaultCapacity = 2000;
    public const int StdoutPreviewLimit = 16 * 1024;
    public const int StderrLimit = 32 * 1024;
    public const long DefaultByteBudget = 8L * 1024 * 1024;

    private readonly Queue<GitCommandLogEntry> entries = new();
    private readonly object gate = new();
    private readonly int capacity;
    private readonly long byteBudget;
    private long nextId;
    private long retainedBytes;
    private int failedCount;

    public GitCommandLog()
        : this(DefaultCapacity, DefaultByteBudget)
    {
    }

    public GitCommandLog(int capacity)
        : this(capacity, DefaultByteBudget)
    {
    }

    public GitCommandLog(int capacity, long byteBudget)
    {
        this.capacity = capacity;
        this.byteBudget = byteBudget;
    }

    public event EventHandler<GitCommandLogEntry>? EntryAdded;

    public int FailedCount
    {
        get
        {
            lock (gate)
            {
                return failedCount;
            }
        }
    }

    public IReadOnlyList<GitCommandLogEntry> Entries
    {
        get
        {
            lock (gate)
            {
                return entries.ToArray();
            }
        }
    }

    public GitCommandLogEntry Add(GitCommandLogEntry draft)
    {
        GitCommandLogEntry entry;

        lock (gate)
        {
            entry = draft with { Id = ++nextId };
            entries.Enqueue(entry);
            retainedBytes += entry.ApproximateBytes;

            while (entries.Count > 1 && (entries.Count > capacity || retainedBytes > byteBudget))
            {
                retainedBytes -= entries.Dequeue().ApproximateBytes;
            }

            if (entry.Failed)
            {
                failedCount++;
            }
        }

        EntryAdded?.Invoke(this, entry);
        return entry;
    }

    public void AcknowledgeFailures()
    {
        lock (gate)
        {
            failedCount = 0;
        }
    }

    public void Clear()
    {
        lock (gate)
        {
            entries.Clear();
            retainedBytes = 0;
            failedCount = 0;
        }
    }
}
