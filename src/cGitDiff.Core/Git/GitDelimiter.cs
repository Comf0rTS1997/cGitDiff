namespace cGitDiff.Core.Git;

/// <summary>How a git stdout stream is split into records.</summary>
public enum GitDelimiter
{
    None,
    Nul,
    LineFeed,
}
