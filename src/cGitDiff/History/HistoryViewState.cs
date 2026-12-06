namespace cGitDiff.History;

/// <summary>What one worktree remembers about its History page; null values fall back to the settings defaults.</summary>
public sealed record HistoryViewState
{
    public HistoryViewKind? View { get; init; }

    public HistoryScopeKind? Scope { get; init; }

    /// <summary>Height of the details pane in device-independent pixels; 0 uses the default.</summary>
    public double DetailsHeight { get; init; }
}
