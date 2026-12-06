using cGitDiff.Core.Status;

namespace cGitDiff.Changes;

/// <summary>Settings of the Changes page; the splitter width per worktree lives in view state, not here.</summary>
public sealed record ChangesSettings
{
    public ChangesCommitMode CommitMode { get; init; } = ChangesCommitMode.Commit;

    public bool ShowAsTree { get; init; }

    /// <summary>How untracked files are listed; All shows each file, Normal shows an untracked folder as one row.</summary>
    public StatusUntrackedMode Untracked { get; init; } = StatusUntrackedMode.All;
}

/// <summary>What the commit split button does when pressed.</summary>
public enum ChangesCommitMode
{
    Commit,
    CommitAndPush,
}
