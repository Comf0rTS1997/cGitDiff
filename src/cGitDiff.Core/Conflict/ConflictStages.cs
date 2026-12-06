namespace cGitDiff.Core.Conflict;

/// <summary>Which of the three index stages a conflicted path has.</summary>
[Flags]
public enum ConflictStages
{
    None = 0,
    Base = 1,
    Ours = 2,
    Theirs = 4,
}
