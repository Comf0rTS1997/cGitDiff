using System.Collections;
using System.Collections.Specialized;

namespace cGitDiff.History;

/// <summary>A read-only list of every row that makes row view models only when the control asks and keeps just the latest few, so 100k commits cost a bounded number of objects.</summary>
public sealed class HistoryRowList : IList, INotifyCollectionChanged
{
    private const int CacheSize = 1024;

    private HistoryRowContext? context;
    private HistoryRowViewModel?[] cache = new HistoryRowViewModel?[CacheSize];
    private HistoryRowViewModel? uncommitted;
    private int primaryCommit = HistoryRowViewModel.NoCommit;
    private int comparedCommit = HistoryRowViewModel.NoCommit;
    private int exposedCommits;

    public event NotifyCollectionChangedEventHandler? CollectionChanged;

    /// <summary>Rows in front of the commits: 1 while the uncommitted changes row shows, otherwise 0.</summary>
    public int LeadingRows => uncommitted is null ? 0 : 1;

    public int Count => exposedCommits + LeadingRows;

    /// <summary>How many row view models are alive in the list, which a test uses to prove they stay bounded.</summary>
    internal int MadeRowCount => cache.Count(row => row is not null) + (uncommitted is null ? 0 : 1);

    public bool IsSynchronized => false;

    public object SyncRoot => this;

    public bool IsFixedSize => false;

    public bool IsReadOnly => true;

    public object? this[int index]
    {
        get => GetRow(index);
        set => throw new NotSupportedException();
    }

    /// <summary>Starts over with new commits; the control drops every row and selection.</summary>
    public void Reset(HistoryRowContext? newContext)
    {
        context = newContext;
        exposedCommits = newContext?.Store.Count ?? 0;
        Array.Clear(cache);
        primaryCommit = HistoryRowViewModel.NoCommit;
        comparedCommit = HistoryRowViewModel.NoCommit;
        CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }

    /// <summary>Tells the control that commits at these store indices were appended, one change at a time because the list view refuses ranges.</summary>
    public void NotifyAppended(int firstCommit, int commitCount)
    {
        for (int commit = firstCommit; commit < firstCommit + commitCount; commit++)
        {
            exposedCommits++;

            if (CollectionChanged is { } listener)
            {
                // The list view checks that the item it was told about is the one the list holds at that row.
                int row = RowOfCommit(commit);
                listener(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, GetRow(row), row));
            }
        }
    }

    /// <summary>Shows, updates or removes the uncommitted changes row at the top.</summary>
    public void SetUncommitted(int changeCount)
    {
        if (changeCount <= 0)
        {
            RemoveUncommitted();
            return;
        }

        if (uncommitted is null)
        {
            uncommitted = HistoryRowViewModel.CreateUncommitted(changeCount);
            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, new object[] { uncommitted }, 0));
            return;
        }

        if (uncommitted.UncommittedCount == changeCount)
        {
            return;
        }

        HistoryRowViewModel previous = uncommitted;
        uncommitted = HistoryRowViewModel.CreateUncommitted(changeCount);
        CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, uncommitted, previous, 0));
    }

    public int RowOfCommit(int commitIndex)
    {
        return commitIndex + LeadingRows;
    }

    public int CommitOfRow(int row)
    {
        return row - LeadingRows;
    }

    /// <summary>Marks the selected commit and the one it is compared with; either may be NoCommit.</summary>
    public void SetSelection(int primary, int compared)
    {
        Flag(primaryCommit, isSelected: false, isCompared: false);
        Flag(comparedCommit, isSelected: false, isCompared: false);
        primaryCommit = primary;
        comparedCommit = compared;
        Flag(primary, isSelected: true, isCompared: false);
        Flag(compared, isSelected: false, isCompared: true);
    }

    /// <summary>Makes the rows still alive, which are the latest ones handed out, read their pills, age and bisect state again.</summary>
    public void RefreshRows()
    {
        foreach (HistoryRowViewModel? row in cache)
        {
            row?.Refresh();
        }
    }

    public IEnumerator GetEnumerator()
    {
        for (int row = 0; row < Count; row++)
        {
            yield return GetRow(row);
        }
    }

    public bool Contains(object? value)
    {
        return IndexOf(value) >= 0;
    }

    public int IndexOf(object? value)
    {
        if (value is not HistoryRowViewModel row)
        {
            return -1;
        }

        if (row.IsUncommitted)
        {
            return ReferenceEquals(row, uncommitted) ? 0 : -1;
        }

        bool belongsHere = ReferenceEquals(row.Owner, context) && row.CommitIndex < exposedCommits;
        return belongsHere ? RowOfCommit(row.CommitIndex) : -1;
    }

    public void CopyTo(Array array, int index)
    {
        for (int row = 0; row < Count; row++)
        {
            array.SetValue(GetRow(row), index + row);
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

    private HistoryRowViewModel GetRow(int row)
    {
        if ((uint)row >= (uint)Count)
        {
            throw new ArgumentOutOfRangeException(nameof(row), row, $"The list holds {Count} rows.");
        }

        if (uncommitted is not null && row == 0)
        {
            return uncommitted;
        }

        int commit = CommitOfRow(row);
        HistoryRowViewModel? cached = cache[commit % CacheSize];

        if (cached is not null && cached.CommitIndex == commit)
        {
            return cached;
        }

        HistoryRowViewModel created = CreateRow(commit);
        cache[commit % CacheSize] = created;
        return created;
    }

    private HistoryRowViewModel CreateRow(int commit)
    {
        var row = new HistoryRowViewModel(context!, commit)
        {
            IsSelected = commit == primaryCommit,
            IsCompared = commit == comparedCommit,
        };

        return row;
    }

    private void RemoveUncommitted()
    {
        if (uncommitted is null)
        {
            return;
        }

        HistoryRowViewModel previous = uncommitted;
        uncommitted = null;
        CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, previous, 0));
    }

    private void Flag(int commit, bool isSelected, bool isCompared)
    {
        if (commit < 0 || cache[commit % CacheSize] is not { } row || row.CommitIndex != commit)
        {
            return;
        }

        row.IsSelected = isSelected;
        row.IsCompared = isCompared;
    }
}
