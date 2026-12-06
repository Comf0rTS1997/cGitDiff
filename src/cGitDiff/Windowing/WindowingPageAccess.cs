using cGitDiff.Toasts;
using cGitDiff.Workspace;

namespace cGitDiff.Windowing;

/// <summary>Whether the window of this scope may open pages in another window; a standalone window may not, so nothing it does changes what the main window shows.</summary>
public sealed class WindowingPageAccess
{
    private const string DeclinedText = "That page opens in the main window; this window stays where it is.";

    public bool CanOpenPages { get; private set; } = true;

    /// <summary>Keeps this window to itself: its menus stop offering entries that open a page, and a navigation that still arrives is declined.</summary>
    public void Restrict(IWorkspaceNavigator navigator, IToastService toasts)
    {
        CanOpenPages = false;

        if (navigator is WorkspaceNavigator routable)
        {
            routable.RouteTo((_, _) =>
            {
                toasts.Info(DeclinedText);
                return Task.CompletedTask;
            });
        }
    }
}
