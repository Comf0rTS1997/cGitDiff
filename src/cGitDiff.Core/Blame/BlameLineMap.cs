using cGitDiff.Core.Git;

namespace cGitDiff.Core.Blame;

/// <summary>Maps each line of the blamed file to its chunk as the incremental stream fills it in; lines are 1-based.</summary>
public sealed class BlameLineMap
{
    private readonly BlameChunk?[] lines;
    private readonly Dictionary<GitObjectId, BlameCommit> commits = new();
    private Dictionary<GitObjectId, int>? buckets;

    public BlameLineMap(int lineCount)
    {
        lines = new BlameChunk?[Math.Max(0, lineCount)];
    }

    public int LineCount => lines.Length;

    public int AnnotatedCount { get; private set; }

    public bool IsComplete => AnnotatedCount == lines.Length;

    /// <summary>Grows with every applied batch so a view can tell its drawing is out of date.</summary>
    public int Version { get; private set; }

    public void Apply(IReadOnlyList<BlameChunk> chunks)
    {
        foreach (BlameChunk chunk in chunks)
        {
            if (commits.TryAdd(chunk.Commit.Id, chunk.Commit))
            {
                buckets = null;
            }

            int last = Math.Min(chunk.LastLine, lines.Length);

            for (int line = Math.Max(chunk.FinalLine, 1); line <= last; line++)
            {
                AnnotatedCount += lines[line - 1] is null ? 1 : 0;
                lines[line - 1] = chunk;
            }
        }

        Version++;
    }

    public BlameChunk? ChunkAt(int line)
    {
        return line >= 1 && line <= lines.Length ? lines[line - 1] : null;
    }

    public BlameCommit? CommitAt(int line)
    {
        return ChunkAt(line)?.Commit;
    }

    /// <summary>True when the line is the first of a run of lines from one commit, which is where the gutter prints its label.</summary>
    public bool IsBlockStart(int line)
    {
        BlameCommit? commit = CommitAt(line);
        return commit is not null && (line == 1 || CommitAt(line - 1)?.Id != commit.Id);
    }

    /// <summary>The heat step of the commit, 0 for the newest and BlameAgeBuckets.BucketCount - 1 for the oldest.</summary>
    public int AgeBucketOf(BlameCommit commit)
    {
        buckets ??= BlameAgeBuckets.Compute(commits.Values);
        return buckets.TryGetValue(commit.Id, out int bucket) ? bucket : BlameAgeBuckets.BucketCount - 1;
    }
}
