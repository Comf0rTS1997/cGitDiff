using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;

namespace cGitDiff.Compare;

/// <summary>One read-only list of the three groups of the Compare window, each behind its header, so one virtualized list shows them all and a streamed commit appears at its place without shifting the others.</summary>
public sealed class CompareRowList : IList, INotifyCollectionChanged, IDisposable
{
    private readonly Section rightOnly;
    private readonly Section leftOnly;
    private readonly Section changedFiles;
    private readonly Section[] sections;
    private bool isActive;

    public CompareRowList(ObservableCollection<CompareCommitRow> rightCommits, ObservableCollection<CompareCommitRow> leftCommits)
    {
        rightOnly = new Section(new CompareGroupHeaderRow(), rightCommits);
        leftOnly = new Section(new CompareGroupHeaderRow(), leftCommits);
        changedFiles = new Section(new CompareGroupHeaderRow(), new List<object>());
        sections = [rightOnly, leftOnly, changedFiles];
        rightCommits.CollectionChanged += (_, e) => OnCommitsChanged(rightOnly, e);
        leftCommits.CollectionChanged += (_, e) => OnCommitsChanged(leftOnly, e);
    }

    public event NotifyCollectionChangedEventHandler? CollectionChanged;

    /// <summary>The heading of the commits only the second side has.</summary>
    public CompareGroupHeaderRow RightHeader => rightOnly.Header;

    /// <summary>The heading of the commits only the first side has.</summary>
    public CompareGroupHeaderRow LeftHeader => leftOnly.Header;

    public CompareGroupHeaderRow FilesHeader => changedFiles.Header;

    public int Count => isActive ? sections.Sum(section => section.RowCount) : 0;

    public bool IsReadOnly => true;

    public bool IsFixedSize => false;

    public bool IsSynchronized => false;

    public object SyncRoot => this;

    public object? this[int index]
    {
        get => RowAt(index);
        set => throw new NotSupportedException();
    }

    /// <summary>Shows the groups; the commit groups only when there are two commits to compare, not when the second side is the files on disk.</summary>
    public void Show(bool withCommitGroups)
    {
        rightOnly.IsShown = withCommitGroups;
        leftOnly.IsShown = withCommitGroups;
        changedFiles.IsShown = true;
        isActive = true;
        RaiseReset();
    }

    /// <summary>Shows nothing, as before a comparison was read.</summary>
    public void Hide()
    {
        isActive = false;
        RaiseReset();
    }

    /// <summary>Shows the rows of the changed files under their header, the folder rows of the file tree included.</summary>
    public void SetFiles(IReadOnlyList<object> rows)
    {
        changedFiles.Items = rows.ToList();
        RaiseReset();
    }

    public void Dispose()
    {
        CollectionChanged = null;
    }

    public IEnumerator GetEnumerator()
    {
        for (int index = 0; index < Count; index++)
        {
            yield return RowAt(index);
        }
    }

    public int IndexOf(object? value)
    {
        for (int index = 0; index < Count; index++)
        {
            if (ReferenceEquals(RowAt(index), value))
            {
                return index;
            }
        }

        return -1;
    }

    public bool Contains(object? value)
    {
        return IndexOf(value) >= 0;
    }

    public void CopyTo(Array array, int index)
    {
        foreach (object row in this)
        {
            array.SetValue(row, index++);
        }
    }

    public int Add(object? value)
    {
        throw new NotSupportedException();
    }

    public void Clear()
    {
        throw new NotSupportedException();
    }

    public void Insert(int index, object? value)
    {
        throw new NotSupportedException();
    }

    public void Remove(object? value)
    {
        throw new NotSupportedException();
    }

    public void RemoveAt(int index)
    {
        throw new NotSupportedException();
    }

    private object RowAt(int index)
    {
        int remaining = index;

        foreach (Section section in sections.Where(section => section.IsShown))
        {
            if (remaining == 0)
            {
                return section.Header;
            }

            remaining--;

            if (remaining < section.Items.Count)
            {
                return section.Items[remaining]!;
            }

            remaining -= section.Items.Count;
        }

        throw new ArgumentOutOfRangeException(nameof(index));
    }

    private int StartOf(Section target)
    {
        int start = 0;

        foreach (Section section in sections.TakeWhile(section => !ReferenceEquals(section, target)))
        {
            start += section.RowCount;
        }

        return start;
    }

    private void OnCommitsChanged(Section section, NotifyCollectionChangedEventArgs e)
    {
        if (!isActive || !section.IsShown)
        {
            return;
        }

        if (e.Action == NotifyCollectionChangedAction.Add && e.NewItems is not null && e.NewStartingIndex >= 0)
        {
            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, e.NewItems, StartOf(section) + 1 + e.NewStartingIndex));
            return;
        }

        RaiseReset();
    }

    private void RaiseReset()
    {
        CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }

    private sealed class Section
    {
        public Section(CompareGroupHeaderRow header, IList items)
        {
            Header = header;
            Items = items;
        }

        public CompareGroupHeaderRow Header { get; }

        public IList Items { get; set; }

        public bool IsShown { get; set; }

        /// <summary>The header and the rows, or nothing while the group is not shown.</summary>
        public int RowCount => IsShown ? 1 + Items.Count : 0;
    }
}
