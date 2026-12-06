using cGitDiff.Core.Conflict;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Status;

namespace cGitDiff.Tests.Conflict;

public sealed class ConflictServiceTests : IDisposable
{
    private const string Path = "notes.txt";

    private readonly TempRepo repo = TempRepo.Init();
    private readonly ConflictService service = new(GitTestContext.Shared.Clients);

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task A_content_conflict_lists_reads_and_parses_with_all_three_versions()
    {
        repo.CreateMergeConflict(Path, "side");
        RepoContext context = await OpenAsync();

        ConflictFileEntry entry = Assert.Single(await service.ListAsync(context, CancellationToken.None));
        ConflictFileContent content = await service.ReadAsync(context, Path, CancellationToken.None);

        Assert.Equal(new ConflictFileEntry(Path, StatusConflictKind.BothModified, false), entry);
        Assert.True(entry.IsContentConflict);
        Assert.Equal("base\n", content.BaseText);
        Assert.Equal("main\n", content.OursText);
        Assert.Equal("side\n", content.TheirsText);
        Assert.NotNull(content.Document);
        Assert.Equal(1, content.Document.ChunkCount);
        Assert.Equal(["main\n"], content.Document.Chunks[0].Ours);
        Assert.Equal(["side\n"], content.Document.Chunks[0].Theirs);
        Assert.False(content.IsBinary);
    }

    [Fact]
    public async Task A_clean_repository_has_no_conflicts_and_a_resolved_path_reads_as_none()
    {
        repo.CommitFile(Path, "one\n", "first");
        RepoContext context = await OpenAsync();

        Assert.Empty(await service.ListAsync(context, CancellationToken.None));
        Assert.Equal(StatusConflictKind.None, (await service.ReadAsync(context, Path, CancellationToken.None)).Kind);
    }

    [Theory]
    [InlineData(ConflictSide.Ours, "main\n", "")]
    [InlineData(ConflictSide.Theirs, "side\n", "M  notes.txt")]
    public async Task Taking_a_side_replaces_the_file_and_stages_it(ConflictSide side, string expected, string status)
    {
        repo.CreateMergeConflict(Path, "side");
        RepoContext context = await OpenAsync();

        await service.TakeAsync(context, Path, side, CancellationToken.None);

        Assert.Equal(expected, File.ReadAllText(System.IO.Path.Combine(repo.Path, Path)));
        Assert.Empty(await service.ListAsync(context, CancellationToken.None));
        Assert.Equal(status, repo.Git("status", "--porcelain"));
    }

