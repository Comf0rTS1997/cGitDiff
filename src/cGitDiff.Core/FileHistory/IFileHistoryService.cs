using cGitDiff.Core.Repo;

namespace cGitDiff.Core.FileHistory;

/// <summary>Lists the commits that changed one file, following it across renames.</summary>
public interface IFileHistoryService
{
    /// <summary>Streams the commits newest first from the revision, or from HEAD when it is null; throws RevisionNotFoundException for a revision that does not resolve.</summary>
    IAsyncEnumerable<FileHistoryBatch> StreamAsync(RepoContext repo, string path, string? revision, CancellationToken cancellationToken);
}
