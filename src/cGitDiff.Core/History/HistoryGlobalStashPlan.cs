using System.Collections.Immutable;
using cGitDiff.Core.Git;
using cGitDiff.Core.Stash;

namespace cGitDiff.Core.History;

/// <summary>The stashes of a repository as the map sees them: each one is a node that sits beside its base commit, and its index and untracked commits stay hidden.</summary>
public sealed class HistoryGlobalStashPlan
{
    private const string OnPrefix = "on ";
    private const string DetachedBranch = "(no branch)";
    private const char BranchEnd = ':';

    public static HistoryGlobalStashPlan Empty { get; } = new([], []);

    public HistoryGlobalStashPlan(IReadOnlyList<HistoryCommitHeader> headers, IReadOnlyList<StashEntry> entries)
    {
        Headers = headers;
        Entries = entries;
    }

    /// <summary>The stash commits, newest stash first, with their parents cut down to the base commit.</summary>
    public IReadOnlyList<HistoryCommitHeader> Headers { get; }

    public IReadOnlyList<StashEntry> Entries { get; }

    /// <summary>The commits git lists for the stash that the map never shows: the stash itself is re-inserted, and its index and untracked parents are dropped.</summary>
    public HashSet<GitObjectId> SkippedIds { get; } = [];

    /// <summary>The number of tracked files each stash changed, read once with the stash list.</summary>
    public Dictionary<GitObjectId, int> FileCounts { get; } = [];

    public static HistoryGlobalStashPlan FromHeaders(IReadOnlyList<HistoryCommitHeader> reflogHeaders)
    {
        var headers = new List<HistoryCommitHeader>(reflogHeaders.Count);
        var entries = new List<StashEntry>(reflogHeaders.Count);
        var skipped = new List<GitObjectId>();

        var seen = new HashSet<GitObjectId>();

        for (int index = 0; index < reflogHeaders.Count; index++)
        {
            HistoryCommitHeader header = reflogHeaders[index];
            skipped.Add(header.Id);
            skipped.AddRange(header.Parents.Skip(1));

            if (header.Parents.IsDefaultOrEmpty || !seen.Add(header.Id))
            {
                continue;
            }

            headers.Add(header with { Parents = ImmutableArray.Create(header.Parents[0]) });
            entries.Add(new StashEntry(index, header.Id, header.Subject, BranchOf(header.Subject), header.CommitterTime));
        }

        var plan = new HistoryGlobalStashPlan(headers, entries);
        plan.SkippedIds.UnionWith(skipped);
        return plan;
    }

    private static string? BranchOf(string message)
    {
        int on = message.IndexOf(OnPrefix, StringComparison.OrdinalIgnoreCase);

        if (on < 0)
        {
            return null;
        }

        int start = on + OnPrefix.Length;
        int end = message.IndexOf(BranchEnd, start);

        if (end < 0)
        {
            return null;
        }

        string branch = message[start..end];
        return branch == DetachedBranch ? null : branch;
    }
}
