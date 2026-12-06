using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;
using cGitDiff.Menus;
using Wpf.Ui.Controls;

namespace cGitDiff.Diff;

public sealed partial class DiffViewModel
{
    private const string MoreGroup = "diff";
    private const string WhitespaceGroup = "whitespace";
    private const string ContextGroup = "context";
    private const string DisplayGroup = "diff.display";

    // The groups sort by their first order; Blame and File history sit at 100, so the demo's order puts them above these.
    private const int MoreOrderOpen = 200;
    private const int MoreOrderExternal = 210;
    private const int MoreOrderCopy = 220;
    private const int MoreOrderSave = 230;
    private const int MoreOrderCopyPath = 240;
    private const int MoreOrderWordDiff = 300;
    private const int MoreOrderSyntax = 310;

    // The controls the header folded away come first, in the order the header shows them.
    private const string FoldedGroup = "diff.folded";
    private const string ModeGroup = "diffmode";
    private const int FoldedOrderMode = 10;
    private const int FoldedOrderWhitespace = 20;
    private const int FoldedOrderContext = 30;
    private const int FoldedOrderChanges = 40;
    private const int FoldedOrderWholeFile = 50;
    private const int FoldedOrderStep = 1;

    private static readonly int[] ContextChoices = [3, 10, 25, DiffOptions.FullFileContext];

    [RelayCommand]
    private void OpenFile()
    {
        if (Source is null)
        {
            return;
        }

        var request = new DiffFileRequest(Source.Path, 0);

        if (OpenFileRequested is not null)
        {
            RequestOpenFile(request);
        }
        else if (Location is not null && fileActions is not null)
        {
            fileActions.OpenFile(Location.Repo, Source.Path);
        }
    }

    [RelayCommand]
    private void CopyPatch()
    {
        if (Source is null)
        {
            return;
        }

        var request = new DiffPatchRequest(Source.Path, DiffPatchBuilder.BuildFilePatch(Source));

        if (CopyPatchRequested is not null)
        {
            RequestCopyPatch(request);
        }
        else
        {
            fileActions?.CopyPatch(request.Patch);
        }
    }

    [RelayCommand]
    private void CopyPath()
    {
        if (Source is not null)
        {
            fileActions?.CopyPath(Source.Path);
        }
    }

    [RelayCommand]
    private async Task SavePatchAsync()
    {
        if (Source is null)
        {
            return;
        }

        var request = new DiffPatchRequest(Source.Path, DiffPatchBuilder.BuildFilePatch(Source));

        if (SavePatchRequested is not null)
        {
            RequestSavePatch(request);
        }
        else if (fileActions is not null)
        {
            await fileActions.SavePatchAsync(request.Path, request.Patch, CancellationToken.None);
        }
    }

    [RelayCommand]
    private async Task OpenExternalToolAsync()
    {
        if (Location is not null && fileActions is not null)
        {
            await fileActions.OpenInExternalToolAsync(Location);
        }
    }

    /// <summary>The ⋯ menu: the diff's own items, then whatever file-menu contributors add for this path.</summary>
    public IReadOnlyList<MenuItemModel> BuildMoreMenu()
    {
        return BuildMoreMenu([]);
    }

    /// <summary>The ⋯ menu with the controls the header folded into it, so a narrow header takes no action away.</summary>
    public IReadOnlyList<MenuItemModel> BuildMoreMenu(IReadOnlyList<string> foldedIds)
    {
        bool hasFile = Source is not null;
        bool hasRepo = Location is not null;
        var items = new List<MenuItemModel>
        {
            MoreItem("Open file", SymbolRegular.Open24, OpenFileCommand, hasFile && (hasRepo || OpenFileRequested is not null), MoreOrderOpen),
            MoreItem("Open in external diff tool", SymbolRegular.WindowNew24, OpenExternalToolCommand, hasRepo, MoreOrderExternal),
            MoreItem("Copy patch", SymbolRegular.Copy24, CopyPatchCommand, hasFile, MoreOrderCopy),
            MoreItem("Save patch…", SymbolRegular.Save24, SavePatchCommand, hasFile, MoreOrderSave),
            MoreItem("Copy path", SymbolRegular.Copy24, CopyPathCommand, hasFile, MoreOrderCopyPath),
            DisplayItem("Word-level highlights", ToggleWordDiffCommand, DisplaySettings.WordDiff, MoreOrderWordDiff),
            DisplayItem("Syntax highlighting", ToggleSyntaxCommand, DisplaySettings.SyntaxHighlighting, MoreOrderSyntax),
        };

        items.AddRange(foldedIds.SelectMany(FoldedItems));
        items.AddRange(ContributedItems());
        return MenuMerger.Merge(items);
    }

