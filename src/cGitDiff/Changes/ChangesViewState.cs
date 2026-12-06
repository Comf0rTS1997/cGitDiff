namespace cGitDiff.Changes;

/// <summary>What the Changes page keeps per worktree: the list width and the half-written commit message.</summary>
public sealed record ChangesViewState
{
    /// <summary>The list pane width in device-independent units; 0 means the default width was never changed.</summary>
    public double ListWidth { get; init; }

    public string Summary { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    public bool SignOff { get; init; }

    public bool NoVerify { get; init; }
}
