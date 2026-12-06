using cGitDiff.Core.Repo;
using cGitDiff.Core.RepoSettings;

namespace cGitDiff.Tests.RepoSettings;

public sealed class RepoSettingsConfigServiceTests : IDisposable
{
    private const string GlobalName = "Test User";
    private const string GlobalEmail = "test@example.com";

    private readonly RepoSettingsConfigService service = new(GitTestContext.Shared.Clients);
    private readonly TempRepo repo = TempRepo.Init();

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task Identity_without_a_local_override_is_the_global_one()
    {
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);

        RepoSettingsIdentity identity = await service.GetIdentityAsync(context, CancellationToken.None);

        Assert.False(identity.HasLocalOverride);
        Assert.Equal(GlobalName, identity.EffectiveName);
        Assert.Equal(GlobalEmail, identity.EffectiveEmail);
    }

    [Fact]
    public async Task Set_identity_writes_the_local_config_and_wins_over_global()
    {
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);

        await service.SetIdentityAsync(context, "Local Person", "local@example.com", CancellationToken.None);
        RepoSettingsIdentity identity = await service.GetIdentityAsync(context, CancellationToken.None);

        Assert.Equal("Local Person", repo.Git("config", "--local", "user.name"));
        Assert.True(identity.HasLocalOverride);
        Assert.Equal("Local Person", identity.LocalName);
        Assert.Equal("local@example.com", identity.LocalEmail);
        Assert.Equal("Local Person", identity.EffectiveName);
        Assert.Equal("local@example.com", identity.EffectiveEmail);
    }

    [Fact]
    public async Task A_blank_value_removes_that_override_and_keeps_the_other()
    {
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);
        await service.SetIdentityAsync(context, "Local Person", "local@example.com", CancellationToken.None);

        await service.SetIdentityAsync(context, "Local Person", "  ", CancellationToken.None);
        RepoSettingsIdentity identity = await service.GetIdentityAsync(context, CancellationToken.None);

        Assert.Equal("Local Person", identity.LocalName);
        Assert.Null(identity.LocalEmail);
        Assert.Equal(GlobalEmail, identity.EffectiveEmail);
    }

    [Fact]
    public async Task Use_global_removes_both_overrides_and_can_run_twice()
    {
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);
        await service.SetIdentityAsync(context, "Local Person", "local@example.com", CancellationToken.None);

        await service.UseGlobalIdentityAsync(context, CancellationToken.None);
        await service.UseGlobalIdentityAsync(context, CancellationToken.None);
        RepoSettingsIdentity identity = await service.GetIdentityAsync(context, CancellationToken.None);

        Assert.False(identity.HasLocalOverride);
        Assert.Equal(GlobalName, identity.EffectiveName);
        Assert.Equal(string.Empty, repo.TryGit("config", "--local", "user.name").StdoutText.Trim());
    }

    [Fact]
    public async Task Set_identity_refuses_a_value_that_looks_like_an_option()
    {
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);

        await Assert.ThrowsAsync<GitError>(() => service.SetIdentityAsync(context, "--global", "a@b.c", CancellationToken.None));
    }

    [Fact]
    public void Parser_reads_scopes_and_takes_the_last_value_as_effective()
    {
        const string output = "global\0user.name\nTest User\0global\0user.email\nt@e\0local\0user.name\nLocal\0";

        RepoSettingsIdentity identity = RepoSettingsIdentityParser.Parse(output);

        Assert.Equal("Local", identity.LocalName);
        Assert.Null(identity.LocalEmail);
        Assert.Equal("Local", identity.EffectiveName);
        Assert.Equal("t@e", identity.EffectiveEmail);
    }

    [Fact]
    public void Parser_of_empty_output_has_no_identity()
    {
        RepoSettingsIdentity identity = RepoSettingsIdentityParser.Parse(string.Empty);

        Assert.False(identity.HasLocalOverride);
        Assert.Null(identity.EffectiveName);
        Assert.Null(identity.EffectiveEmail);
    }
}
