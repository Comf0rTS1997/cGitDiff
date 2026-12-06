namespace cGitDiff.Core.Conflict;

/// <summary>A run of lines in a rendered pane, counted from zero.</summary>
public readonly record struct ConflictLineRange(int StartLine, int LineCount)
{
    public int EndLine => StartLine + LineCount;
}
