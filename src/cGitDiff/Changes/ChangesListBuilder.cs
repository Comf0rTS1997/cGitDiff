using cGitDiff.Core.Lfs;
using cGitDiff.Core.Status;
using cGitDiff.FileTree;

namespace cGitDiff.Changes;

/// <summary>What the list shows: the filter text, list or tree layout and which folders are collapsed.</summary>
public sealed record ChangesListOptions(string Filter, bool AsTree, IReadOnlySet<string> CollapsedFolders);

/// <summary>The flattened rows and the size of each group.</summary>
public sealed record ChangesListContent(IReadOnlyList<ChangesListItem> Items, int ConflictCount, int StagedCount, int UnstagedCount);

/// <summary>Turns a status into one flat row list: conflicts, staged, unstaged, each with its header, so the list virtualizes as a single level.</summary>
public static class ChangesListBuilder
{
    private const char PathSeparator = '/';
    private const string StagedHint = "Stage files, hunks or lines to commit them";
    private const string UnstagedHint = "Nothing to stage";
    private const string NoMatchHint = "No files match the filter";

    public static ChangesListContent Build(
        IReadOnlyList<StatusEntry> entries,
        IReadOnlyDictionary<string, LfsMark> lfsMarks,
        ChangesListOptions options)
    {
        List<StatusEntry> conflicts = Pick(entries, entry => entry.IsConflicted);
        List<StatusEntry> staged = Pick(entries, entry => entry.IsStaged);
        List<StatusEntry> unstaged = Pick(entries, entry => entry.IsUnstaged);
        var items = new List<ChangesListItem>(entries.Count + entries.Count / 4 + 8);

        if (conflicts.Count > 0)
        {
            AddGroup(items, ChangesGroupKind.Conflicts, conflicts, string.Empty, lfsMarks, options);
        }

        AddGroup(items, ChangesGroupKind.Staged, staged, StagedHint, lfsMarks, options);
        AddGroup(items, ChangesGroupKind.Unstaged, unstaged, UnstagedHint, lfsMarks, options);
        return new ChangesListContent(items, conflicts.Count, staged.Count, unstaged.Count);
    }

    private static List<StatusEntry> Pick(IReadOnlyList<StatusEntry> entries, Func<StatusEntry, bool> belongs)
    {
        var picked = new List<StatusEntry>();

        foreach (StatusEntry entry in entries)
        {
            if (belongs(entry))
            {
                picked.Add(entry);
            }
        }

        picked.Sort(static (left, right) => FileTreePathComparer.Instance.Compare(left.Path, right.Path));
        return picked;
    }

    private static void AddGroup(
        List<ChangesListItem> items,
        ChangesGroupKind group,
        List<StatusEntry> entries,
        string emptyHint,
        IReadOnlyDictionary<string, LfsMark> lfsMarks,
        ChangesListOptions options)
    {
        items.Add(new ChangesGroupHeaderItem(group, entries.Count, items.Count == 0));
        List<StatusEntry> shown = Filter(entries, options.Filter);

        if (shown.Count == 0)
        {
            items.Add(new ChangesPlaceholderItem(group, entries.Count == 0 ? emptyHint : NoMatchHint));
            return;
        }

        if (options.AsTree)
        {
            AddTreeRows(items, group, shown, lfsMarks, options.CollapsedFolders);
            return;
        }

        foreach (StatusEntry entry in shown)
        {
            items.Add(new ChangesFileItem(group, entry, 0, LfsOf(lfsMarks, entry)));
        }
    }

    private static List<StatusEntry> Filter(List<StatusEntry> entries, string filter)
    {
        if (string.IsNullOrWhiteSpace(filter))
        {
            return entries;
        }

        string needle = filter.Trim();
        return entries.FindAll(entry => entry.Path.Contains(needle, StringComparison.OrdinalIgnoreCase)
            || (entry.OriginalPath?.Contains(needle, StringComparison.OrdinalIgnoreCase) ?? false));
    }

    // One folder row per directory, holding the full directory path, as the demo draws it.
    private static void AddTreeRows(
        List<ChangesListItem> items,
        ChangesGroupKind group,
        List<StatusEntry> entries,
        IReadOnlyDictionary<string, LfsMark> lfsMarks,
        IReadOnlySet<string> collapsed)
    {
        var byDirectory = new Dictionary<string, List<StatusEntry>>(StringComparer.OrdinalIgnoreCase);

        foreach (StatusEntry entry in entries)
        {
            string directory = DirectoryOf(entry.Path);

            if (!byDirectory.TryGetValue(directory, out List<StatusEntry>? files))
            {
                files = [];
                byDirectory[directory] = files;
            }

            files.Add(entry);
        }

        List<string> directories = [.. byDirectory.Keys];
        directories.Sort(FileTreePathComparer.Instance);

        foreach (string directory in directories)
        {
            bool expanded = !collapsed.Contains(ChangesFolderItem.KeyOf(group, directory));
            items.Add(new ChangesFolderItem(group, directory, 0, expanded));

            if (!expanded)
            {
                continue;
            }

            foreach (StatusEntry entry in byDirectory[directory])
            {
                items.Add(new ChangesFileItem(group, entry, 1, LfsOf(lfsMarks, entry)));
            }
        }
    }

    private static string DirectoryOf(string path)
    {
        string trimmed = path.TrimEnd(PathSeparator);
        int last = trimmed.LastIndexOf(PathSeparator);
        return last < 0 ? string.Empty : trimmed[..last];
    }

    private static LfsMark? LfsOf(IReadOnlyDictionary<string, LfsMark> marks, StatusEntry entry)
    {
        return marks.TryGetValue(entry.Path, out LfsMark? mark) ? mark : null;
    }
}
