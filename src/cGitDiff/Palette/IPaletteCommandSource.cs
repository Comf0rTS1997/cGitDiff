namespace cGitDiff.Palette;

/// <summary>Implemented by a feature to put its commands in the palette and bind their shortcuts; register it scoped.</summary>
public interface IPaletteCommandSource
{
    IReadOnlyList<PaletteCommand> GetCommands();
}
