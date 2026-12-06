namespace cGitDiff.Core.Lfs;

/// <summary>Whether git-lfs works for a repository: its version, the clean/smudge filter and the hooks it needs.</summary>
public sealed record LfsStatus(bool IsAvailable, string? Version, bool IsFilterInstalled, IReadOnlyList<string> MissingHooks, string? Problem)
{
    public bool AreHooksInstalled => MissingHooks.Count == 0;

    public static LfsStatus Unavailable(string problem)
    {
        return new LfsStatus(false, null, false, [], problem);
    }
}
