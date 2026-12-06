using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Conflict;

/// <summary>Lists, reads and resolves the conflicted files of a worktree.</summary>
public interface IConflictService
{
    Task<IReadOnlyList<ConflictFileEntry>> ListAsync(RepoContext repo, CancellationToken cancellationToken);

    /// <summary>Reads the three stages and the working file; the kind is None when the path is no longer in conflict.</summary>
    Task<ConflictFileContent> ReadAsync(RepoContext repo, string path, CancellationToken cancellationToken);

    /// <summary>Writes the resolved text to the working file and stages it.</summary>
    Task MarkResolvedAsync(RepoContext repo, string path, string resolvedText, CancellationToken cancellationToken);

    /// <summary>Takes one side of the whole file and stages it.</summary>
    Task TakeAsync(RepoContext repo, string path, ConflictSide side, CancellationToken cancellationToken);

    /// <summary>Resolves a delete or add conflict by keeping the file that is on disk.</summary>
    Task KeepAsync(RepoContext repo, string path, CancellationToken cancellationToken);

    /// <summary>Resolves a delete or add conflict by removing the file.</summary>
    Task DeleteAsync(RepoContext repo, string path, CancellationToken cancellationToken);

    /// <summary>Runs a merge tool for the path and waits for it; a null tool means the one set in git, and git stages the file when the tool reports success.</summary>
    Task LaunchMergeToolAsync(RepoContext repo, string path, string? tool, CancellationToken cancellationToken);
}
