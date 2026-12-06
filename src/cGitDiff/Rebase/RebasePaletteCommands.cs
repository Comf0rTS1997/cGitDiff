using CommunityToolkit.Mvvm.Input;
using Wpf.Ui.Controls;
using cGitDiff.Palette;

namespace cGitDiff.Rebase;

/// <summary>The palette entry that starts an interactive rebase; it is not available while bisecting.</summary>
public sealed class RebasePaletteCommands : IPaletteCommandSource
{
    public const string InteractiveId = "rebase.interactive";

    private const string Category = "Rebase";

    private readonly RebaseActions actions;

    public RebasePaletteCommands(RebaseActions actions)
    {
        this.actions = actions;
    }

    public IReadOnlyList<PaletteCommand> GetCommands()
    {
        return
        [
            new PaletteCommand(InteractiveId, "Interactive rebase…", Category, new AsyncRelayCommand(actions.StartFromPromptAsync), false)
            {
                Icon = SymbolRegular.ArrowSort24,
                IsAvailable = () => actions.HasRepository,
            },
        ];
    }
}
