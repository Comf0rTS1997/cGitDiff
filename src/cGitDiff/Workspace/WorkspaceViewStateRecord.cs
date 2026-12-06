using System.Text.Json;

namespace cGitDiff.Workspace;

/// <summary>The saved form of all view state: for each worktree key, one JSON value per state record type.</summary>
public sealed record WorkspaceViewStateRecord
{
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, JsonElement>> Worktrees { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<string, JsonElement>>();
}
