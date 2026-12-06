using System.IO;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Conflict;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Staging;
using cGitDiff.Core.Status;
using cGitDiff.Menus;
using cGitDiff.Palette;
using cGitDiff.Platform;
using cGitDiff.Workspace;
using Wpf.Ui.Controls;

namespace cGitDiff.Changes;

/// <summary>Builds the group, file and selection menus of the Changes page and appends what other features contribute to the file menu.</summary>
public sealed class ChangesMenuFactory
{
    private const int HeadingOrder = -1;
    private const string StageGroup = "stage";
    private const string StashGroup = "stash";
    private const string IgnoreGroup = "ignore";
    private const string OpenGroup = "open";
    private const char FolderMark = '/';
    private const string NothingStaged = "Nothing is staged.";
    private const string NothingToStage = "Nothing to stage.";
    private const string NoTrackedChanges = "There are no tracked changes.";
    private const string NoUntracked = "There are no untracked files.";
    private const string OnlyUntrackedCanBeIgnored = "Only untracked files can be ignored. Remove a tracked file from the index first.";
    private const string MissingFile = "The file is not on disk.";
    private static readonly string StageShortcut = PaletteShortcuts.Text(PaletteShortcut.StageAll);
    private static readonly string SpaceShortcut = PaletteShortcuts.Text(PaletteShortcut.ToggleStage);
    private const string PrivateIgnoreHeader = "Ignore privately (.git/info/exclude)";

    private readonly IWorkspace workspace;
    private readonly ChangesOperations operations;
    private readonly IPlatformClipboardService clipboard;
    private readonly ChangesLauncher launcher;
    private readonly IWorkspaceNavigator navigator;
    private readonly IEnumerable<IMenuFileContributor> contributors;

    public ChangesMenuFactory(
        IWorkspace workspace,
        ChangesOperations operations,
        IPlatformClipboardService clipboard,
        ChangesLauncher launcher,
        IWorkspaceNavigator navigator,
        IEnumerable<IMenuFileContributor> contributors)
    {
        this.workspace = workspace;
        this.operations = operations;
        this.clipboard = clipboard;
        this.launcher = launcher;
        this.navigator = navigator;
        this.contributors = contributors;
    }

    public IReadOnlyList<MenuItemModel> BuildGroupMenu(ChangesGroupKind group, ChangesCounts counts)
    {
        return group switch
        {
            ChangesGroupKind.Staged => StagedGroupMenu(counts),
            ChangesGroupKind.Unstaged => UnstagedGroupMenu(counts),
            _ => [],
        };
    }

    public IReadOnlyList<MenuItemModel> BuildFileMenu(ChangesFileItem item, IReadOnlyList<ChangesFileItem> selection)
    {
        bool isMulti = selection.Count > 1 && selection.Contains(item);
        IReadOnlyList<ChangesFileItem> files = isMulti ? selection : [item];
        List<MenuItemModel> hostItems = isMulti ? SelectionItems(files) : SingleFileItems(item);
        return MenuMerger.Merge(hostItems.Concat(Contributed(files, item.Group)));
    }

    private IReadOnlyList<MenuItemModel> StagedGroupMenu(ChangesCounts counts)
    {
        bool any = counts.Staged > 0;
        return
        [
            Item("Unstage all", SymbolRegular.Subtract24, new AsyncRelayCommand(operations.UnstageAllAsync), any, NothingStaged),
            Item("Stash staged changes", SymbolRegular.Archive24, new AsyncRelayCommand(operations.StashStagedAsync), any, NothingStaged),
        ];
    }

