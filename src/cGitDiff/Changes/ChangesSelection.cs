namespace cGitDiff.Changes;

/// <summary>The selection model of the file list: click, ctrl-click, shift-click from an anchor, keyboard moves and a stable selection across refreshes.</summary>
public sealed class ChangesSelection
{
    private readonly HashSet<string> selectedKeys = new(StringComparer.Ordinal);
    private List<ChangesFileItem> files = [];
    private Dictionary<string, ChangesFileItem> filesByKey = new(StringComparer.Ordinal);
    private string? anchorKey;
    private string? primaryKey;

    /// <summary>Raised after the user changed the selection, and when a refresh moved the primary file.</summary>
    public event EventHandler? Changed;

    /// <summary>The file whose diff is shown: the last one clicked.</summary>
    public ChangesFileItem? Primary { get; private set; }

    public IReadOnlyList<ChangesFileItem> Files => files;

    public IReadOnlyList<ChangesFileItem> SelectedItems => files.FindAll(file => selectedKeys.Contains(file.Key));

    public int Count => selectedKeys.Count;

    /// <summary>Takes the rebuilt rows and keeps what is still there; when the primary's row is gone it moves to the nearest sensible file, raises Changed and returns true.</summary>
    public bool Attach(IReadOnlyList<ChangesListItem> items)
    {
        List<ChangesFileItem> previousFiles = files;
        ChangesFileItem? previousPrimary = Primary;
        string? previousPrimaryKey = primaryKey;
        files = [.. items.OfType<ChangesFileItem>()];
        filesByKey = files.ToDictionary(file => file.Key, StringComparer.Ordinal);
        selectedKeys.RemoveWhere(key => !filesByKey.ContainsKey(key));

        if (primaryKey is null || !filesByKey.ContainsKey(primaryKey))
        {
            ChangesFileItem? next = FindReplacement(previousFiles, previousPrimary);
            primaryKey = next?.Key;
            selectedKeys.Clear();

            if (next is not null)
            {
                selectedKeys.Add(next.Key);
            }
        }

        Primary = primaryKey is null ? null : filesByKey[primaryKey];
        anchorKey = anchorKey is not null && filesByKey.ContainsKey(anchorKey) ? anchorKey : primaryKey;
        ApplyFlags(files);

        if (string.Equals(previousPrimaryKey, primaryKey, StringComparison.Ordinal))
        {
            return false;
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public void Click(ChangesFileItem item)
    {
        List<ChangesFileItem> touched = Touched(item);
        selectedKeys.Clear();
        selectedKeys.Add(item.Key);
        anchorKey = item.Key;
        SetPrimary(item);
        Publish(touched);
    }

    public void Toggle(ChangesFileItem item)
    {
        List<ChangesFileItem> touched = Touched(item);

        if (!selectedKeys.Add(item.Key))
        {
            if (selectedKeys.Count == 1)
            {
                return;
            }

            selectedKeys.Remove(item.Key);

            if (primaryKey == item.Key)
            {
                SetPrimary(SelectedItems[^1]);
            }
        }
        else
        {
            SetPrimary(item);
        }

        anchorKey = item.Key;
        Publish(touched);
    }

    public void ExtendTo(ChangesFileItem item)
    {
        List<ChangesFileItem> touched = Touched(item);
        int anchorIndex = IndexOfKey(anchorKey ?? primaryKey ?? item.Key);
        int targetIndex = files.IndexOf(item);
        int from = Math.Min(anchorIndex < 0 ? targetIndex : anchorIndex, targetIndex);
        int to = Math.Max(anchorIndex < 0 ? targetIndex : anchorIndex, targetIndex);
        selectedKeys.Clear();

        for (int i = from; i <= to; i++)
        {
            selectedKeys.Add(files[i].Key);
        }

        SetPrimary(item);
        Publish(touched);
    }

    public void SelectAll()
    {
        List<ChangesFileItem> touched = [.. files];

        foreach (ChangesFileItem file in files)
        {
            selectedKeys.Add(file.Key);
        }

        Publish(touched);
    }

    /// <summary>Esc: drops the multi-selection and keeps the file whose diff is shown.</summary>
    public void CollapseToPrimary()
    {
        if (Primary is null || selectedKeys.Count <= 1)
        {
            return;
        }

        Click(Primary);
    }

    public void Move(int delta, bool extend)
    {
        if (files.Count == 0)
        {
            return;
        }

        int current = primaryKey is null ? -1 : IndexOfKey(primaryKey);
        int target = current < 0 ? (delta > 0 ? 0 : files.Count - 1) : Math.Clamp(current + delta, 0, files.Count - 1);

        if (extend)
        {
            ExtendTo(files[target]);
            return;
        }

        Click(files[target]);
    }

    public bool SelectPath(string path)
    {
        ChangesFileItem? match = files.Find(file => string.Equals(file.Path, path, StringComparison.OrdinalIgnoreCase));

        if (match is null)
        {
            return false;
        }

        Click(match);
        return true;
    }

    private ChangesFileItem? FindReplacement(List<ChangesFileItem> previousFiles, ChangesFileItem? previousPrimary)
    {
        if (files.Count == 0)
        {
            return null;
        }

        if (previousPrimary is null)
        {
            return DefaultFile();
        }

        ChangesFileItem? samePath = files.Find(file => string.Equals(file.Path, previousPrimary.Path, StringComparison.OrdinalIgnoreCase));

        if (samePath is not null)
        {
            return samePath;
        }

        return NeighbourInGroup(previousFiles, previousPrimary) ?? DefaultFile();
    }

    private ChangesFileItem? NeighbourInGroup(List<ChangesFileItem> previousFiles, ChangesFileItem previousPrimary)
    {
        int oldIndexInGroup = previousFiles.Where(file => file.Group == previousPrimary.Group).ToList().IndexOf(previousPrimary);
        List<ChangesFileItem> sameGroup = files.FindAll(file => file.Group == previousPrimary.Group);

        if (sameGroup.Count == 0 || oldIndexInGroup < 0)
        {
            return null;
        }

        return sameGroup[Math.Min(oldIndexInGroup, sameGroup.Count - 1)];
    }

    private ChangesFileItem? DefaultFile()
    {
        return files.Find(file => file.Group == ChangesGroupKind.Staged)
            ?? files.Find(file => file.Group == ChangesGroupKind.Unstaged)
            ?? (files.Count > 0 ? files[0] : null);
    }

    private int IndexOfKey(string key)
    {
        return filesByKey.TryGetValue(key, out ChangesFileItem? file) ? files.IndexOf(file) : -1;
    }

    private void SetPrimary(ChangesFileItem item)
    {
        primaryKey = item.Key;
        Primary = item;
    }

    private List<ChangesFileItem> Touched(ChangesFileItem item)
    {
        var touched = new List<ChangesFileItem>(SelectedItems) { item };

        if (Primary is not null)
        {
            touched.Add(Primary);
        }

        return touched;
    }

    private void Publish(List<ChangesFileItem> touched)
    {
        touched.AddRange(SelectedItems);
        ApplyFlags(touched);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void ApplyFlags(IEnumerable<ChangesFileItem> items)
    {
        foreach (ChangesFileItem item in items)
        {
            item.IsSelected = selectedKeys.Contains(item.Key);
            item.IsPrimary = item.Key == primaryKey;
        }
    }
}
