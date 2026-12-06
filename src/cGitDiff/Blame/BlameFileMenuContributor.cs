using cGitDiff.AppModes;
using cGitDiff.Core.Git;
using cGitDiff.Menus;
using cGitDiff.Palette;
using cGitDiff.Windowing;
using cGitDiff.Workspace;
using CommunityToolkit.Mvvm.Input;
using Wpf.Ui.Controls;

namespace cGitDiff.Blame;

/// <summary>Adds Blame and File history to every file menu of a window that shows pages.</summary>
public sealed class BlameFileMenuContributor : IMenuFileContributor
{
    public const string Group = "file.history";
    public static readonly string BlameShortcut = PaletteShortcuts.Text(PaletteShortcut.BlameFile);

    private const string BlameHeader = "Blame";
    private const string BlameThisFileHeader = "Blame this file";
    private const int BlameOrder = 100;
    private const int FileHistoryOrder = 101;

    private readonly BlameLauncher launcher;
    private readonly IWorkspace workspace;
    private readonly IAppModeGate gate;
    private readonly WindowingPageAccess pages;

    public BlameFileMenuContributor(BlameLauncher launcher, IWorkspace workspace, IAppModeGate gate, WindowingPageAccess pages)
    {
        this.launcher = launcher;
        this.workspace = workspace;
        this.gate = gate;
        this.pages = pages;
    }

    public IReadOnlyList<MenuItemModel> GetItems(MenuFileContext context)
    {
        // Both pages open in the main window, which a standalone window must not change.
        if (!pages.CanOpenPages || context.Paths.Count != 1 || workspace.Repo is null || !HasKnownRevision(context.Source))
        {
            return [];
        }

        string path = context.Paths[0];
        string? revision = RevisionOf(context.Source);
        MenuItemModel[] items =
        [
            new MenuItemModel
            {
                Header = context.Surface == MenuFileSurface.DiffMore ? BlameThisFileHeader : BlameHeader,
                Icon = SymbolRegular.TextAlignLeft24,
                ShortcutText = BlameShortcut,
                Command = new AsyncRelayCommand(() => launcher.OpenBlameAsync(path, revision, null)),
                Group = Group,
                Order = BlameOrder,
            },
            new MenuItemModel
            {
                Header = "File history",
                Icon = SymbolRegular.History24,
                Command = new AsyncRelayCommand(() => launcher.OpenFileHistoryAsync(path, revision)),
                Group = Group,
                Order = FileHistoryOrder,
            },
        ];

        return items.DisabledWhileGated(gate);
    }

    // A commit source without a commit id cannot say which revision the file is shown at, and the working copy would be the wrong answer.
    private static bool HasKnownRevision(MenuFileSource source)
    {
        return source.Kind != MenuFileSourceKind.Commit || !source.CommitId.IsEmpty;
    }

    private static string? RevisionOf(MenuFileSource source)
    {
        return source.Kind == MenuFileSourceKind.Commit && !source.CommitId.IsEmpty ? source.CommitId.ToString() : null;
    }
}
