using cGitDiff.Core.Git;

namespace cGitDiff.Core.Blame;

/// <summary>A run of consecutive result lines one commit introduced; FilePath is the file's path in that commit, so it differs after a rename.</summary>
public sealed record BlameChunk(BlameCommit Commit, int SourceLine, int FinalLine, int LineCount, string FilePath, GitObjectId? PreviousId, string? PreviousPath)
{
    public int LastLine => FinalLine + LineCount - 1;

    /// <summary>True when "blame before this change" has a parent revision to go to.</summary>
    public bool HasPrevious => PreviousId is not null && PreviousPath is not null;
}
