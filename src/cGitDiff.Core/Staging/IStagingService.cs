using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Staging;

/// <summary>Stages, unstages, discards and cleans; path lists may hold thousands of entries and go to git on stdin, not argv.</summary>
public interface IStagingService
{
    Task StageAsync(RepoContext repo, IReadOnlyList<string> paths, CancellationToken cancellationToken);

    Task UnstageAsync(RepoContext repo, IReadOnlyList<string> paths, CancellationToken cancellationToken);

    Task StageAllAsync(RepoContext repo, CancellationToken cancellationToken);

    /// <summary>Unstages everything except conflicted paths, which stay unmerged.</summary>
    Task UnstageAllAsync(RepoContext repo, CancellationToken cancellationToken);

    /// <summary>Restores the paths from the index; untracked paths are deleted.</summary>
    Task DiscardAsync(RepoContext repo, IReadOnlyList<string> paths, CancellationToken cancellationToken);

    /// <summary>Discards every unstaged change of tracked files and leaves untracked files and conflicts alone.</summary>
    Task DiscardAllUnstagedAsync(RepoContext repo, CancellationToken cancellationToken);

    /// <summary>Applies patch text via stdin; reverse unapplies it, so (WorkingTree, reverse) discards a hunk and (Index, reverse) unstages one.</summary>
    Task ApplyPatchAsync(RepoContext repo, string patch, StagingPatchApplyTarget target, bool reverse, CancellationToken cancellationToken);

    /// <summary>Lists what `git clean` would remove, as a dry run.</summary>
    Task<IReadOnlyList<string>> PreviewCleanAsync(RepoContext repo, StagingCleanOptions options, CancellationToken cancellationToken);

    /// <summary>Removes exactly the given previously previewed paths, which were previewed without ignored files.</summary>
    Task CleanAsync(RepoContext repo, IReadOnlyList<string> paths, CancellationToken cancellationToken);

    /// <summary>Removes exactly the given previously previewed paths; the options must be the ones the preview used.</summary>
    Task CleanAsync(RepoContext repo, IReadOnlyList<string> paths, StagingCleanOptions options, CancellationToken cancellationToken);

    /// <summary>Appends a pattern to the .gitignore of the worktree.</summary>
    Task AddIgnorePatternAsync(RepoContext repo, string pattern, CancellationToken cancellationToken);

    /// <summary>Appends a pattern to the chosen ignore file and creates the file when it is missing.</summary>
    Task AddIgnorePatternAsync(RepoContext repo, string pattern, StagingIgnoreTarget target, CancellationToken cancellationToken);
}
