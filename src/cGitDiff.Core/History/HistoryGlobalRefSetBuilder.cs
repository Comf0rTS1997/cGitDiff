using System.Collections.Immutable;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;

namespace cGitDiff.Core.History;

/// <summary>Turns the refs of a repository into the set the Global map works from.</summary>
public static class HistoryGlobalRefSetBuilder
{
    /// <summary>Builds the set from every tip commit and a way to get the pills of one; the caller owns how pills are folded and named.</summary>
    public static HistoryGlobalRefSet Build(
        RepoRefs refs,
        IEnumerable<GitObjectId> tips,
        Func<GitObjectId, IReadOnlyList<HistoryGlobalPill>> pillsOf,
        IReadOnlyList<StashEntry> stashes)
    {
        var tipIds = new HashSet<GitObjectId>(tips);
        var pills = new Dictionary<GitObjectId, ImmutableArray<HistoryGlobalPill>>();

        foreach (GitObjectId tip in tipIds)
        {
            IReadOnlyList<HistoryGlobalPill> list = pillsOf(tip);

            if (list.Count > 0)
            {
                pills[tip] = [.. list];
            }
        }

        return new HistoryGlobalRefSet(refs.Head.Id, DefaultTipOf(refs), tipIds, pills, stashes);
    }

    /// <summary>The tips of everything a plain read of the refs reaches: branches, remote branches, tags and HEAD.</summary>
    public static IEnumerable<GitObjectId> TipsOf(RepoRefs refs)
    {
        return refs.Branches.Select(branch => branch.Id)
            .Concat(refs.RemoteBranches.Select(branch => branch.Id))
            .Concat(refs.Tags.Select(tag => tag.CommitId))
            .Append(refs.Head.Id)
            .Where(id => !id.IsEmpty);
    }

    /// <summary>The pills a host without worktree knowledge draws: one per branch, remote branch and tag.</summary>
    public static IReadOnlyList<HistoryGlobalPill> SimplePillsOf(RepoRefs refs, GitObjectId id)
    {
        var pills = new List<HistoryGlobalPill>();

        foreach (LocalBranchInfo branch in refs.Branches.Where(branch => branch.Id == id))
        {
            bool isCurrent = branch.Name == refs.Head.BranchName;
            pills.Add(new HistoryGlobalPill(isCurrent ? HistoryGlobalPillKind.CurrentBranch : HistoryGlobalPillKind.LocalBranch, branch.Name, branch.Name, branch.Name));
        }

        pills.AddRange(refs.RemoteBranches.Where(branch => branch.Id == id).Select(branch => new HistoryGlobalPill(HistoryGlobalPillKind.RemoteBranch, branch.Name, branch.Name, branch.Name)));
        pills.AddRange(refs.Tags.Where(tag => tag.CommitId == id).Select(tag => new HistoryGlobalPill(HistoryGlobalPillKind.Tag, tag.Name, tag.Name, tag.Name)));
        return pills;
    }

    /// <summary>The short name of the default branch, by the one rule of the repository refs; null when there is none.</summary>
    public static string? DefaultBranchNameOf(RepoRefs refs)
    {
        string? full = RepoDefaultBranch.Resolve(refs);
        return full is null ? null : RepoDefaultBranch.ShortNameOf(full);
    }

    /// <summary>The commit of the default branch, by the one rule of the repository refs.</summary>
    public static GitObjectId DefaultTipOf(RepoRefs refs)
    {
        return RepoDefaultBranch.TipOf(refs);
    }
}
