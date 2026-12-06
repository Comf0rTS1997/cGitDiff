using System.Text;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Repo;

public sealed class RepoWorktreeListParserTests
{
    [Fact]
    public void Captured_output_yields_main_detached_prunable_and_locked_worktrees()
    {
        IReadOnlyList<RepoWorktreeInfo> worktrees = RepoWorktreeListParser.Parse(CapturedGitOutput.ReadBytes("worktree-list-porcelain-z.bin"));

        Assert.Equal(["work", "wt-detached", "wt-gone", "wt-locked"], worktrees.Select(w => w.DisplayName).ToArray());

        RepoWorktreeInfo main = worktrees[0];
        Assert.True(main.IsMain);
        Assert.Equal("main", main.BranchName);
        Assert.Equal("refs/heads/main", main.BranchRef);
        Assert.False(main.IsDetached);
        Assert.False(main.HeadId.IsEmpty);

        RepoWorktreeInfo detached = worktrees[1];
        Assert.False(detached.IsMain);
        Assert.True(detached.IsDetached);
        Assert.Null(detached.BranchRef);

        RepoWorktreeInfo gone = worktrees[2];
        Assert.True(gone.IsPrunable);
        Assert.Equal("gitdir file points to non-existent location", gone.PrunableReason);
        Assert.Equal("gone-branch", gone.BranchName);

        RepoWorktreeInfo locked = worktrees[3];
        Assert.True(locked.IsLocked);
        Assert.Equal("on a usb stick", locked.LockReason);
        Assert.False(locked.IsPrunable);
        Assert.Equal(Path.GetFullPath("C:/sample/wt-locked"), locked.Path);
    }

    [Fact]
    public void A_lock_without_a_reason_has_a_null_reason()
    {
        IReadOnlyList<RepoWorktreeInfo> worktrees = RepoWorktreeListParser.Parse(Bytes("worktree C:/x\0HEAD 2c3f2db9f13608e81b30a7b2b05137fe810dfe75\0branch refs/heads/m\0locked\0\0"));

        RepoWorktreeInfo only = Assert.Single(worktrees);
        Assert.True(only.IsLocked);
        Assert.Null(only.LockReason);
    }

    [Fact]
    public void A_bare_repository_entry_is_marked_bare()
    {
        IReadOnlyList<RepoWorktreeInfo> worktrees = RepoWorktreeListParser.Parse(Bytes("worktree C:/bare.git\0bare\0\0"));

        RepoWorktreeInfo only = Assert.Single(worktrees);
        Assert.True(only.IsBare);
        Assert.True(only.IsMain);
        Assert.True(only.HeadId.IsEmpty);
    }

    [Fact]
    public void A_missing_final_terminator_still_yields_the_last_worktree()
    {
        IReadOnlyList<RepoWorktreeInfo> worktrees = RepoWorktreeListParser.Parse(Bytes("worktree C:/a\0detached\0\0worktree C:/b\0detached"));

        Assert.Equal(2, worktrees.Count);
        Assert.True(worktrees[1].IsDetached);
    }

    [Fact]
    public void Paths_with_unicode_and_spaces_survive()
    {
        IReadOnlyList<RepoWorktreeInfo> worktrees = RepoWorktreeListParser.Parse(Bytes("worktree C:/my repos/projekt \u00e4\u00f6\u00fc\0detached\0\0"));

        Assert.Equal(Path.GetFullPath("C:/my repos/projekt \u00e4\u00f6\u00fc"), Assert.Single(worktrees).Path);
    }

    [Fact]
    public void Empty_output_has_no_worktrees()
    {
        Assert.Empty(RepoWorktreeListParser.Parse([]));
    }

    private static byte[] Bytes(string text)
    {
        return Encoding.UTF8.GetBytes(text);
    }
}
