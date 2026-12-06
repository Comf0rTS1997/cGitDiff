namespace cGitDiff.Palette;

/// <summary>What the palette remembers between runs: the commands used last, newest first, and the shortcut that opens search.</summary>
public sealed record PaletteSettings
{
    public const int MaxRecentCommands = 10;

    public IReadOnlyList<string> RecentCommandIds { get; init; } = [];

    /// <summary>The search shortcut as text such as "Ctrl+K"; null means the default, so a change of the default reaches everyone who never chose one.</summary>
    public string? SearchHotkey { get; init; }

    /// <summary>Moves the command to the front of the recent list, without duplicates, within the cap.</summary>
    public PaletteSettings WithRecent(string commandId)
    {
        var others = RecentCommandIds.Where(id => !string.Equals(id, commandId, StringComparison.Ordinal));
        return this with { RecentCommandIds = new[] { commandId }.Concat(others).Take(MaxRecentCommands).ToList() };
    }
}
