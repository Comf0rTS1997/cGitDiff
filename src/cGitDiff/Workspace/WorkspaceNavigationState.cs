namespace cGitDiff.Workspace;

/// <summary>One page in the saved history; the parameter is kept as text, which a page with a parser turns back into its request.</summary>
public sealed record WorkspaceNavigationEntry(string Page, string? Parameter);

/// <summary>The page, back stack and forward stack of one worktree.</summary>
public sealed record WorkspaceNavigationState
{
    public string? CurrentPage { get; init; }

    public string? CurrentParameter { get; init; }

    public IReadOnlyList<WorkspaceNavigationEntry> Back { get; init; } = [];

    public IReadOnlyList<WorkspaceNavigationEntry> Forward { get; init; } = [];

    /// <summary>For each page id, the text of the request that reopens it on what was selected there last in this worktree.</summary>
    public IReadOnlyDictionary<string, string> Selections { get; init; } = new Dictionary<string, string>();
}
