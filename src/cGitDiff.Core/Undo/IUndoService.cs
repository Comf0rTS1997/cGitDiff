using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Undo;

/// <summary>Undoes the last commit, amend, reset, merge, rebase or branch delete using the reflog.</summary>
public interface IUndoService
{
    /// <summary>Returns the plan for the last operation, or null when there is nothing safe to undo.</summary>
    Task<UndoPlan?> GetPlanAsync(RepoContext repo, CancellationToken cancellationToken);

    Task UndoAsync(RepoContext repo, UndoPlan plan, CancellationToken cancellationToken);
}
