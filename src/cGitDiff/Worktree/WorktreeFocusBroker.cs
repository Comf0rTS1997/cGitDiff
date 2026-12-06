using System.IO;
using cGitDiff.Workspace;

namespace cGitDiff.Worktree;

/// <summary>A shell window that can be told to leave a worktree that is about to disappear or move.</summary>
public interface IWorktreeFocusFollower
{
    /// <summary>The folder of the worktree the window shows, or null on the welcome page.</summary>
    string? FocusedWorktreeRoot { get; }

    /// <summary>Switches the window to the worktree at the path; false when it could not.</summary>
    Task<bool> MoveFocusAsync(string path);
}

/// <summary>Knows every shell window of the process, so removing, moving or pruning a worktree re-targets all of them, not only the acting one.</summary>
public sealed class WorktreeFocusBroker
{
    private readonly List<IWorktreeFocusFollower> followers = [];

    public void Register(IWorktreeFocusFollower follower)
    {
        followers.Add(follower);
    }

    public void Unregister(IWorktreeFocusFollower follower)
    {
        followers.Remove(follower);
    }

    /// <summary>Moves every window that shows the worktree at fromPath to toPath; false when any of them could not move.</summary>
    public Task<bool> MoveFocusAsync(string fromPath, string toPath)
    {
        var key = WorkspaceKeys.ForWorktree(fromPath);
        return MoveAsync(follower => follower.FocusedWorktreeRoot is { } root && WorkspaceKeys.ForWorktree(root) == key, toPath);
    }

    /// <summary>Moves every window whose worktree folder no longer exists to toPath; false when any of them could not move.</summary>
    public Task<bool> MoveMissingFocusAsync(string toPath)
    {
        return MoveAsync(follower => follower.FocusedWorktreeRoot is { } root && !Directory.Exists(root), toPath);
    }

    private async Task<bool> MoveAsync(Func<IWorktreeFocusFollower, bool> isAffected, string toPath)
    {
        var everyoneMoved = true;
        foreach (var follower in followers.Where(isAffected).ToList())
        {
            everyoneMoved &= await follower.MoveFocusAsync(toPath);
        }

        return everyoneMoved;
    }
}
