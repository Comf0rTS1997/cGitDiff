using CommunityToolkit.Mvvm.ComponentModel;

namespace cGitDiff.Compare;

/// <summary>One row of the single list of the Compare window: a group header, a commit or a file.</summary>
public abstract class CompareRow : ObservableObject
{
    /// <summary>True for a group header, which the list shows but never selects.</summary>
    public virtual bool IsGroupHeader => false;
}
