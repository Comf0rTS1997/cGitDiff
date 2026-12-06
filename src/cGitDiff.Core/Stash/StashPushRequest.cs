namespace cGitDiff.Core.Stash;

/// <summary>What to stash; empty Paths means everything, and a null Message lets git write the default one.</summary>
public sealed record StashPushRequest(string? Message, bool IncludeUntracked, bool KeepIndex, bool StagedOnly, IReadOnlyList<string> Paths);
