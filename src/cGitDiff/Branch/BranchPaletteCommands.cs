using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Wpf.Ui.Controls;
using cGitDiff.Palette;

namespace cGitDiff.Branch;

/// <summary>The branch commands of the palette and their shortcuts; none of them is available while bisecting.</summary>
public sealed class BranchPaletteCommands : IPaletteCommandSource
{
    public const string NewBranchId = "branch.new";

    private const string Category = "Branch";

    private readonly BranchActions actions;
    private readonly BranchPickerViewModel picker;

    public BranchPaletteCommands(BranchActions actions, BranchPickerViewModel picker)
    {
        this.actions = actions;
        this.picker = picker;
    }

    public IReadOnlyList<PaletteCommand> GetCommands()
    {
        return
        [
            Command(NewBranchId, "New branch…", SymbolRegular.Add24, new AsyncRelayCommand(() => actions.NewBranchAsync(null))) with
            {
                Gesture = PaletteShortcuts.Gesture(PaletteShortcut.NewBranch),
            },
            Command("branch.picker", "Open branch picker", SymbolRegular.Branch24, picker.OpenCommand) with
            {
                Gesture = PaletteShortcuts.Gesture(PaletteShortcut.BranchPicker),
            },
            Command("branch.checkout", "Checkout branch…", SymbolRegular.Checkmark24, picker.OpenCommand),
            Command("branch.checkoutRemote", "Checkout and track remote branch…", SymbolRegular.Cloud24, new RelayCommand(picker.OpenOnRemotes)),
            Command("branch.merge", "Merge into current branch…", SymbolRegular.BranchFork24, new AsyncRelayCommand(() => actions.MergeIntoCurrentAsync(null))),
            Command("branch.rebase", "Rebase current branch onto…", SymbolRegular.ArrowRepeatAll24, new AsyncRelayCommand(() => actions.RebaseCurrentOntoAsync(null))),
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
