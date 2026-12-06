using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Repo;

public sealed class RepoChangeClassifierTests
{
    [Theory]
    [InlineData("index", RepoChangeFlags.Index)]
    [InlineData("HEAD", RepoChangeFlags.Refs)]
    [InlineData("packed-refs", RepoChangeFlags.Refs)]
    [InlineData("refs/heads/main", RepoChangeFlags.Refs)]
    [InlineData("refs\\tags\\v1", RepoChangeFlags.Refs)]
    [InlineData("worktrees/wt1", RepoChangeFlags.Refs)]
    [InlineData("config", RepoChangeFlags.Config)]
    [InlineData("config.worktree", RepoChangeFlags.Config)]
    [InlineData("MERGE_HEAD", RepoChangeFlags.State)]
    [InlineData("CHERRY_PICK_HEAD", RepoChangeFlags.State)]
    [InlineData("REVERT_HEAD", RepoChangeFlags.State)]
    [InlineData("rebase-merge/msgnum", RepoChangeFlags.State)]
    [InlineData("rebase-apply", RepoChangeFlags.State)]
    [InlineData("sequencer/todo", RepoChangeFlags.State)]
    [InlineData("BISECT_LOG", RepoChangeFlags.State)]
    [InlineData("reftable/0x000000000001-0x000000000002-abcd1234.ref", RepoChangeFlags.Refs | RepoChangeFlags.State)]
    [InlineData("reftable\\tables.list", RepoChangeFlags.Refs | RepoChangeFlags.State)]
    public void Git_dir_paths_map_to_their_change_kind(string path, RepoChangeFlags expected)
    {
        Assert.Equal(expected, RepoChangeClassifier.ClassifyGitDirPath(path));
    }

    [Theory]
    [InlineData("objects/ab/cdef")]
    [InlineData("logs/HEAD")]
    [InlineData("hooks/pre-commit")]
    [InlineData("index.lock")]
    [InlineData("refs/heads/main.lock")]
    [InlineData("HEAD.lock")]
    [InlineData("reftable/tables.list.lock")]
    [InlineData("worktrees/wt1/HEAD")]
    [InlineData("ORIG_HEAD")]
    [InlineData("FETCH_HEAD")]
    [InlineData("COMMIT_EDITMSG")]
    [InlineData("modules/sub/HEAD")]
    [InlineData("")]
    public void Noise_inside_the_git_dir_is_ignored(string path)
    {
        Assert.Equal(RepoChangeFlags.None, RepoChangeClassifier.ClassifyGitDirPath(path));
    }

    [Theory]
    [InlineData("src/a.cs", RepoChangeFlags.WorkingTree)]
    [InlineData("readme.md", RepoChangeFlags.WorkingTree)]
    [InlineData("yarn.lock", RepoChangeFlags.WorkingTree)]
    [InlineData(".gitignore", RepoChangeFlags.WorkingTree)]
    [InlineData(".git/index", RepoChangeFlags.Index)]
    [InlineData(".git\\refs\\heads\\x", RepoChangeFlags.Refs)]
    [InlineData(".git/objects/aa/bb", RepoChangeFlags.None)]
    [InlineData(".git", RepoChangeFlags.None)]
    [InlineData(".", RepoChangeFlags.None)]
    public void Worktree_paths_split_into_working_tree_and_git_dir_changes(string path, RepoChangeFlags expected)
    {
        Assert.Equal(expected, RepoChangeClassifier.ClassifyWorktreePath(path));
    }
}
