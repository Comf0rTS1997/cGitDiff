using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Diff;

/// <summary>Reads change lists, file diffs and file contents.</summary>
public interface IDiffService
{
    /// <summary>Lists the files that differ between the two sides of the target.</summary>
    Task<IReadOnlyList<DiffFileChange>> GetChangesAsync(RepoContext repo, DiffTarget target, CancellationToken cancellationToken);

    /// <summary>Diffs one file; an untracked path under WorkingTreeVsIndex is shown as all added.</summary>
    Task<DiffFile> GetFileDiffAsync(RepoContext repo, DiffTarget target, string path, DiffOptions options, CancellationToken cancellationToken);

    /// <summary>Diffs one file that may have been renamed, so the rename is found; oldPath is null when the file was not renamed.</summary>
    Task<DiffFile> GetFileDiffAsync(RepoContext repo, DiffTarget target, string path, string? oldPath, DiffOptions options, CancellationToken cancellationToken)
    {
        return GetFileDiffAsync(repo, target, path, options, cancellationToken);
    }

    /// <summary>Reads a file at a revision, or the index copy when rev is empty, or the disk copy for DiffRevisions.WorkingTree; an LFS pointer is replaced by the real content.</summary>
    Task<byte[]> GetBlobAsync(RepoContext repo, string rev, string path, CancellationToken cancellationToken);
}
