namespace cGitDiff.Core.Diff;

/// <summary>One `@@` hunk; HeaderText is the function context git prints after the second @@.</summary>
public sealed record DiffHunk(int OldStart, int OldCount, int NewStart, int NewCount, string HeaderText, DiffLine[] Lines);
