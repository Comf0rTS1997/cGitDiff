using CommunityToolkit.Mvvm.Input;
using cGitDiff.Palette;
using cGitDiff.Windowing;
using cGitDiff.Workspace;
using Wpf.Ui.Controls;

namespace cGitDiff.Reflog;

/// <summary>The palette entries of undo and the reflog window; neither is available while bisecting.</summary>
public sealed class ReflogPaletteCommands : IPaletteCommandSource
{
    public const string UndoId = "reflog.undo";
    public const string ShowId = "reflog.show";

    private const string Category = "Repository";

    private readonly ReflogUndoActions undo;
    private readonly IWorkspace workspace;
    private readonly IWindowingService windows;

    public ReflogPaletteCommands(ReflogUndoActions undo, IWorkspace workspace, IWindowingService windows)
    {
        this.undo = undo;
        this.workspace = workspace;
        this.windows = windows;
    }

    public IReadOnlyList<PaletteCommand> GetCommands()
    {
        return
        [
            new PaletteCommand(UndoId, "Undo last operation", Category, new AsyncRelayCommand(undo.UndoLastAsync), false)
            {
                Gesture = PaletteShortcuts.Gesture(PaletteShortcut.UndoLastOperation),
                Icon = SymbolRegular.ArrowUndo24,
                IsAvailable = () => undo.HasRepository,
                IsSuppressedInTextInput = true,
            },
            new PaletteCommand(ShowId, "Show reflog", Category, new RelayCommand(ShowReflog), false)
            {
                Icon = SymbolRegular.History24,
                IsAvailable = () => workspace.Repo is not null,
            },
        ];
    }

    private void ShowReflog()
    {
        if (workspace.Repo is { } repo)
        {
            ReflogWindow.Open(windows, repo);
        }
    }
}
