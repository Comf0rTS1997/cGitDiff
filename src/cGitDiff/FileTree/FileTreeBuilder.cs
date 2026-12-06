using System.Windows.Input;

namespace cGitDiff.FileTree;

/// <summary>Flattens a file list into one folder row per directory with that directory's files under it, so the list virtualizes as a single level.</summary>
public static class FileTreeBuilder
{
    /// <summary>Device-independent width a file under a folder row is indented by, which puts its text 28 from the list edge as in the demo.</summary>
    public const double IndentStep = 20;

    private const char PathSeparator = '/';

    /// <summary>The folder rows in path order, each followed by its files unless the folder is in the collapsed set.</summary>
    public static IReadOnlyList<object> Build<TFile>(IReadOnlyList<TFile> files, Func<TFile, string> pathOf, IReadOnlySet<string> collapsed, ICommand toggleCommand)
        where TFile : class
    {
        Dictionary<string, List<TFile>> byFolder = GroupByFolder(files, pathOf);
        List<string> folders = [.. byFolder.Keys];
        folders.Sort(FileTreePathComparer.Instance);
        var rows = new List<object>(files.Count + folders.Count);

        foreach (string folder in folders)
        {
            bool expanded = !collapsed.Contains(folder);
            rows.Add(new FileTreeFolderRow(folder, expanded, toggleCommand));

            if (expanded)
            {
                rows.AddRange(byFolder[folder]);
            }
        }

        return rows;
    }

    // Sorted once by path first, so each folder's files arrive in order and no folder is sorted again.
    private static Dictionary<string, List<TFile>> GroupByFolder<TFile>(IReadOnlyList<TFile> files, Func<TFile, string> pathOf)
        where TFile : class
    {
        var sorted = new (string Path, TFile File)[files.Count];

        for (int i = 0; i < files.Count; i++)
        {
            sorted[i] = (pathOf(files[i]), files[i]);
        }

        Array.Sort(sorted, static (left, right) => FileTreePathComparer.Instance.Compare(left.Path, right.Path));
        var byFolder = new Dictionary<string, List<TFile>>(StringComparer.OrdinalIgnoreCase);

        foreach ((string path, TFile file) in sorted)
        {
            string folder = FolderOf(path);

            if (!byFolder.TryGetValue(folder, out List<TFile>? members))
            {
                members = [];
                byFolder[folder] = members;
            }

            members.Add(file);
        }

        return byFolder;
    }

    private static string FolderOf(string path)
    {
        string trimmed = path.TrimEnd(PathSeparator);
        int last = trimmed.LastIndexOf(PathSeparator);
        return last < 0 ? string.Empty : trimmed[..last];
    }
}
