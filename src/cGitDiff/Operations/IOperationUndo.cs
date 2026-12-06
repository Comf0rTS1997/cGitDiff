namespace cGitDiff.Operations;

/// <summary>Undoes the last operation the window ran; the toast after a merge or rebase offers it.</summary>
public interface IOperationUndo
{
    Task UndoLastAsync();
}
