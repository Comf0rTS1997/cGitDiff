namespace cGitDiff.Core.Rebase;

/// <summary>What the app shows when git asks for the todo list or a commit message; each method returns null when the user cancels.</summary>
public interface IRebaseEditorResponder
{
    /// <summary>Lets the user reorder the commits and pick an action for each; the result is the list to run.</summary>
    Task<IReadOnlyList<RebaseTodoLine>?> EditTodoAsync(IReadOnlyList<RebaseTodoLine> todo, CancellationToken cancellationToken);

    /// <summary>Lets the user write a commit message that no row of the todo list already holds, such as the joined message of a squash.</summary>
    Task<string?> EditMessageAsync(string message, CancellationToken cancellationToken);
}
