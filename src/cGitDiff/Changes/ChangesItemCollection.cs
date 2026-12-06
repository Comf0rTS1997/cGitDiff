using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace cGitDiff.Changes;

/// <summary>The rows of the file list as one collection that can be swapped in a single change notification.</summary>
public sealed class ChangesItemCollection : ObservableCollection<ChangesListItem>
{
    private const string CountName = "Count";
    private const string IndexerName = "Item[]";

    public void ReplaceAll(IReadOnlyList<ChangesListItem> next)
    {
        CheckReentrancy();
        Items.Clear();

        foreach (ChangesListItem item in next)
        {
            Items.Add(item);
        }

        OnPropertyChanged(new PropertyChangedEventArgs(CountName));
        OnPropertyChanged(new PropertyChangedEventArgs(IndexerName));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
