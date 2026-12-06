using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Wpf.Ui.Controls;
using cGitDiff.Palette;

namespace cGitDiff.Lfs;

/// <summary>The LFS commands of the palette; none of them is available while bisecting.</summary>
public sealed class LfsPaletteCommands : IPaletteCommandSource
{
    public const string LockId = "lfs.lock";
    public const string UnlockId = "lfs.unlock";
    public const string TrackId = "lfs.track";
    public const string UntrackId = "lfs.untrack";

    private const string Category = "Git LFS";

    private readonly LfsActions actions;

    // The sync is taken only so that it starts with the window and stops with it.
    public LfsPaletteCommands(LfsActions actions, LfsWorkspaceSync sync)
    {
        this.actions = actions;
        _ = sync;
    }

    public IReadOnlyList<PaletteCommand> GetCommands()
    {
        return
        [
            Command(LockId, "Lock file with Git LFS…", SymbolRegular.LockClosed24, new AsyncRelayCommand(actions.LockPromptedAsync)),
            Command(UnlockId, "Unlock file with Git LFS…", SymbolRegular.LockOpen24, new AsyncRelayCommand(actions.UnlockPromptedAsync)),
            Command(TrackId, "Track pattern with Git LFS…", SymbolRegular.Document24, new AsyncRelayCommand(actions.TrackPatternPromptedAsync)),
            Command(UntrackId, "Untrack pattern from Git LFS…", SymbolRegular.DocumentDismiss24, new AsyncRelayCommand(actions.UntrackPromptedAsync)),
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
