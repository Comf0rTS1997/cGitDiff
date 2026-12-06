using System.Collections.Immutable;
using cGitDiff.Core.Git;

namespace cGitDiff.Core.History;

/// <summary>The cheap, always-loaded part of a commit; names and emails are interned by the producer.</summary>
public sealed record HistoryCommitHeader(
    GitObjectId Id,
    ImmutableArray<GitObjectId> Parents,
    string AuthorName,
    string AuthorEmail,
    string CommitterName,
    string CommitterEmail,
    long AuthorTimeUnix,
    long CommitterTimeUnix,
    string Subject)
{
    public DateTimeOffset AuthorTime => DateTimeOffset.FromUnixTimeSeconds(AuthorTimeUnix);

    public DateTimeOffset CommitterTime => DateTimeOffset.FromUnixTimeSeconds(CommitterTimeUnix);

    public bool IsMerge => Parents.Length > 1;
}
