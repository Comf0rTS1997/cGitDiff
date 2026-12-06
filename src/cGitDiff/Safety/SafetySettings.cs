namespace cGitDiff.Safety;

/// <summary>Protected branch patterns and the confirm toggles; the hard reset confirm has no toggle and always asks.</summary>
public sealed record SafetySettings
{
    public IReadOnlyList<string> ProtectedBranchPatterns { get; init; } = ["main", "master", "develop", "release-*"];

    public bool ConfirmDiscard { get; init; } = true;

    public bool ConfirmClean { get; init; } = true;

    public bool ConfirmDeleteBranch { get; init; } = true;

    public bool ConfirmDeleteRemoteRef { get; init; } = true;

    public bool ConfirmForcePush { get; init; } = true;

    public bool ConfirmDropStash { get; init; } = true;
}
