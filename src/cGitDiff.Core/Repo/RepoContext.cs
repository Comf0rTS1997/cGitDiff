using cGitDiff.Core.Git;

namespace cGitDiff.Core.Repo;

/// <summary>Where one worktree of a repository lives; equality is by worktree and git dir, ignoring path case.</summary>
public sealed record RepoContext(string WorktreeRoot, string GitDir, string CommonDir, bool IsMainWorktree, string DisplayName)
{
    public GitRequest ReadRequest(params string[] args)
    {
        return GitRequest.Read(WorktreeRoot, args);
    }

    public GitRequest WriteRequest(params string[] args)
    {
        return GitRequest.Write(WorktreeRoot, args);
    }

    public bool Equals(RepoContext? other)
    {
        return other is not null
            && string.Equals(WorktreeRoot, other.WorktreeRoot, StringComparison.OrdinalIgnoreCase)
            && string.Equals(GitDir, other.GitDir, StringComparison.OrdinalIgnoreCase);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(
            StringComparer.OrdinalIgnoreCase.GetHashCode(WorktreeRoot),
            StringComparer.OrdinalIgnoreCase.GetHashCode(GitDir));
    }
}
