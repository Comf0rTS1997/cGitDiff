using cGitDiff.Core.Diff;
using cGitDiff.Diff;
using cGitDiff.History;
using cGitDiff.Workspace;

namespace cGitDiff.Blame;

/// <summary>A file the user is looking at and the revision it is shown at; a null revision means the working copy.</summary>
public sealed record BlameFileFocus(string Path, string? Revision);

/// <summary>Finds the file the palette commands act on: the one in the file history page, or in the diff the user touched last.</summary>
public sealed class BlameFocusedFile
{
    private readonly IWorkspaceNavigator navigator;
    private readonly DiffActiveView activeView;

    public BlameFocusedFile(IWorkspaceNavigator navigator, DiffActiveView activeView)
    {
        this.navigator = navigator;
        this.activeView = activeView;
    }

    /// <summary>The blame page the window shows, or null while it shows another page.</summary>
    public BlamePageViewModel? CurrentBlamePage => navigator.CurrentPage as BlamePageViewModel;

    public BlameFileFocus? Resolve()
    {
        if (navigator.CurrentPage is HistoryFilePageViewModel { Path.Length: > 0 } fileHistory)
        {
            return new BlameFileFocus(fileHistory.FocusedPath, fileHistory.FocusedRevision);
        }

        return activeView.Current switch
        {
            { Location: { } location } => new BlameFileFocus(location.Path, RevisionOf(location.Target)),
            { Source: { } source } => new BlameFileFocus(source.Path, null),
            _ => null,
        };
    }

    /// <summary>The revision a diff target shows the file at, or null when it shows the working copy or the index.</summary>
    public static string? RevisionOf(DiffTarget target)
    {
        return target switch
        {
            DiffTarget.CommitVsFirstParent commit => commit.Id.ToString(),
            DiffTarget.CommitVsParent commit => commit.Id.ToString(),
            DiffTarget.CommitRange range => range.To,
            DiffTarget.StashChanges stash => $"stash@{{{stash.Index}}}",
            DiffTarget.StashCommit stash => stash.Id.ToString(),
            _ => null,
        };
    }
}
