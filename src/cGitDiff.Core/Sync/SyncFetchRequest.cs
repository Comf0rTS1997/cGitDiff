namespace cGitDiff.Core.Sync;

/// <summary>What to fetch; a null Remote fetches all remotes, and NonInteractive keeps credential prompts from opening for a background fetch.</summary>
public sealed record SyncFetchRequest(string? Remote, bool Prune)
{
    public bool NonInteractive { get; init; }

    /// <summary>One branch of Remote to fetch on its own into its remote-tracking ref; Prune does not apply then.</summary>
    public string? Branch { get; init; }
}
