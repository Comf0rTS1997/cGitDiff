using cGitDiff.Core.Git;

namespace cGitDiff.Core.Repo;

/// <summary>The one rule for a repository's default branch: the branch the repository's git config names, if it exists; else a remote HEAD that points at an existing branch; else develop, main or master, as a local or a remote branch.</summary>
public static class RepoDefaultBranch
{
    private const string PreferredRemote = "origin";

    private static readonly string[] FallbackNames = ["develop", "main", "master"];

    /// <summary>The full ref name of the default branch when the setting is Auto, or null when there is none.</summary>
    public static string? Resolve(IReadOnlyList<string> remoteHeadTargets, IReadOnlyList<LocalBranchInfo> branches, IReadOnlyList<RemoteBranchInfo> remoteBranches)
    {
        return Resolve(remoteHeadTargets, branches, remoteBranches, null);
    }

    /// <summary>The full ref name of the default branch; a configured name that matches an existing branch decides, and Auto decides otherwise.</summary>
    public static string? Resolve(IReadOnlyList<string> remoteHeadTargets, IReadOnlyList<LocalBranchInfo> branches, IReadOnlyList<RemoteBranchInfo> remoteBranches, string? configured)
    {
        return FromConfigured(configured, branches, remoteBranches) ?? FromRemoteHead(remoteHeadTargets, branches, remoteBranches) ?? FromFallbackNames(branches, remoteBranches);
    }

    /// <summary>Resolves again from a snapshot, taking its DefaultBranch as the remote HEAD hint, so a hand-made snapshot gets the same answer as a parsed one.</summary>
    public static string? Resolve(RepoRefs refs)
    {
        IReadOnlyList<string> hints = refs.DefaultBranch is null ? [] : [refs.DefaultBranch];
        return Resolve(hints, refs.Branches, refs.RemoteBranches, refs.ConfiguredDefaultBranch);
    }

    /// <summary>What the setting says and what is in effect for a snapshot.</summary>
    public static RepoDefaultBranchChoice ChoiceOf(RepoRefs refs)
    {
        string? configured = refs.ConfiguredDefaultBranch;
        bool isStale = configured is not null && FromConfigured(configured, refs.Branches, refs.RemoteBranches) is null;
        return new RepoDefaultBranchChoice(configured, Resolve(refs), isStale);
    }

    /// <summary>The commit of the default branch: a configured branch is taken exactly as named; with Auto the local branch of the same name wins over the remote one.</summary>
    public static GitObjectId TipOf(RepoRefs refs)
    {
        string? full = Resolve(refs);

        if (full is null)
        {
            return GitObjectId.Empty;
        }

        bool isConfigured = refs.ConfiguredDefaultBranch is not null && FromConfigured(refs.ConfiguredDefaultBranch, refs.Branches, refs.RemoteBranches) == full;
        string? name = ShortNameOf(full);
        LocalBranchInfo? local = isConfigured || name is null ? null : refs.Branches.FirstOrDefault(branch => branch.Name == name);

        if (local is not null)
        {
            return local.Id;
        }

        GitObjectId? exact = refs.Branches.Where(branch => branch.FullName == full).Select(branch => (GitObjectId?)branch.Id).FirstOrDefault()
            ?? refs.RemoteBranches.Where(branch => branch.FullName == full).Select(branch => (GitObjectId?)branch.Id).FirstOrDefault();

        return exact ?? GitObjectId.Empty;
    }

    /// <summary>The short branch name of a full ref name, without refs/heads/ or refs/remotes/remote/; null for anything else.</summary>
    public static string? ShortNameOf(string fullName)
    {
        if (fullName.StartsWith(RepoRefNames.LocalBranchPrefix, StringComparison.Ordinal))
        {
            return fullName[RepoRefNames.LocalBranchPrefix.Length..];
        }

        if (!fullName.StartsWith(RepoRefNames.RemoteBranchPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        string remoteAndBranch = fullName[RepoRefNames.RemoteBranchPrefix.Length..];
        int slash = remoteAndBranch.IndexOf('/');
        return slash < 0 ? null : remoteAndBranch[(slash + 1)..];
    }

    private static string? FromConfigured(string? configured, IReadOnlyList<LocalBranchInfo> branches, IReadOnlyList<RemoteBranchInfo> remoteBranches)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return null;
        }

        LocalBranchInfo? local = branches.FirstOrDefault(branch => branch.Name == configured);

        if (local is not null)
        {
            return local.FullName;
        }

        RemoteBranchInfo? remote = remoteBranches.FirstOrDefault(branch => branch.Name == configured);
        return remote?.FullName ?? FromFallbackNames([], remoteBranches, [configured]);
    }

    private static string? FromRemoteHead(IReadOnlyList<string> targets, IReadOnlyList<LocalBranchInfo> branches, IReadOnlyList<RemoteBranchInfo> remoteBranches)
    {
        string originPrefix = $"{RepoRefNames.RemoteBranchPrefix}{PreferredRemote}/";
        IEnumerable<string> ordered = targets.Where(target => target.StartsWith(originPrefix, StringComparison.Ordinal)).Concat(targets.Where(target => target.Length > 0));

        return ordered.FirstOrDefault(target => branches.Any(branch => branch.FullName == target) || remoteBranches.Any(branch => branch.FullName == target));
    }

    private static string? FromFallbackNames(IReadOnlyList<LocalBranchInfo> branches, IReadOnlyList<RemoteBranchInfo> remoteBranches)
    {
        return FromFallbackNames(branches, remoteBranches, FallbackNames);
    }

    private static string? FromFallbackNames(IReadOnlyList<LocalBranchInfo> branches, IReadOnlyList<RemoteBranchInfo> remoteBranches, IEnumerable<string> names)
    {
        foreach (string name in names)
        {
            LocalBranchInfo? local = branches.FirstOrDefault(branch => branch.Name == name);

            if (local is not null)
            {
                return local.FullName;
            }

            IEnumerable<RemoteBranchInfo> remotes = remoteBranches.Where(branch => branch.BranchName == name);
            RemoteBranchInfo? remote = remotes.FirstOrDefault(branch => branch.Remote == PreferredRemote) ?? remotes.FirstOrDefault();

            if (remote is not null)
            {
                return remote.FullName;
            }
        }

        return null;
    }
}
