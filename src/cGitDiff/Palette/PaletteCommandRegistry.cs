
namespace cGitDiff.Palette;

/// <summary>Collects every command all sources contribute and refuses duplicate ids or gestures, or a gesture the labels show differently.</summary>
public sealed class PaletteCommandRegistry
{
    public PaletteCommandRegistry(IEnumerable<IPaletteCommandSource> sources)
    {
        var all = sources.SelectMany(source => source.GetCommands()).ToList();
        EnsureUnique(all);
        Commands = all;
    }

    public IReadOnlyList<PaletteCommand> Commands { get; }

    /// <summary>The commands the palette lists now: available ones, and only the bisect-safe ones while bisecting.</summary>
    public IReadOnlyList<PaletteCommand> GetListed(bool isBisecting)
    {
        return Commands.Where(command => command.CheckAvailable() && (!isBisecting || command.IsBisectSafe)).ToList();
    }

    private static void EnsureUnique(IReadOnlyList<PaletteCommand> commands)
    {
        var duplicateIds = commands.GroupBy(command => command.Id, StringComparer.Ordinal).Where(group => group.Count() > 1).Select(group => group.Key);
        var duplicateGestures = commands
            .Where(command => command.Gesture is not null)
            .GroupBy(command => (command.Gesture!.Key, command.Gesture.Modifiers))
            .Where(group => group.Count() > 1)
            .Select(group => $"{group.Key.Modifiers}+{group.Key.Key} ({string.Join(", ", group.Select(command => command.Id))})");

        var shownDifferently = PaletteShortcuts.Mismatches(commands).Select(mismatch => $"label gesture {mismatch}");
        var problems = duplicateIds.Select(id => $"command id {id}").Concat(duplicateGestures.Select(gesture => $"gesture {gesture}")).Concat(shownDifferently).ToList();
        if (problems.Count > 0)
        {
            throw new InvalidOperationException($"Palette commands must be declared once; duplicates: {string.Join("; ", problems)}.");
        }
    }
}
