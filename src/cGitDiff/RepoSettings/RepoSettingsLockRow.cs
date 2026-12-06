using System.Windows.Input;
using cGitDiff.Core.Lfs;
using cGitDiff.History;

namespace cGitDiff.RepoSettings;

/// <summary>One lock of the LFS section; the action is Unlock for the user's own lock and Force unlock for someone else's.</summary>
public sealed class RepoSettingsLockRow
{
    public RepoSettingsLockRow(LfsLock held, ICommand actionCommand)
    {
        Lock = held;
        ActionCommand = actionCommand;
    }

    public LfsLock Lock { get; }

    public string Path => Lock.Path;

    public string Owner => Lock.Owner.Length == 0 ? "unknown" : Lock.Owner;

    public bool IsMine => Lock.IsMine;

    public string ActionText => Lock.IsMine ? "Unlock" : "Force unlock…";

    public string DetailText => Lock.LockedAt is { } when ? $"{Who} · {HistoryTimeText.Age(when, DateTimeOffset.Now)}" : Who;

    private string Who => Lock.IsMine ? "You" : Owner;

    public ICommand ActionCommand { get; }
}
