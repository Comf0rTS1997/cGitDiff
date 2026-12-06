using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.History;

namespace cGitDiff.Compare;

/// <summary>One commit of a Compare list: subject, id, author and age.</summary>
public sealed class CompareCommitRow : CompareRow
{
    private const int ShortShaLength = 7;

    public CompareCommitRow(HistoryCommitHeader header, DateTimeOffset now)
    {
        Id = header.Id;
        Subject = header.Subject;
        AuthorName = header.AuthorName;
        ShortSha = header.Id.ToShortString(ShortShaLength);
        DateText = HistoryTimeText.Age(header.AuthorTime, now);
        Tooltip = $"{header.Subject}\n{HistoryTimeText.Exact(header.AuthorTime)}\nShow what this commit changed";
    }

    public GitObjectId Id { get; }

    public string Subject { get; }

    public string AuthorName { get; }

    public string ShortSha { get; }

    public string DateText { get; }

    public string Tooltip { get; }
}
