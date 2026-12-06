using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Lfs;

/// <summary>Fetches the locks of a repository; a server failure comes back as a snapshot with an error.</summary>
internal interface ILfsLockReader
{
    Task<LfsLockSnapshot> ReadAsync(RepoContext repo, CancellationToken cancellationToken);
}
