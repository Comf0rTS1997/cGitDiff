using cGitDiff.Core.Git;

namespace cGitDiff.Core.Status;

/// <summary>The `# branch.*` header lines of porcelain v2; Branch is null when HEAD is detached.</summary>
public sealed record StatusBranchHeader(string? Branch, GitObjectId HeadId, string? Upstream, int Ahead, int Behind)
{
    public bool IsDetached => Branch is null;

    public bool HasUpstream => Upstream is not null;

    /// <summary>True when an upstream is configured but its remote branch no longer exists, so Ahead and Behind mean nothing.</summary>
    public bool UpstreamGone { get; init; }
}
