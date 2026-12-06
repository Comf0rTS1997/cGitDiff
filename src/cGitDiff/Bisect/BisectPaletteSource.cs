using Wpf.Ui.Controls;
using cGitDiff.Palette;

namespace cGitDiff.Bisect;

/// <summary>Puts the bisect commands in the palette; only the ones that work while bisecting are safe in bisect mode.</summary>
public sealed class BisectPaletteSource : IPaletteCommandSource
{
    public const string StartId = "bisect.start";
    public const string GoodId = "bisect.good";
    public const string BadId = "bisect.bad";
    public const string SkipId = "bisect.skip";
    public const string EndId = "bisect.end";

    private const string Category = "Bisect";

    private readonly BisectController controller;

    public BisectPaletteSource(BisectController controller)
    {
        this.controller = controller;
    }

    public IReadOnlyList<PaletteCommand> GetCommands()
    {
        return
        [
            new PaletteCommand(StartId, "Start bisect…", Category, controller.StartCommand, false)
            {
                Icon = SymbolRegular.BranchCompare24,
                IsAvailable = () => controller.CanStart,
            },
            new PaletteCommand(GoodId, "Bisect: mark good", Category, controller.GoodCommand, true)
            {
                Icon = SymbolRegular.Checkmark24,
                IsAvailable = () => controller.CanMark,
            },
            new PaletteCommand(BadId, "Bisect: mark bad", Category, controller.BadCommand, true)
            {
                Icon = SymbolRegular.Dismiss24,
                IsAvailable = () => controller.CanMark,
            },
            new PaletteCommand(SkipId, "Bisect: skip this commit", Category, controller.SkipCommand, true)
            {
                Icon = SymbolRegular.ArrowForward24,
                IsAvailable = () => controller.CanMark,
            },
            new PaletteCommand(EndId, "End bisect", Category, controller.EndCommand, true)
            {
                Icon = SymbolRegular.Dismiss24,
                IsAvailable = () => controller.IsActive,
            },
        ];
    }
}
