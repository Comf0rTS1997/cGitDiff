using cGitDiff.Core.Blame;
using cGitDiff.Core.Diff;
using cGitDiff.Core.FileHistory;

namespace cGitDiff.History;

/// <summary>One commit of the file history list: subject, author, age, and the file's path when it differs from the one asked for.</summary>
public sealed class HistoryFileCommitRow
{
    private const int ShortShaLength = 7;
    private const string RenamedFormat = "{0} → {1}";

    public HistoryFileCommitRow(FileHistoryEntry entry, DateTimeOffset now, string requestedPath)
    {
        Entry = entry;
        DateText = HistoryTimeText.Age(entry.Header.AuthorTime, now);
        DateTooltip = HistoryTimeText.Exact(entry.Header.AuthorTime);
        PathText = PathTextOf(entry, requestedPath);
    }

    public FileHistoryEntry Entry { get; }

    public string Subject => Entry.Header.Subject;

    public string AuthorName => Entry.Header.AuthorName;

    public string ShortSha => Entry.Header.Id.ToShortString(ShortShaLength);

    public string DateText { get; }

    public string DateTooltip { get; }

    /// <summary>The rename this commit made, or the old path of the file in it; empty when it had the requested path.</summary>
    public string PathText { get; }

    public bool HasPathText => PathText.Length > 0;

    private static string PathTextOf(FileHistoryEntry entry, string requestedPath)
    {
        if (entry.Status == DiffFileChangeStatus.Renamed && entry.OldPath is not null)
        {
            return string.Format(RenamedFormat, entry.OldPath, entry.Path);
        }

        return string.Equals(entry.Path, requestedPath, StringComparison.Ordinal) ? string.Empty : entry.Path;
    }
}