    private IReadOnlyList<MenuItemModel> UnstagedGroupMenu(ChangesCounts counts)
    {
        bool any = counts.Unstaged > 0;
        return
        [
            Item("Stage all", SymbolRegular.Add24, new AsyncRelayCommand(operations.StageAllAsync), any, NothingToStage) with { ShortcutText = StageShortcut },
            Item("Stash unstaged changes", SymbolRegular.Archive24, new AsyncRelayCommand(operations.StashUnstagedAsync), any, NothingToStage),
            MenuItemModel.Separator(),
            Item("Discard all unstaged changes\u2026", SymbolRegular.ArrowUndo24, new AsyncRelayCommand(operations.DiscardAllUnstagedAsync), counts.UnstagedTracked > 0, NoTrackedChanges) with { IsDanger = true },
            Item("Clean untracked files\u2026", SymbolRegular.Delete24, new AsyncRelayCommand(operations.CleanUntrackedAsync), counts.Untracked > 0, NoUntracked) with { IsDanger = true },
        ];
    }

    private static MenuItemModel Item(string header, SymbolRegular icon, System.Windows.Input.ICommand command, bool enabled, string reason)
    {
        return new MenuItemModel { Header = header, Icon = icon, Command = command, IsEnabled = enabled, DisabledReason = enabled ? null : reason };
    }

    private List<MenuItemModel> SelectionItems(IReadOnlyList<ChangesFileItem> files)
    {
        List<StatusEntry> unstaged = EntriesIn(files, ChangesGroupKind.Unstaged);
        List<StatusEntry> staged = EntriesIn(files, ChangesGroupKind.Staged);
        List<StatusEntry> all = [.. files.Select(file => file.Entry).DistinctBy(entry => entry.Path)];
        string paths = string.Join(Environment.NewLine, all.Select(entry => entry.Path));
        return
        [
            new MenuItemModel { Header = $"{all.Count} files selected", IsHeading = true, Group = StageGroup, Order = HeadingOrder },
            Entry(StageGroup, 0, $"Stage {Count(unstaged.Count)}", SymbolRegular.Add24, new AsyncRelayCommand(() => operations.StageAsync(unstaged)), unstaged.Count > 0, NothingToStage),
            Entry(StageGroup, 1, $"Unstage {Count(staged.Count)}", SymbolRegular.Subtract24, new AsyncRelayCommand(() => operations.UnstageAsync(staged)), staged.Count > 0, NothingStaged),
            Entry(StashGroup, 10, $"Stash {all.Count} selected files", SymbolRegular.Archive24, new AsyncRelayCommand(() => operations.StashPathsAsync(all)), true, string.Empty),
            Entry(OpenGroup, 20, "Copy paths", SymbolRegular.Copy24, new RelayCommand(() => clipboard.SetText(paths)), true, string.Empty),
        ];
    }

    private List<MenuItemModel> SingleFileItems(ChangesFileItem item)
    {
        if (item.IsConflict)
        {
            return [Entry(StageGroup, 0, "Resolve\u2026", SymbolRegular.Merge24, new AsyncRelayCommand(() => OpenConflictAsync(item)), true, string.Empty)];
        }

        var items = new List<MenuItemModel>();
        var entries = new List<StatusEntry> { item.Entry };

        if (item.Group == ChangesGroupKind.Unstaged)
        {
            items.Add(Entry(StageGroup, 0, "Stage", SymbolRegular.Add24, new AsyncRelayCommand(() => operations.StageAsync(entries)), true, string.Empty) with { ShortcutText = SpaceShortcut });
            items.Add(Entry(StageGroup, 1, "Discard changes\u2026", SymbolRegular.ArrowUndo24, new AsyncRelayCommand(() => operations.DiscardAsync(entries)), true, string.Empty) with { IsDanger = true });
        }
        else
        {
            items.Add(Entry(StageGroup, 0, "Unstage", SymbolRegular.Subtract24, new AsyncRelayCommand(() => operations.UnstageAsync(entries)), true, string.Empty) with { ShortcutText = SpaceShortcut });
        }

        items.Add(Entry(StashGroup, 10, "Stash this file", SymbolRegular.Archive24, new AsyncRelayCommand(() => operations.StashPathsAsync(entries)), true, string.Empty));
        items.Add(IgnoreMenu(item));
        items.AddRange(OpenItems(item));
        return items;
    }

