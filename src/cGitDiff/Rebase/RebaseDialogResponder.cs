using cGitDiff.Core.Rebase;
using cGitDiff.Dialogs;
using cGitDiff.Platform;

namespace cGitDiff.Rebase;

/// <summary>Shows the rebase editor and the message editor in the window that started the rebase, while git waits for the answer.</summary>
public sealed class RebaseDialogResponder : IRebaseEditorResponder
{
    public const string DefaultTitle = "Interactive rebase";

    private const string TodoConfirm = "Start rebase";
    private const string MessageTitle = "Commit message";
    private const string MessageConfirm = "Use message";
    private const string CancelText = "Cancel";

    private readonly IDialogService dialogs;
    private readonly IPlatformUiDispatcher dispatcher;
    private readonly IRebaseTodoService todos;
    private readonly Func<string, Task<string>> messageLoader;
    private readonly string todoTitle;

    public RebaseDialogResponder(IDialogService dialogs, IPlatformUiDispatcher dispatcher, IRebaseTodoService todos, Func<string, Task<string>> messageLoader, string todoTitle)
    {
        this.todoTitle = todoTitle;
        this.dialogs = dialogs;
        this.dispatcher = dispatcher;
        this.todos = todos;
        this.messageLoader = messageLoader;
    }

    public Task<IReadOnlyList<RebaseTodoLine>?> EditTodoAsync(IReadOnlyList<RebaseTodoLine> todo, CancellationToken cancellationToken)
    {
        return OnUiThreadAsync(async () =>
        {
            var model = new RebaseTodoDialogViewModel(todo, todos, messageLoader);
            var confirmed = await dialogs.ShowCustomAsync(new CustomDialogRequest(todoTitle, model, TodoConfirm, CancelText));
            return confirmed ? model.ToLines() : null;
        });
    }

    public Task<string?> EditMessageAsync(string message, CancellationToken cancellationToken)
    {
        return OnUiThreadAsync(async () =>
        {
            var model = new RebaseMessageDialogViewModel(message);
            var confirmed = await dialogs.ShowCustomAsync(new CustomDialogRequest(MessageTitle, model, MessageConfirm, CancelText));
            return confirmed ? model.Text : null;
        });
    }

    /// <summary>The editor handshake arrives on a pool thread, but dialogs belong to the UI thread.</summary>
    private Task<T?> OnUiThreadAsync<T>(Func<Task<T?>> work)
    {
        var completion = new TaskCompletionSource<T?>(TaskCreationOptions.RunContinuationsAsynchronously);
        dispatcher.Post(() => Forward(work, completion));
        return completion.Task;
    }

    private static void Forward<T>(Func<Task<T?>> work, TaskCompletionSource<T?> completion)
    {
        try
        {
            work().ContinueWith(
                task =>
                {
                    if (task.IsFaulted)
                    {
                        completion.SetException(task.Exception!.InnerExceptions);
                    }
                    else if (task.IsCanceled)
                    {
                        completion.SetCanceled();
                    }
                    else
                    {
                        completion.SetResult(task.Result);
                    }
                },
                TaskScheduler.Default);
        }
        catch (Exception exception)
        {
            // Starting the dialog threw before it returned a task; the waiting handshake gets the same exception.
            completion.SetException(exception);
        }
    }
}
