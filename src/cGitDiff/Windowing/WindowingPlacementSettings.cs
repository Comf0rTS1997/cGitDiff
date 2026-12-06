using cGitDiff.Shell;

namespace cGitDiff.Windowing;

/// <summary>Where each kind of window sat when it last closed, keyed by the type name of the window.</summary>
public sealed record WindowingPlacementSettings
{
    public IReadOnlyDictionary<string, ShellWindowPlacement> Windows { get; init; } = new Dictionary<string, ShellWindowPlacement>();

    public WindowingPlacementSettings WithWindow(string key, ShellWindowPlacement placement)
    {
        var updated = new Dictionary<string, ShellWindowPlacement>(Windows, StringComparer.Ordinal) { [key] = placement };
        return this with { Windows = updated };
    }
}
