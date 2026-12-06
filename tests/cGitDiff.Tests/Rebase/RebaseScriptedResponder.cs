using cGitDiff.Core.Rebase;

namespace cGitDiff.Tests.Rebase;

/// <summary>A stand-in for the dialogs: answers the todo list and the messages from the functions a test gives it.</summary>
public sealed class RebaseScriptedResponder : IRebaseEditorResponder
{
    private readonly Func<IReadOnlyList<RebaseTodoLine>, IReadOnlyList<RebaseTodoLine>?> editTodo;
    private readonly Func<string, string?> editMessage;

    public RebaseScriptedResponder(Func<IReadOnlyList<RebaseTodoLine>, IReadOnlyList<RebaseTodoLine>?> editTodo, Func<string, string?> editMessage)
    {
        this.editTodo = editTodo;
        this.editMessage = editMessage;
    }

    public List<IReadOnlyList<RebaseTodoLine>> TodosSeen { get; } = [];

    public List<string> MessagesSeen { get; } = [];

    public Task<IReadOnlyList<RebaseTodoLine>?> EditTodoAsync(IReadOnlyList<RebaseTodoLine> todo, CancellationToken cancellationToken)
    {
        TodosSeen.Add(todo);
        return Task.FromResult(editTodo(todo));
    }

    public Task<string?> EditMessageAsync(string message, CancellationToken cancellationToken)
    {
        MessagesSeen.Add(message);
        return Task.FromResult(editMessage(message));
    }

    public static RebaseScriptedResponder KeepEverything()
    {
        return new RebaseScriptedResponder(todo => todo, message => message);
    }
}