    private MenuItemModel IgnoreMenu(ChangesFileItem item)
    {
        bool allowed = item.Entry.IsUntracked;
        IReadOnlyList<string> patterns = IgnorePatterns(item.Path);
        List<MenuItemModel> children = [.. patterns.Select(pattern => IgnoreEntry(pattern, StagingIgnoreTarget.GitIgnore, pattern))];
        children.Add(MenuItemModel.Separator());
        children.Add(MenuItemModel.Submenu(PrivateIgnoreHeader, [.. patterns.Select(pattern => IgnoreEntry(pattern, StagingIgnoreTarget.InfoExclude, pattern))]));
        return new MenuItemModel
        {
            Header = "Ignore",
            Icon = SymbolRegular.EyeOff24,
            Children = children,
            IsEnabled = allowed,
            DisabledReason = allowed ? null : OnlyUntrackedCanBeIgnored,
            Group = IgnoreGroup,
            Order = 20,
        };
    }

    private MenuItemModel IgnoreEntry(string header, StagingIgnoreTarget target, string pattern)
    {
        return new MenuItemModel { Header = header, Command = new AsyncRelayCommand(() => operations.IgnoreAsync(pattern, target)) };
    }

    private IEnumerable<MenuItemModel> OpenItems(ChangesFileItem item)
    {
        string? root = workspace.Repo?.WorktreeRoot;
        string full = root is null ? item.Path : Path.Combine(root, item.Path);
        bool exists = File.Exists(full) || Directory.Exists(full);
        yield return Entry(OpenGroup, 30, "Open", SymbolRegular.Open24, new RelayCommand(() => launcher.OpenFile(full)), exists, MissingFile);
        yield return Entry(OpenGroup, 31, "Reveal in File Explorer", SymbolRegular.FolderOpen24, new RelayCommand(() => launcher.ShowInExplorer(full)), exists, MissingFile);
        yield return Entry(OpenGroup, 32, "Copy path", SymbolRegular.Copy24, new RelayCommand(() => clipboard.SetText(item.Path)), true, string.Empty);
    }

    private IEnumerable<MenuItemModel> Contributed(IReadOnlyList<ChangesFileItem> files, ChangesGroupKind group)
    {
        if (workspace.Repo is not { } repo)
        {
            return [];
        }

        MenuFileSource source = group == ChangesGroupKind.Staged && files.All(file => file.Group == ChangesGroupKind.Staged) ? MenuFileSource.Index : MenuFileSource.WorkingTree;
        var context = new MenuFileContext(repo, [.. files.Select(file => file.Path).Distinct(StringComparer.Ordinal)], source);
        return contributors.SelectMany(contributor => contributor.GetItems(context));
    }

    private Task OpenConflictAsync(ChangesFileItem item)
    {
        return navigator.NavigateAsync(WorkspacePageKeys.Conflict, new ConflictPageRequest(item.Path));
    }

    private static MenuItemModel Entry(string group, int order, string header, SymbolRegular icon, System.Windows.Input.ICommand command, bool enabled, string reason)
    {
        return Item(header, icon, command, enabled, reason) with { Group = group, Order = order };
    }

    private static List<StatusEntry> EntriesIn(IReadOnlyList<ChangesFileItem> files, ChangesGroupKind group)
    {
        return [.. files.Where(file => file.Group == group).Select(file => file.Entry)];
    }

    private static string Count(int count)
    {
        return count == 1 ? "1 file" : $"{count} files";
    }

    private static IReadOnlyList<string> IgnorePatterns(string path)
    {
        bool isFolder = path.EndsWith(FolderMark);
        string trimmed = path.TrimEnd(FolderMark);
        int slash = trimmed.LastIndexOf(FolderMark);
        string name = slash < 0 ? trimmed : trimmed[(slash + 1)..];

        if (isFolder)
        {
            return [trimmed + FolderMark];
        }

        var patterns = new List<string> { name };
        string extension = Path.GetExtension(name);

        if (extension.Length > 0 && extension.Length < name.Length)
        {
            patterns.Add("*" + extension);
        }

        if (slash > 0)
        {
            patterns.Add(trimmed[..slash] + FolderMark);
        }

        return patterns;
    }
}
