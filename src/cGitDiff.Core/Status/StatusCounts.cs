namespace cGitDiff.Core.Status;

/// <summary>How many paths are staged, unstaged (untracked included) and conflicted; a path can count as both staged and unstaged.</summary>
public sealed record StatusCounts(int Staged, int Unstaged, int Conflicted)
{
    public bool IsClean => Staged == 0 && Unstaged == 0 && Conflicted == 0;
}
