namespace cGitDiff.Changes;

/// <summary>How many files each group holds, and how many of the unstaged ones are tracked or untracked; menus use it to disable what has nothing to act on.</summary>
public sealed record ChangesCounts(int Conflicts, int Staged, int Unstaged, int UnstagedTracked, int Untracked)
{
    public static ChangesCounts None { get; } = new(0, 0, 0, 0, 0);
}
