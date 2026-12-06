using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Wpf.Ui.Controls;
using cGitDiff.Palette;

namespace cGitDiff.Worktree;

/// <summary>The worktree commands of the palette and the Alt+W shortcut; none of them is available while bisecting.</summary>
public sealed class WorktreePaletteCommands : IPaletteCommandSource
{
    private const string Category = "Worktree";

    private readonly WorktreeActions actions;
    private readonly WorktreePickerViewModel picker;

    public WorktreePaletteCommands(WorktreeActions actions, WorktreePickerViewModel picker)
    {
        this.actions = actions;
        this.picker = picker;
    }

    public IReadOnlyList<PaletteCommand> GetCommands()
    {
        return
        [
            Command("worktree.picker", "Open worktree picker", SymbolRegular.Folder24, picker.OpenCommand) with
            {
                Gesture = PaletteShortcuts.Gesture(PaletteShortcut.WorktreePicker),
            },
            Command("worktree.add", "New worktree…", SymbolRegular.Add24, new AsyncRelayCommand(actions.AddAsync)),
            Command("worktree.prune", "Prune stale worktrees…", SymbolRegular.Delete24, new AsyncRelayCommand(actions.PruneAsync)),
            Command("worktree.repair", "Repair worktree links", SymbolRegular.Wrench24, new AsyncRelayCommand(actions.RepairAsync)),
        ];
    }

    private PaletteCommand Command(string id, string title, SymbolRegular icon, ICommand command)
    {
        return new PaletteCommand(id, title, Category, command, false)
        {
            Icon = icon,
            IsAvailable = () => actions.HasRepository,
        };
    }
}
