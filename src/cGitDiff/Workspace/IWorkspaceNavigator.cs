using System.ComponentModel;

namespace cGitDiff.Workspace;

/// <summary>Shows one page at a time in the page host and keeps a back and forward history per worktree.</summary>
public interface IWorkspaceNavigator : INotifyPropertyChanged
{
    WorkspacePageKey? CurrentKey { get; }

    /// <summary>The view model of the shown page; the page host renders it with the data template of its feature.</summary>
    IWorkspacePageViewModel? CurrentPage { get; }

    bool CanGoBack { get; }

    bool CanGoForward { get; }

    /// <summary>Shows the page and pushes the current one on the back stack; an unregistered page raises an error toast instead.</summary>
    Task NavigateAsync(WorkspacePageKey key, object? parameter);

    Task GoBackAsync();

    Task GoForwardAsync();

    /// <summary>Shows the page the focused worktree was on, or Welcome without a repository; runs by itself when the focus changes.</summary>
    Task RestoreAsync();
}
