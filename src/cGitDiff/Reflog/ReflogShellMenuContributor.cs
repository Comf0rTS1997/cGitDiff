using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Menus;
using cGitDiff.Palette;
using cGitDiff.Windowing;
using Wpf.Ui.Controls;

namespace cGitDiff.Reflog;

/// <summary>Adds Undo last operation and Show reflog to the Repository section of the shell menu; while bisecting they stay in the menu, disabled with the reason.</summary>
public sealed class ReflogShellMenuContributor : IMenuShellContributor
{
    private const int UndoOrder = 10;
    private const int ShowOrder = 11;

    private readonly ReflogUndoActions undo;
    private readonly IWindowingService windows;
    private readonly IAppModeGate gate;

    public ReflogShellMenuContributor(ReflogUndoActions undo, IWindowingService windows, IAppModeGate gate)
    {
        this.undo = undo;
        this.windows = windows;
        this.gate = gate;
    }

    public IReadOnlyList<MenuItemModel> GetItems(MenuShellContext context)
    {
        if (context.Repo is not { } repo)
        {
            return [];
        }

        return
        [
            new MenuItemModel
            {
                Header = "Undo last operation",
                Icon = SymbolRegular.ArrowUndo24,
                ShortcutText = PaletteShortcuts.Text(PaletteShortcut.UndoLastOperation),
                Command = new AsyncRelayCommand(undo.UndoLastAsync),
                IsEnabled = gate.IsNormal,
                DisabledReason = gate.DisabledReason,
                Order = UndoOrder,
            },
            new MenuItemModel
            {
                Header = "Show reflog…",
                Icon = SymbolRegular.History24,
                Command = new RelayCommand(() => ReflogWindow.Open(windows, repo)),
                IsEnabled = gate.IsNormal,
                DisabledReason = gate.DisabledReason,
                Order = ShowOrder,
            },
        ];
    }
}
