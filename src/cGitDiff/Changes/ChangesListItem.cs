using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.FileTree;

namespace cGitDiff.Changes;

/// <summary>One row of the flattened file list: a group header, a folder, a file or a hint.</summary>
public abstract partial class ChangesListItem : ObservableObject
{
    /// <summary>Device-independent width a file under a folder row is indented by, which puts its text 28 from the list edge as in the demo.</summary>
    public const double IndentStep = FileTreeBuilder.IndentStep;

    [ObservableProperty]
    private bool isSelected;

    [ObservableProperty]
    private bool isPrimary;

    public virtual double IndentWidth => 0;

    public virtual bool IsFolder => false;

    /// <summary>False for headers and hints, which are not hoverable rows of the list.</summary>
    public virtual bool IsRow => true;

    /// <summary>Names the row across refreshes, so the list can keep the same row object and only touch rows that changed.</summary>
    public abstract string RowKey { get; }

    /// <summary>True when the other row of the same key shows exactly what this one shows.</summary>
    public abstract bool HasSameContent(ChangesListItem other);
}
