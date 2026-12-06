namespace cGitDiff.Core.Merge;

/// <summary>How a multi-step git operation ended; Stopped means it waits for the user, so read the RepoState next.</summary>
public enum MergeOperationOutcome
{
    Completed,
    Stopped,
    NothingToDo,
}
