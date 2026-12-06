namespace cGitDiff.Core.Sync;

/// <summary>Pushes any local branch, or only the tags; force is always --force-with-lease with --force-if-includes, never a bare force.</summary>
public sealed record SyncPushRequest(string Remote, string Branch, bool SetUpstream, bool ForceWithLease, bool PushTags)
{
    /// <summary>The branch name on the remote when it differs from Branch, such as an upstream with another name; null means the same name.</summary>
    public string? Destination { get; init; }

    /// <summary>Pushes only the tags: no branch refspec, no upstream and no force.</summary>
    public bool TagsOnly { get; init; }

    public static SyncPushRequest ForTags(string remote)
    {
        return new SyncPushRequest(remote, string.Empty, false, false, true) { TagsOnly = true };
    }
}
