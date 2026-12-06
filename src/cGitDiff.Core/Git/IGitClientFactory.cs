using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Git;

/// <summary>Hands out one git client per repository common dir.</summary>
public interface IGitClientFactory
{
    /// <summary>A client shared by every worktree of the repository.</summary>
    IGitClient For(RepoContext repo);

    /// <summary>A client for commands that run before any repository is known, such as rev-parse, clone and init.</summary>
    IGitClient Unscoped { get; }
}
