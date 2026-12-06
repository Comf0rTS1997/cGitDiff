using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Lfs;

/// <summary>Tells the Changes and Diff views which paths are LFS tracked or locked.</summary>
public interface ILfsMarkProvider
{
    /// <summary>Returns a mark for each path that is LFS tracked or locked; other paths are left out of the map.</summary>
    Task<IReadOnlyDictionary<string, LfsMark>> GetMarksAsync(RepoContext repo, IReadOnlyList<string> paths, CancellationToken cancellationToken);
}
