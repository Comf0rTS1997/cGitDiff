using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Submodule;

/// <summary>Lists, initializes and updates the submodules of a repository.</summary>
public interface ISubmoduleService
{
    /// <summary>The submodules in .gitmodules order of path; empty without a .gitmodules file, and then no git process runs.</summary>
    Task<IReadOnlyList<SubmoduleInfo>> ListAsync(RepoContext repo, CancellationToken cancellationToken);

    /// <summary>Runs git submodule update --recursive, with --init when asked; a null path means every submodule.</summary>
    Task UpdateAsync(RepoContext repo, string? relativePath, bool initialize, IProgress<GitProgress> progress, CancellationToken cancellationToken);
}
