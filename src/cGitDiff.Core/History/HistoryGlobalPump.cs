using System.Collections.Immutable;
using cGitDiff.Core.Git;

namespace cGitDiff.Core.History;

/// <summary>Feeds a log stream into a layout in batches, and slips the stash nodes and the uncommitted node in right before the commits they hang on.</summary>
public sealed class HistoryGlobalPump
{
    private const string UncommittedSubject = "Uncommitted changes";

    private readonly HistoryGlobalLayout layout;
    private readonly HashSet<GitObjectId> skipped;
    private readonly Dictionary<GitObjectId, List<HistoryCommitHeader>> stashesByBase = [];
    private readonly List<HistoryCommitHeader> pending = new(HistoryCommitBatch.BatchSize);
    private readonly GitObjectId headId;
    private HistoryCommitHeader? uncommitted;

    public HistoryGlobalPump(HistoryGlobalLayout layout, HistoryGlobalStashPlan stashes)
    {
        this.layout = layout;
        skipped = stashes.SkippedIds;
        headId = layout.Refs.HeadId;
        uncommitted = headId.IsEmpty ? null : CreateUncommittedHeader(headId);

        foreach (HistoryCommitHeader stash in stashes.Headers)
        {
            AddStash(stash);
        }
    }

    /// <summary>Takes one commit of the stream; the layout gets it when a batch is full.</summary>
    public void Add(HistoryCommitHeader header)
    {
        if (skipped.Contains(header.Id))
        {
            return;
        }

        if (stashesByBase.Remove(header.Id, out List<HistoryCommitHeader>? stashes))
        {
            pending.AddRange(stashes);
        }

        if (uncommitted is not null && header.Id == headId)
        {
            pending.Add(uncommitted);
            uncommitted = null;
        }

        pending.Add(header);

        if (pending.Count >= HistoryCommitBatch.BatchSize)
        {
            Flush();
        }
    }

    /// <summary>Appends what is left, including stashes whose base never showed up, and marks the layout complete.</summary>
    public void Finish()
    {
        foreach (List<HistoryCommitHeader> stashes in stashesByBase.Values)
        {
            pending.AddRange(stashes);
        }

        stashesByBase.Clear();
        Flush();
        layout.MarkComplete();
    }

    private void AddStash(HistoryCommitHeader stash)
    {
        GitObjectId baseId = stash.Parents[0];

        if (!stashesByBase.TryGetValue(baseId, out List<HistoryCommitHeader>? list))
        {
            list = [];
            stashesByBase[baseId] = list;
        }

        list.Add(stash);
    }

    private void Flush()
    {
        if (pending.Count == 0)
        {
            return;
        }

        layout.Append(pending.ToArray());
        pending.Clear();
    }

    private static HistoryCommitHeader CreateUncommittedHeader(GitObjectId parent)
    {
        return new HistoryCommitHeader(HistoryGlobalIds.Uncommitted, ImmutableArray.Create(parent), string.Empty, string.Empty, string.Empty, string.Empty, 0, 0, UncommittedSubject);
    }
}
