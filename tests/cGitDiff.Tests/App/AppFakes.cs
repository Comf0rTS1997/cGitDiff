using System.ComponentModel;
using System.Windows.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;
using cGitDiff.Dialogs;
using cGitDiff.Operations;
using cGitDiff.Platform;
using cGitDiff.RichText;
using cGitDiff.Shell;
using cGitDiff.Toasts;
using cGitDiff.Workspace;
using Wpf.Ui.Controls;

namespace cGitDiff.Tests.App;

/// <summary>Runs everything inline, as if every caller were already on the UI thread.</summary>
public sealed class FakeUiDispatcher : IPlatformUiDispatcher
{
    public bool CheckAccess() => true;

    public void Post(Action action) => action();

    public Task InvokeAsync(Action action)
    {
        action();
        return Task.CompletedTask;
    }

    public Task YieldAsync() => Task.CompletedTask;
}

public sealed class FakeClipboard : IPlatformClipboardService
{
    public List<string> Copied { get; } = [];

    public void SetText(string text) => Copied.Add(text);
}

public sealed class FakeToastService : IToastService
{
    public List<(ToastKind Kind, string Text)> Toasts { get; } = [];

    public List<(ToastKind Kind, string Text, ToastAction Action)> ActionToasts { get; } = [];

    public void AttachHost(SnackbarPresenter presenter)
    {
    }

    public List<(ToastKind Kind, RichTextLine Text)> RichToasts { get; } = [];

    public void Show(ToastKind kind, RichTextLine text)
    {
        RichToasts.Add((kind, text));
        Toasts.Add((kind, text.ToPlain()));
    }

    public void Show(ToastKind kind, RichTextLine text, ToastAction action) => ActionToasts.Add((kind, text.ToPlain(), action));
}

/// <summary>Records the dialogs it was asked to show and answers from the queued results.</summary>
public sealed class FakeDialogService : IDialogService
{
    public List<ConfirmDialogRequest> Confirms { get; } = [];

    public List<DangerDialogRequest> Dangers { get; } = [];

    public List<ErrorDialogRequest> Errors { get; } = [];

    public List<CustomDialogRequest> Customs { get; } = [];

    /// <summary>Runs when a custom dialog opens, so a test can fill in its fields before it is confirmed.</summary>
    public Action<CustomDialogRequest>? OnCustom { get; set; }

    public bool CustomResult { get; set; } = true;

    public bool ConfirmResult { get; set; } = true;

    public bool DangerResult { get; set; } = true;

    public void AttachHost(ContentDialogHost host)
    {
    }

    public Task<bool> ConfirmAsync(ConfirmDialogRequest request)
    {
        Confirms.Add(request);
        return Task.FromResult(ConfirmResult);
    }

    public Task<bool> ConfirmDangerAsync(DangerDialogRequest request)
    {
        Dangers.Add(request);
        return Task.FromResult(DangerResult);
    }

    /// <summary>Runs when an error dialog opens, so a test can look at the state of the window behind it.</summary>
    public Action<ErrorDialogRequest>? OnError { get; set; }

    public Task ShowErrorAsync(ErrorDialogRequest request)
    {
        Errors.Add(request);
        OnError?.Invoke(request);
        return Task.CompletedTask;
    }

    public Task<string?> PromptTextAsync(PromptDialogRequest request) => Task.FromResult<string?>(request.InitialText);

    public Task<int?> ChooseAsync(ChoiceDialogRequest request) => Task.FromResult<int?>(request.InitialIndex);

    public Task<bool> ShowCustomAsync(CustomDialogRequest request)
    {
        Customs.Add(request);
        OnCustom?.Invoke(request);
        return Task.FromResult(CustomResult);
    }
}

/// <summary>A workspace whose focus the test moves by hand.</summary>
public sealed class FakeWorkspace : IWorkspace
{
    public event EventHandler? FocusChanged;

    public event EventHandler<RepoChangedEventArgs>? RepositoryChanged;

    public RepoContext? Repo { get; private set; }

    public string? WorktreeKey => Repo is null ? null : WorkspaceKeys.ForWorktree(Repo.WorktreeRoot);

    public List<RepoChangeFlags> Refreshes { get; } = [];

    public static RepoContext MakeRepo(string root)
    {
        var path = Path.Combine(Path.GetTempPath(), root);
        return new RepoContext(path, Path.Combine(path, ".git"), Path.Combine(path, ".git"), true, root);
    }

    public void Focus(RepoContext? repo)
    {
        Repo = repo;
        FocusChanged?.Invoke(this, EventArgs.Empty);
    }

    public Task SwitchToAsync(string path, CancellationToken cancellationToken)
    {
        Focus(MakeRepo(Path.GetFileName(path)));
        return Task.CompletedTask;
    }

    public void Close() => Focus(null);

    public void RequestRefresh(RepoChangeFlags flags)
    {
        Refreshes.Add(flags);
        RepositoryChanged?.Invoke(this, new RepoChangedEventArgs(flags));
    }
}

public sealed class FakeAutostash : IOperationAutostash
{
    public bool IsAvailable { get; set; } = true;

    public int Runs { get; private set; }

    /// <summary>The repository of every stash-run-restore, in order.</summary>
    public List<RepoContext> Repos { get; } = [];

    /// <summary>What the fake reports after running the action.</summary>
    public StashAutostashOutcome Outcome { get; set; } = StashAutostashOutcome.Restored;

    public async Task<StashAutostashOutcome> RunAroundAsync(RepoContext repo, Func<Task> action, CancellationToken cancellationToken)
    {
        Runs++;
        Repos.Add(repo);
        await action();
        return Outcome;
    }
}

/// <summary>A page view model that records how the navigator used it.</summary>
public sealed class FakePage : IWorkspacePageViewModel, IDisposable
{
    private readonly PageLog log;

    public FakePage(PageLog log)
    {
        this.log = log;
        log.Created.Add(this);
    }

    public object? Parameter { get; private set; }

    public bool Deactivated { get; private set; }

    public bool Disposed { get; private set; }

    public Task ActivateAsync(object? parameter, CancellationToken cancellationToken)
    {
        Parameter = parameter;
        return log.ThrowOnActivate is { } error ? Task.FromException(error) : Task.CompletedTask;
    }

    public void Deactivate() => Deactivated = true;

    public void Dispose() => Disposed = true;
}

public sealed class PageLog
{
    public List<FakePage> Created { get; } = [];

    public Exception? ThrowOnActivate { get; set; }
}

/// <summary>A mode strip a test switches on and off.</summary>
public sealed class FakeModeStrip : IShellStatusModeStrip
{
    private bool isActive;

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsActive
    {
        get => isActive;
        set
        {
            isActive = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsActive)));
        }
    }

    public object? Content => isActive ? "strip" : null;
}

public sealed class CountingCommand : ICommand
{
    public event EventHandler? CanExecuteChanged
    {
        add
        {
        }

        remove
        {
        }
    }

    public int Executions { get; private set; }

    public bool CanExecute(object? parameter) => true;

    public void Execute(object? parameter) => Executions++;
}