using CommunityToolkit.Mvvm.Input;
using Wpf.Ui.Controls;
using cGitDiff.Palette;

namespace cGitDiff.Patch;

/// <summary>The Apply patch command of the palette; it is not available while bisecting.</summary>
public sealed class PatchPaletteCommands : IPaletteCommandSource
{
    public const string ApplyId = "patch.apply";

    private const string Category = "Repository";

    private readonly PatchActions actions;

    public PatchPaletteCommands(PatchActions actions)
    {
        this.actions = actions;
    }

    public IReadOnlyList<PaletteCommand> GetCommands()
    {
        return
        [
            new PaletteCommand(ApplyId, "Apply patch…", Category, new AsyncRelayCommand(actions.ApplyPatchAsync), false)
            {
                Icon = SymbolRegular.DocumentArrowRight24,
                IsAvailable = () => actions.HasRepository,
            },
        ];
    }
}
