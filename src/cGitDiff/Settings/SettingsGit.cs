using cGitDiff.Core.Sync;

namespace cGitDiff.Settings;

/// <summary>Settings of the Git card: where git is, how fetch and pull behave, and which tools open diffs and merges.</summary>
public sealed record SettingsGit
{
    /// <summary>Full path of git.exe, or null to find it on PATH.</summary>
    public string? GitPath { get; init; }

    /// <summary>Minutes between automatic fetches; 0 turns auto-fetch off.</summary>
    public int AutoFetchMinutes { get; init; }

    public SyncPullMode PullDefault { get; init; } = SyncPullMode.FfOnly;

    public bool PruneOnFetch { get; init; } = true;

    public string? ExternalDiffTool { get; init; }

    public string? ExternalMergeTool { get; init; }
}
