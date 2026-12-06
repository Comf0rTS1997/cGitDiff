using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.Toasts;
using cGitDiff.Windowing;
using cGitDiff.Workspace;
using Wpf.Ui.Controls;

namespace cGitDiff.History;

/// <summary>One commit or one comparison in a window of its own, with the same details pane the History page uses.</summary>
public partial class HistoryCommitWindow : FluentWindow
{
    private const string PairSeparator = "..";
    private const RepoChangeFlags RefChanges = RepoChangeFlags.Refs | RepoChangeFlags.State | RepoChangeFlags.Config;

    private readonly HistoryDetailsViewModel details;

    public HistoryCommitWindow(HistoryDetailsViewModel details, IDialogService dialogs, IToastService toasts, IWorkspace workspace, IWorkspaceNavigator navigator, WindowingPageAccess pages)
    {
        this.details = details;
        details.CanOpenInWindow = false;
        details.CanClose = false;
        pages.Restrict(navigator, toasts);
        details.CloseRequested += (_, _) => Close();
        EventHandler<RepoChangedEventArgs> follow = (_, e) => FollowRefs(e);
        workspace.RepositoryChanged += follow;
        Closed += (_, _) => workspace.RepositoryChanged -= follow;
        DataContext = details;
        InitializeComponent();
        dialogs.AttachHost(DialogHost);
        toasts.AttachHost(SnackbarHost);
    }

    /// <summary>Opens the window for a commit, or brings the one that already shows it forward.</summary>
    public static void OpenCommit(IWindowingService windows, RepoContext repo, GitObjectId id)
    {
        windows.OpenOrActivate<HistoryCommitWindow>(KeyOf(repo, id.ToString()), (window, provider) => window.Start(window.details.ShowCommitAsync(repo, id)));
    }

    /// <summary>Opens the window for the changes between two commits, or brings the one that already shows them forward.</summary>
    public static void OpenComparison(IWindowingService windows, RepoContext repo, GitObjectId from, GitObjectId to)
    {
        windows.OpenOrActivate<HistoryCommitWindow>(KeyOf(repo, from + PairSeparator + to), (window, provider) => window.Start(window.details.ShowComparisonAsync(repo, from, to)));
    }

    // The window works on one worktree, so the same commit in another worktree is another window.
    private static string KeyOf(RepoContext repo, string commit)
    {
        return WindowingKeys.Commit(repo, commit);
    }

    private void FollowRefs(RepoChangedEventArgs change)
    {
        if ((change.Flags & RefChanges) != 0)
        {
            Start(details.RefreshRepoInfoAsync());
        }
    }

    private void Start(Task load)
    {
        _ = load;
    }
}