    private IEnumerable<MenuItemModel> FoldedItems(string foldedId)
    {
        return foldedId switch
        {
            DiffHeaderFold.Mode => [ModeItem("Inline", DiffViewMode.Inline, IsInline, FoldedOrderMode), ModeItem("Split", DiffViewMode.Split, IsSplit, FoldedOrderMode + FoldedOrderStep)],
            DiffHeaderFold.Whitespace => [FoldedItem(WhitespaceLabel, FoldedOrderWhitespace, BuildWhitespaceMenu())],
            DiffHeaderFold.Context => [FoldedItem(ContextLabel, FoldedOrderContext, BuildContextMenu()) with { IsEnabled = IsContextActive, DisabledReason = ContextInactiveReason }],
            DiffHeaderFold.Changes =>
            [
                FoldedItem("Previous change", FoldedOrderChanges, PreviousChangeCommand),
                FoldedItem("Next change", FoldedOrderChanges + FoldedOrderStep, NextChangeCommand),
            ],
            DiffHeaderFold.WholeFile => [FoldedItem(WholeFileToolTip, FoldedOrderWholeFile, ToggleWholeFileCommand)],
            _ => [],
        };
    }

    private MenuItemModel ModeItem(string header, DiffViewMode mode, bool isChecked, int order)
    {
        return new MenuItemModel { Header = header, Command = SetModeCommand, CommandParameter = mode, IsChecked = isChecked, RadioGroup = ModeGroup, Group = FoldedGroup, Order = order };
    }

    private static MenuItemModel FoldedItem(string header, int order, IReadOnlyList<MenuItemModel> children)
    {
        return new MenuItemModel { Header = header, Children = children, Group = FoldedGroup, Order = order };
    }

    private static MenuItemModel FoldedItem(string header, int order, System.Windows.Input.ICommand command)
    {
        return new MenuItemModel { Header = header, Command = command, Group = FoldedGroup, Order = order };
    }

    private static MenuItemModel DisplayItem(string header, System.Windows.Input.ICommand command, bool isChecked, int order)
    {
        return new MenuItemModel { Header = header, Command = command, IsChecked = isChecked, Group = DisplayGroup, Order = order };
    }

    private static MenuItemModel MoreItem(string header, SymbolRegular icon, System.Windows.Input.ICommand command, bool isEnabled, int order)
    {
        return new MenuItemModel { Header = header, Icon = icon, Command = command, IsEnabled = isEnabled, Group = MoreGroup, Order = order };
    }

    private IEnumerable<MenuItemModel> ContributedItems()
    {
        if (Location is null || Source is null || SourceOf(Location.Target, menuCommit) is not { } menuSource)
        {
            return [];
        }

        var context = new MenuFileContext(Location.Repo, [Source.Path], menuSource) { Surface = MenuFileSurface.DiffMore };
        return menuContributors.SelectMany(contributor => contributor.GetItems(context));
    }

    // A range or a stash is the commit its new side resolves to; when that is unknown no source is offered, rather than one that would open the working copy.
    private static MenuFileSource? SourceOf(DiffTarget target, GitObjectId? resolvedCommit)
    {
        return target switch
        {
            DiffTarget.WorkingTreeVsIndex or DiffTarget.CommitVsWorkingTree => MenuFileSource.WorkingTree,
            DiffTarget.IndexVsHead => MenuFileSource.Index,
            DiffTarget.CommitVsFirstParent commit => MenuFileSource.Commit(commit.Id),
            DiffTarget.CommitVsParent commit => MenuFileSource.Commit(commit.Id),
            DiffTarget.StashCommit stash => MenuFileSource.Commit(stash.Id),
            _ => resolvedCommit is { } id ? MenuFileSource.Commit(id) : null,
        };
    }

    /// <summary>Finds the commit behind the new side of a range or a stash, for the file menu; other targets need none.</summary>
    private async Task<GitObjectId?> ResolveMenuCommitAsync(DiffLocation target, CancellationToken cancellationToken)
    {
        if (contents is null || target.Target is not (DiffTarget.CommitRange or DiffTarget.StashChanges))
        {
            return null;
        }

        return await contents.ResolveNewSideCommitAsync(target.Repo, target.Target, cancellationToken);
    }

    public IReadOnlyList<MenuItemModel> BuildWhitespaceMenu()
    {
        return
        [
            WhitespaceItem("Show whitespace changes", DiffWhitespaceMode.Show),
            WhitespaceItem("Ignore changes in amount of whitespace", DiffWhitespaceMode.IgnoreChanges),
            WhitespaceItem("Ignore all whitespace", DiffWhitespaceMode.IgnoreAll),
        ];
    }

    private MenuItemModel WhitespaceItem(string header, DiffWhitespaceMode whitespace)
    {
        return new MenuItemModel
        {
            Header = header,
            Command = SetWhitespaceCommand,
            CommandParameter = whitespace,
            RadioGroup = WhitespaceGroup,
            IsChecked = Options.Whitespace == whitespace,
        };
    }

    public IReadOnlyList<MenuItemModel> BuildContextMenu()
    {
        return ContextChoices.Select(ContextItem).ToList();
    }

    private MenuItemModel ContextItem(int lines)
    {
        string header = lines == DiffOptions.FullFileContext ? "Full file" : $"{lines} lines";
        return new MenuItemModel
        {
            Header = header,
            Command = SetContextCommand,
            CommandParameter = lines,
            RadioGroup = ContextGroup,
            IsChecked = Options.ContextLines == lines,
        };
    }
}
