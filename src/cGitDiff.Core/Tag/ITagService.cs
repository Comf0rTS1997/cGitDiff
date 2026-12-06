using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Tag;

/// <summary>Creates, deletes and pushes tags.</summary>
public interface ITagService
{
    Task CreateLightweightAsync(RepoContext repo, string name, string target, CancellationToken cancellationToken);

    Task CreateAnnotatedAsync(RepoContext repo, string name, string target, string message, CancellationToken cancellationToken);

    Task DeleteAsync(RepoContext repo, string name, CancellationToken cancellationToken);

    Task PushAsync(RepoContext repo, string remote, string name, IProgress<GitProgress>? progress, CancellationToken cancellationToken);

    Task DeleteRemoteAsync(RepoContext repo, string remote, string name, CancellationToken cancellationToken);
}
