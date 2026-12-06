using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Commit;

/// <summary>Creates commits.</summary>
public interface ICommitService
{
    /// <summary>Commits what is staged; throws a GitError with a plain message when there is nothing to commit.</summary>
    Task<CommitResult> CommitAsync(RepoContext repo, CommitRequest request, CancellationToken cancellationToken);

    /// <summary>Returns the full message of HEAD, or null when the branch has no commits yet.</summary>
    Task<string?> GetLastCommitMessageAsync(RepoContext repo, CancellationToken cancellationToken);

    /// <summary>Returns the message git prepared for the commit that ends a merge or squash, without comment lines, or null when there is none.</summary>
    Task<string?> GetPendingMessageAsync(RepoContext repo, CancellationToken cancellationToken);
}
