using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.History;
using cGitDiff.Shell;

namespace cGitDiff.Reflog;

/// <summary>One line of the reflog as the window shows it: when, what git did, which commit it moved from and to, and git's own message.</summary>
public sealed class ReflogRowViewModel
{
    private const string ActionSeparator = ": ";
    private const string StartText = "start";
    private const string ArrowText = " → ";

    public ReflogRowViewModel(HistoryReflogEntry entry, DateTimeOffset now)
    {
        Entry = entry;
        var split = entry.Message.IndexOf(ActionSeparator, StringComparison.Ordinal);
        ActionText = split < 0 ? entry.Message : entry.Message[..split];
        DetailText = split < 0 ? string.Empty : entry.Message[(split + ActionSeparator.Length)..];
        AgeText = HistoryTimeText.Age(entry.Time, now);
        TimeTooltip = HistoryTimeText.Exact(entry.Time);
        MoveText = (entry.OldId.IsEmpty || entry.OldId.IsZero ? StartText : ShellFormat.ShortId(entry.OldId)) + ArrowText + ShellFormat.ShortId(entry.NewId);
    }

    public HistoryReflogEntry Entry { get; }

    public GitObjectId NewId => Entry.NewId;

    public string ActionText { get; }

    public string DetailText { get; }

    public string AgeText { get; }

    public string TimeTooltip { get; }

    public string MoveText { get; }

    public string Message => Entry.Message;
}
