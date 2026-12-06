using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;

namespace cGitDiff.Shell;

/// <summary>What the command bar, state bar and status bar show about the focused worktree, read together so they never disagree.</summary>
public sealed record ShellRepoSnapshot(
    RepoContext? Repo,
    string? Branch,
    string? Upstream,
    int Ahead,
    int Behind,
    int ChangeCount,
    IReadOnlyList<string> ConflictPaths,
    RepoState State,
    HistoryCommitHeader? Head,
    IReadOnlyList<string> Remotes)
{
    private const string RemoteSeparator = "/";

    private static readonly RepoState NoState = new(RepoStateKind.None, false, 0, 0, new RepoHeadInfo(null, GitObjectId.Empty), null, GitObjectId.Empty);

    public static ShellRepoSnapshot Empty { get; } = new(null, null, null, 0, 0, 0, [], NoState, null, []);

    public bool HasRepo => Repo is not null;

    public bool HasUpstream => Upstream is not null;

    /// <summary>The branch has an upstream setting, but the branch it names is gone from the server, so there is nothing to pull.</summary>
    public bool UpstreamGone { get; init; }

    public bool IsDetached => HasRepo && Branch is null;

    public bool HasRemote => Remotes.Count > 0;

    /// <summary>What git holds about the unfinished operation: the rebased branch, the commit it stopped on, the merge head.</summary>
    public RepoOperationDetails Operation { get; init; } = RepoOperationDetails.None;

    /// <summary>The worktree is locked, which keeps git from pruning or removing it.</summary>
    public bool IsLocked { get; init; }

    /// <summary>Why it was locked; empty when the lock has no reason.</summary>
    public string LockReason { get; init; } = string.Empty;

    public bool HasConflicts => ConflictPaths.Count > 0;

    /// <summary>The remote that holds the upstream, or the first remote when the branch is not published yet.</summary>
    public string? PushRemote
    {
        get
        {
            if (Upstream is null)
            {
                return Remotes.FirstOrDefault();
            }

            var owner = Remotes.FirstOrDefault(remote => Upstream.StartsWith(remote + RemoteSeparator, StringComparison.Ordinal));
            return owner ?? Remotes.FirstOrDefault();
        }
    }
}