    [Theory]
    [InlineData(ConflictResolution.Ours, "head\nmain\ntail\n")]
    [InlineData(ConflictResolution.Theirs, "head\nside\ntail\n")]
    [InlineData(ConflictResolution.OursThenTheirs, "head\nmain\nside\ntail\n")]
    [InlineData(ConflictResolution.TheirsThenOurs, "head\nside\nmain\ntail\n")]
    public async Task Resolving_a_chunk_then_marking_resolved_writes_the_text_and_stages_it(ConflictResolution resolution, string expected)
    {
        repo.CommitFile(Path, "head\nbase\ntail\n", "base");
        repo.CheckoutNew("side");
        repo.CommitFile(Path, "head\nside\ntail\n", "side");
        repo.Checkout("main");
        repo.CommitFile(Path, "head\nmain\ntail\n", "main");
        Assert.NotEqual(0, repo.Merge("side", true).ExitCode);
        RepoContext context = await OpenAsync();
        ConflictFileContent content = await service.ReadAsync(context, Path, CancellationToken.None);

        string resolved = content.Document!.Render([resolution]);
        await service.MarkResolvedAsync(context, Path, resolved, CancellationToken.None);

        Assert.Equal(expected, File.ReadAllText(System.IO.Path.Combine(repo.Path, Path)));
        Assert.Empty(await service.ListAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task A_hand_edited_result_is_saved_as_given()
    {
        repo.CreateMergeConflict(Path, "side");
        RepoContext context = await OpenAsync();

        await service.MarkResolvedAsync(context, Path, "merged by hand\n", CancellationToken.None);

        Assert.Equal("merged by hand\n", File.ReadAllText(System.IO.Path.Combine(repo.Path, Path)));
        Assert.Empty(await service.ListAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task A_diff3_conflict_keeps_the_common_ancestor_per_chunk()
    {
        repo.Git("config", "merge.conflictstyle", "diff3");
        repo.CreateMergeConflict(Path, "side");
        RepoContext context = await OpenAsync();

        ConflictFileContent content = await service.ReadAsync(context, Path, CancellationToken.None);

        Assert.True(content.Document!.HasBase);
        Assert.Equal(["base\n"], content.Document.Chunks[0].Base);
    }

    [Fact]
    public async Task Both_sides_adding_the_file_is_a_content_conflict_without_a_base()
    {
        repo.CommitFile("seed.txt", "seed\n", "seed");
        repo.CheckoutNew("side");
        repo.CommitFile(Path, "side\n", "side adds");
        repo.Checkout("main");
        repo.CommitFile(Path, "main\n", "main adds");
        repo.Merge("side", true);
        RepoContext context = await OpenAsync();

        ConflictFileContent content = await service.ReadAsync(context, Path, CancellationToken.None);

        Assert.Equal(StatusConflictKind.BothAdded, content.Kind);
        Assert.Null(content.BaseText);
        Assert.Equal("main\n", content.OursText);
        Assert.Equal(1, content.Document!.ChunkCount);
    }

    [Fact]
    public async Task A_file_we_deleted_and_they_changed_can_be_kept_or_deleted()
    {
        CreateDeleteModifyConflict(deleteOnMain: true);
        RepoContext context = await OpenAsync();

        ConflictFileContent content = await service.ReadAsync(context, Path, CancellationToken.None);
        await service.KeepAsync(context, Path, CancellationToken.None);

        Assert.Equal(StatusConflictKind.DeletedByUs, content.Kind);
        Assert.Null(content.OursText);
        Assert.Equal("changed\n", content.TheirsText);
        Assert.Equal("A  " + Path, repo.Git("status", "--porcelain").Split('\n')[0].TrimEnd('\r').Replace("M ", "A "));
        Assert.Empty(await service.ListAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task Deleting_a_delete_modify_conflict_removes_the_file()
    {
        CreateDeleteModifyConflict(deleteOnMain: false);
        RepoContext context = await OpenAsync();

        Assert.Equal(StatusConflictKind.DeletedByThem, (await service.ReadAsync(context, Path, CancellationToken.None)).Kind);
        await service.DeleteAsync(context, Path, CancellationToken.None);

        Assert.False(File.Exists(System.IO.Path.Combine(repo.Path, Path)));
        Assert.Empty(await service.ListAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task A_file_with_binary_content_is_flagged_and_has_no_text()
    {
        repo.CommitFile("data.bin", "base\n", "base");
        repo.CheckoutNew("side");
        File.WriteAllBytes(System.IO.Path.Combine(repo.Path, "data.bin"), [0, 1, 2, 3]);
        repo.Commit("side binary");
        repo.Checkout("main");
        File.WriteAllBytes(System.IO.Path.Combine(repo.Path, "data.bin"), [0, 9, 8, 7]);
        repo.Commit("main binary");
        repo.Merge("side", true);
        RepoContext context = await OpenAsync();

        ConflictFileContent content = await service.ReadAsync(context, "data.bin", CancellationToken.None);

        Assert.True(content.IsBinary);
        Assert.Null(content.Document);
        Assert.Null(content.OursText);
    }

    [Fact]
    public async Task A_working_file_with_broken_markers_is_reported_instead_of_thrown()
    {
        repo.CreateMergeConflict(Path, "side");
        File.WriteAllText(System.IO.Path.Combine(repo.Path, Path), "<<<<<<< HEAD\nonly ours\n");
        RepoContext context = await OpenAsync();

        ConflictFileContent content = await service.ReadAsync(context, Path, CancellationToken.None);

        Assert.Null(content.Document);
        Assert.Contains("not closed", content.DocumentError);
        Assert.Equal("side\n", content.TheirsText);
    }

    [Fact]
    public async Task The_configured_merge_tool_resolves_the_path_through_git()
    {
        repo.Git("config", "merge.tool", "fake");
        repo.Git("config", "mergetool.fake.cmd", "cp \"$REMOTE\" \"$MERGED\"");
        repo.Git("config", "mergetool.fake.trustExitCode", "true");
        repo.Git("config", "mergetool.keepBackup", "false");
        repo.CreateMergeConflict(Path, "side");
        RepoContext context = await OpenAsync();

        await service.LaunchMergeToolAsync(context, Path, null, CancellationToken.None);

        Assert.Equal("side\n", File.ReadAllText(System.IO.Path.Combine(repo.Path, Path)));
        Assert.Empty(await service.ListAsync(context, CancellationToken.None));
    }

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("a/../../outside.txt")]
    [InlineData("C:/windows/win.ini")]
    [InlineData("")]
    public async Task A_path_outside_the_repository_is_refused_before_anything_runs(string path)
    {
        repo.CommitFile(Path, "one\n", "first");
        RepoContext context = await OpenAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => service.MarkResolvedAsync(context, path, "x", CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ReadAsync(context, path, CancellationToken.None));
    }

    private Task<RepoContext> OpenAsync()
    {
        return GitTestContext.Shared.OpenAsync(repo.Path);
    }

    private void CreateDeleteModifyConflict(bool deleteOnMain)
    {
        repo.CommitFile(Path, "base\n", "base");
        repo.CheckoutNew("side");

        if (deleteOnMain)
        {
            repo.CommitFile(Path, "changed\n", "side changes");
            repo.Checkout("main");
            repo.Git("rm", "-q", Path);
            repo.Commit("main deletes");
        }
        else
        {
            repo.Git("rm", "-q", Path);
            repo.Commit("side deletes");
            repo.Checkout("main");
            repo.CommitFile(Path, "changed\n", "main changes");
        }

        Assert.NotEqual(0, repo.Merge("side", true).ExitCode);
    }

    [Fact]
    public async Task A_submodule_conflict_reads_without_text_and_takes_the_commit_of_one_side()
    {
        (string baseId, string oursId, string theirsId) = CreateGitlinkConflict();
        RepoContext context = await OpenAsync();

        ConflictFileEntry entry = Assert.Single(await service.ListAsync(context, CancellationToken.None));
        ConflictFileContent content = await service.ReadAsync(context, "sub", CancellationToken.None);
        await service.TakeAsync(context, "sub", ConflictSide.Theirs, CancellationToken.None);

        Assert.True(entry.IsSubmodule);
        Assert.True(content.IsSubmodule);
        Assert.Equal(oursId, content.OursText);
        Assert.Equal(theirsId, content.TheirsText);
        Assert.Equal(baseId, content.BaseText);
        Assert.Null(content.Document);
        Assert.Contains(content.OursText![..7], content.Notice);
        Assert.Equal($"160000 {theirsId} 0\tsub", repo.Git("ls-files", "-s", "sub"));
        Assert.Empty(await service.ListAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task Resolving_a_conflict_keeps_the_ending_of_every_line_as_it_was()
    {
        repo.CommitFile(Path, "l1\nl2\nl3\n", "base");
        repo.CheckoutNew("side");
        repo.CommitFile(Path, "l1\nl2\nside\r\n", "side adds a crlf line");
        repo.Checkout("main");
        repo.CommitFile(Path, "l1\nl2\nmain\n", "main");
        repo.Merge("side", true);
        RepoContext context = await OpenAsync();
        ConflictFileContent content = await service.ReadAsync(context, Path, CancellationToken.None);

        await service.MarkResolvedAsync(context, Path, content.Document!.Render([ConflictResolution.Theirs]), CancellationToken.None);

        Assert.Equal("l1\nl2\nside\r\n", File.ReadAllText(System.IO.Path.Combine(repo.Path, Path)));
    }

    private (string BaseId, string OursId, string TheirsId) CreateGitlinkConflict()
    {
        string baseId = repo.CommitFile("seed.txt", "seed\n", "seed").ToString();
        string oursId = repo.CommitFile("ours.txt", "o\n", "ours").ToString();
        string theirsId = repo.CommitFile("theirs.txt", "t\n", "theirs").ToString();
        repo.Git("reset", "--hard", baseId);
        repo.Git("update-index", "--add", "--cacheinfo", $"160000,{baseId},sub");
        repo.Git("commit", "-m", "base submodule");
        repo.CheckoutNew("side");
        repo.Git("update-index", "--cacheinfo", $"160000,{theirsId},sub");
        repo.Git("commit", "-m", "side moves the submodule");
        repo.Checkout("main");
        repo.Git("update-index", "--cacheinfo", $"160000,{oursId},sub");
        repo.Git("commit", "-m", "main moves the submodule");
        repo.Merge("side", true);
        return (baseId, oursId, theirsId);
    }

    [Fact]
    public async Task The_tool_named_in_the_setting_runs_instead_of_the_one_set_in_git()
    {
        repo.Git("config", "merge.tool", "broken");
        repo.Git("config", "mergetool.broken.cmd", "exit 1");
        repo.Git("config", "mergetool.broken.trustExitCode", "true");
        repo.Git("config", "mergetool.fake.cmd", "cp \"$REMOTE\" \"$MERGED\"");
        repo.Git("config", "mergetool.fake.trustExitCode", "true");
        repo.Git("config", "mergetool.keepBackup", "false");
        repo.CreateMergeConflict(Path, "side");
        RepoContext context = await OpenAsync();

        await Assert.ThrowsAsync<GitError>(() => service.LaunchMergeToolAsync(context, Path, null, CancellationToken.None));
        await service.LaunchMergeToolAsync(context, Path, "fake", CancellationToken.None);

        Assert.Equal("side\n", File.ReadAllText(System.IO.Path.Combine(repo.Path, Path)));
        Assert.Empty(await service.ListAsync(context, CancellationToken.None));
    }
}
