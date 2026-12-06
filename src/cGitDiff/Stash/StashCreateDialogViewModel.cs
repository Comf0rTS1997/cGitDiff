using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.Core.Stash;

namespace cGitDiff.Stash;

/// <summary>The choices of the Stash changes dialog: an optional message and whether untracked files go along.</summary>
public sealed partial class StashCreateDialogViewModel : ObservableObject
{
    [ObservableProperty]
    private string message = string.Empty;

    [ObservableProperty]
    private bool includeUntracked = true;

    public StashPushRequest ToRequest()
    {
        var text = Message.Trim();
        return new StashPushRequest(text.Length == 0 ? null : text, IncludeUntracked, false, false, []);
    }
}
