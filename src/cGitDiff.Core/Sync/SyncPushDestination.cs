namespace cGitDiff.Core.Sync;

/// <summary>Works out which remote branch a local branch's upstream names, so a push updates the branch the user sees tracked.</summary>
public static class SyncPushDestination
{
    /// <summary>The upstream's branch name on the push remote when it differs from the local name; null means push to the same name.</summary>
    public static string? For(string branch, string? upstream, string remote)
    {
        string prefix = remote + "/";

        if (upstream is null || !upstream.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }

        string name = upstream[prefix.Length..];
        return name.Length == 0 || name == branch ? null : name;
    }
}
