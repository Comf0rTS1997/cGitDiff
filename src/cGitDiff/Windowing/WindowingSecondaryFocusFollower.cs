using System.Windows;
using cGitDiff.Workspace;
using cGitDiff.Worktree;

namespace cGitDiff.Windowing;

/// <summary>Lets the worktree broker close a secondary window whose worktree is about to be removed or moved.</summary>
internal sealed class WindowingSecondaryFocusFollower : IWorktreeFocusFollower
{
    private readonly Window window;
    private readonly IWorkspace workspace;

    public WindowingSecondaryFocusFollower(Window window, IWorkspace workspace)
    {
        this.window = window;
        this.workspace = workspace;
    }

    public string? FocusedWorktreeRoot => workspace.Repo?.WorktreeRoot;

    public Task<bool> MoveFocusAsync(string path)
    {
        window.Close();
        return Task.FromResult(true);
    }
}
