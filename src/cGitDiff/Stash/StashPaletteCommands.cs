using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Wpf.Ui.Controls;
using cGitDiff.Palette;

namespace cGitDiff.Stash;

/// <summary>The stash commands of the palette; none of them is available while bisecting.</summary>
public sealed class StashPaletteCommands : IPaletteCommandSource
{
    private const string Category = "Stash";

    private readonly StashActions actions;
    private readonly StashPickerViewModel picker;

    public StashPaletteCommands(StashActions actions, StashPickerViewModel picker)
    {
        this.actions = actions;
        this.picker = picker;
    }

    public IReadOnlyList<PaletteCommand> GetCommands()
    {
        return
        [
            Command("stash.push", "Stash changes…", SymbolRegular.Archive24, new AsyncRelayCommand(actions.StashChangesAsync), () => actions.HasRepository),
            Command("stash.picker", "Open stash picker", SymbolRegular.Archive24, picker.OpenCommand, () => actions.HasRepository),
            Command("stash.popLatest", "Pop latest stash", SymbolRegular.ArrowUp24, new AsyncRelayCommand(picker.PopLatestAsync), () => picker.HasStashes),
        ];
    }

    private static PaletteCommand Command(string id, string title, SymbolRegular icon, ICommand command, Func<bool> isAvailable)
    {
        return new PaletteCommand(id, title, Category, command, false)
        {
            Icon = icon,
            IsAvailable = isAvailable,
        };
    }
}
