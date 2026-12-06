using cGitDiff.Core.Git;

namespace cGitDiff.Core.Blame;

/// <summary>The commit behind a blamed line; git sends these details once per commit, so every chunk of it shares one instance.</summary>
public sealed record BlameCommit(GitObjectId Id, string AuthorName, string AuthorEmail, long AuthorTimeUnix, string Summary, bool IsBoundary)
{
    /// <summary>True for lines that are only in the working copy, which git blames on the all-zero id.</summary>
    public bool IsUncommitted => Id.IsZero;

    public DateTimeOffset AuthorTime => DateTimeOffset.FromUnixTimeSeconds(AuthorTimeUnix);
}
