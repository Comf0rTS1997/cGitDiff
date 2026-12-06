using cGitDiff.Core.Repo;
using cGitDiff.Core.Submodule;

namespace cGitDiff.Tests.Submodule;

public sealed class SubmoduleServiceTests : IDisposable
{
    private const string SubmoduleFolder = "libs/inner";

    private readonly GitTestContext context = new();
    private readonly SubmoduleService service;
    private readonly TempRepo inner;
    private readonly TempRepo outer;

    public SubmoduleServiceTests()
    {
        service = new SubmoduleService(context.Clients);
        inner = TempRepo.Init(context);
        inner.CommitFile("lib.txt", "library\n", "library");
        outer = TempRepo.Init(context);
        outer.CommitFile("app.txt", "app\n", "app");
        outer.Git("submodule", "add", inner.Path, SubmoduleFolder);
        outer.Git("commit", "-m", "add the submodule");
    }

    public void Dispose()
    {
        outer.Dispose();
        inner.Dispose();
    }

    [Fact]
    public async Task List_without_gitmodules_returns_nothing_and_starts_no_process()
    {
        using TempRepo plain = TempRepo.Init(context);
        plain.CommitFile("a.txt", "a\n", "a");
        RepoContext repo = await context.OpenAsync(plain.Path);
        int before = context.Log.Entries.Count;

        IReadOnlyList<SubmoduleInfo> submodules = await service.ListAsync(repo, CancellationToken.None);

        Assert.Empty(submodules);
        Assert.Equal(before, context.Log.Entries.Count);
    }

    [Fact]
    public async Task List_shows_an_added_submodule_as_up_to_date_with_its_url_and_commit()
    {
        RepoContext repo = await context.OpenAsync(outer.Path);

        IReadOnlyList<SubmoduleInfo> submodules = await service.ListAsync(repo, CancellationToken.None);

        SubmoduleInfo submodule = Assert.Single(submodules);
        Assert.Equal(SubmoduleFolder, submodule.Name);
        Assert.Equal(SubmoduleFolder, submodule.RelativePath);
        Assert.Equal(SubmoduleState.UpToDate, submodule.State);
        Assert.Equal(inner.Head, submodule.Id);
        Assert.NotNull(submodule.Url);
        Assert.True(submodule.IsInitialized);
        Assert.Equal(Path.GetFullPath(Path.Combine(outer.Path, "libs", "inner")), submodule.FullPathIn(repo));
    }

    [Fact]
    public async Task A_new_commit_inside_the_submodule_makes_it_modified()
    {
        RepoContext repo = await context.OpenAsync(outer.Path);
        string folder = Path.Combine(outer.Path, "libs", "inner");
        outer.GitIn(folder, "commit", "--allow-empty", "-m", "newer");

        IReadOnlyList<SubmoduleInfo> submodules = await service.ListAsync(repo, CancellationToken.None);

        Assert.Equal(SubmoduleState.ModifiedCommit, Assert.Single(submodules).State);
    }

    [Fact]
    public async Task A_clone_starts_uninitialized_and_update_with_init_checks_the_submodule_out()
    {
        using TempRepo clone = TempRepo.CloneOf(outer);
        RepoContext repo = await context.OpenAsync(clone.Path);
        var progress = new Progress<GitProgress>();

        IReadOnlyList<SubmoduleInfo> before = await service.ListAsync(repo, CancellationToken.None);
        Assert.Equal(SubmoduleState.NotInitialized, Assert.Single(before).State);
        Assert.False(Assert.Single(before).IsInitialized);

        await service.UpdateAsync(repo, null, false, progress, CancellationToken.None);
        Assert.Equal(SubmoduleState.NotInitialized, Assert.Single(await service.ListAsync(repo, CancellationToken.None)).State);

        await service.UpdateAsync(repo, SubmoduleFolder, true, progress, CancellationToken.None);

        SubmoduleInfo after = Assert.Single(await service.ListAsync(repo, CancellationToken.None));
        Assert.Equal(SubmoduleState.UpToDate, after.State);
        Assert.True(File.Exists(Path.Combine(after.FullPathIn(repo), "lib.txt")));
    }

    [Fact]
    public async Task Update_refuses_a_path_that_looks_like_an_option()
    {
        RepoContext repo = await context.OpenAsync(outer.Path);

        await Assert.ThrowsAsync<GitError>(() => service.UpdateAsync(repo, "--force", true, new Progress<GitProgress>(), CancellationToken.None));
    }

    [Fact]
    public void Status_parser_reads_flags_describe_text_and_paths_with_spaces()
    {
        const string sha = "0123456789abcdef0123456789abcdef01234567";
        string status = $" {sha} libs/inner (heads/main)\n-{sha} my libs/spaced (v1)\n+{sha} other (v2-1-gabc)\nU{sha} conflicted\n";
        IReadOnlyList<SubmoduleDeclaration> declarations =
        [
            new SubmoduleDeclaration("inner", "libs/inner", "https://example.com/inner.git"),
            new SubmoduleDeclaration("spaced", "my libs/spaced", null),
            new SubmoduleDeclaration("other", "other", null),
            new SubmoduleDeclaration("conflicted", "conflicted", null),
        ];

        IReadOnlyList<SubmoduleInfo> submodules = SubmoduleParser.ParseStatus(status, declarations);

        Assert.Equal(["libs/inner", "my libs/spaced", "other", "conflicted"], submodules.Select(submodule => submodule.RelativePath));
        Assert.Equal(
            [SubmoduleState.UpToDate, SubmoduleState.NotInitialized, SubmoduleState.ModifiedCommit, SubmoduleState.Conflicted],
            submodules.Select(submodule => submodule.State));
        Assert.Equal("inner", submodules[0].Name);
        Assert.Equal("https://example.com/inner.git", submodules[0].Url);
    }

    [Fact]
    public void Declaration_parser_pairs_path_and_url_by_name_and_sorts_by_path()
    {
        const string config = "submodule.b.path\nz/b\0submodule.b.url\nhttps://example.com/b.git\0submodule.a.path\na/a\0";

        IReadOnlyList<SubmoduleDeclaration> declarations = SubmoduleParser.ParseDeclarations(config);

        Assert.Equal(["a/a", "z/b"], declarations.Select(declaration => declaration.Path));
        Assert.Null(declarations[0].Url);
        Assert.Equal("https://example.com/b.git", declarations[1].Url);
    }
}
