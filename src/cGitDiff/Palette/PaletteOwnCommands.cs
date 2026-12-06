using CommunityToolkit.Mvvm.Input;
using Wpf.Ui.Controls;

namespace cGitDiff.Palette;

/// <summary>The two shortcuts that open the palette; they work while bisecting, because finding a commit is part of it.</summary>
public sealed class PaletteOwnCommands : IPaletteCommandSource
{
    private const string Category = "App";

    private readonly IPaletteLauncher launcher;

    public PaletteOwnCommands(IPaletteLauncher launcher)
    {
        this.launcher = launcher;
    }

    public IReadOnlyList<PaletteCommand> GetCommands()
    {
        return
        [
            new PaletteCommand("palette.goTo", "Go to file, commit or ref", Category, new RelayCommand(() => launcher.Open(PaletteMode.GoTo)), true)
            {
                Gesture = PaletteShortcuts.Gesture(PaletteShortcut.Palette),
                Icon = SymbolRegular.Search24,
            },
            new PaletteCommand("palette.commands", "Show all commands", Category, new RelayCommand(() => launcher.Open(PaletteMode.Commands)), true)
            {
                Gesture = PaletteShortcuts.Gesture(PaletteShortcut.PaletteCommands),
                Icon = SymbolRegular.Code24,
            },
        ];
    }
}
