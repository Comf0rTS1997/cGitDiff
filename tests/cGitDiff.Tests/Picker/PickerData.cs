using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;

namespace cGitDiff.Tests.Pickers;

/// <summary>Builders for the ref and worktree values the picker tests feed to fakes.</summary>
public static class PickerData
{
    private const int HexLength = 40;

    public static GitObjectId Id(int number)
    {
        return GitObjectId.Parse(number.ToString("x").PadLeft(HexLength, '0'));
    }

    public static LocalBranchInfo Local(string name)
    {
        return Local(name, null, 0, 0, null);
    }

    public static LocalBranchInfo Local(string name, string? upstream, int ahead, int behind, string? worktreePath)
    {
        return new LocalBranchInfo(name, Id(1), false, upstream, ahead, behind, false, worktreePath, DateTimeOffset.UnixEpoch);
    }

    public static LocalBranchInfo Local(string name, string? upstream, int ahead, int behind, string? worktreePath, bool upstreamGone)
    {
        return new LocalBranchInfo(name, Id(1), false, upstream, ahead, behind, upstreamGone, worktreePath, DateTimeOffset.UnixEpoch);
    }

    public static RemoteBranchInfo Remote(string name)
    {
        var slash = name.IndexOf('/');
        return new RemoteBranchInfo(name, name[..slash], Id(2), DateTimeOffset.UnixEpoch);
    }

    public static RepoRefs Refs(IReadOnlyList<LocalBranchInfo> branches, IReadOnlyList<RemoteBranchInfo> remotes, string? headBranch)
    {
        return new RepoRefs(branches, remotes, [], new RepoHeadInfo(headBranch, Id(1)), null);
    }

    public static RepoWorktreeInfo Worktree(string path, string? branch, bool isMain)
    {
        return Worktree(path, branch, isMain, false, true);
    }

    public static RepoWorktreeInfo Worktree(string path, string? branch, bool isMain, bool isLocked, bool folderExists)
    {
        var branchRef = branch is null ? null : RepoRefNames.LocalBranchPrefix + branch;
        return new RepoWorktreeInfo(path, Id(1), branchRef, branch is null, false, isLocked, isLocked ? "on a drive" : null, false, null, isMain, folderExists);
    }

    public static StashEntry Stash(int index, string message, string? branch)
    {
        return new StashEntry(index, Id(100 + index), message, branch, DateTimeOffset.UnixEpoch);
    }
}
