namespace cGitDiff.Core.Repo;

/// <summary>Writes the per-repository default branch setting; reading it comes with the refs, in RepoRefs.</summary>
public interface IRepoDefaultBranchService
{
    /// <summary>Names a branch, short and local or remote such as develop or origin/develop, as the default of the repository.</summary>
    Task SetAsync(RepoContext repo, string branchName, CancellationToken cancellationToken);

    /// <summary>Goes back to Auto by removing the setting.</summary>
    Task ResetToAutoAsync(RepoContext repo, CancellationToken cancellationToken);
}
