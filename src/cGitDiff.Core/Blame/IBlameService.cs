using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Blame;

/// <summary>Annotates the lines of a file with the commits that introduced them.</summary>
public interface IBlameService
{
    /// <summary>Streams the annotations in batches while git is still working; throws RevisionNotFoundException for a revision that does not resolve.</summary>
    IAsyncEnumerable<BlameBatch> StreamAsync(RepoContext repo, BlameRequest request, CancellationToken cancellationToken);

    /// <summary>Reads the text that the blame lines refer to: the working copy for a null revision, otherwise the file at that revision with LFS content resolved.</summary>
    Task<BlameText> ReadTextAsync(RepoContext repo, string? revision, string path, CancellationToken cancellationToken);

    /// <summary>Lists the paths of the files at a revision, or the tracked files of the working copy for a null revision; throws BlameRevisionNotFoundException for a revision that does not resolve.</summary>
    Task<IReadOnlyList<string>> ListFilesAsync(RepoContext repo, string? revision, CancellationToken cancellationToken);
}
