using cGitDiff.Core.Bisect;
using cGitDiff.Core.Blame;
using cGitDiff.Core.Branch;
using cGitDiff.Core.Commit;
using cGitDiff.Core.Compare;
using cGitDiff.Core.Conflict;
using cGitDiff.Core.Diff;
using cGitDiff.Core.History;
using cGitDiff.Core.Lfs;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Patch;
using cGitDiff.Core.Rebase;
using cGitDiff.Core.Repo;
using cGitDiff.Core.RepoSettings;
using cGitDiff.Core.Staging;
using cGitDiff.Core.Stash;
using cGitDiff.Core.Status;
using cGitDiff.Core.Submodule;
using cGitDiff.Core.Sync;
using cGitDiff.Core.Tag;
using cGitDiff.Core.Undo;
using cGitDiff.Core.Worktree;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Git;

public sealed class GitRegistrationTests
{
    [Fact]
    public void Every_core_registration_method_exists_and_the_container_validates()
    {
        ServiceProvider provider = BuildAll();

        Assert.NotNull(provider.GetRequiredService<GitEnvironment>());
        Assert.NotNull(provider.GetRequiredService<GitCommandLog>());
        Assert.NotNull(provider.GetRequiredService<GitRunner>());
        Assert.NotNull(provider.GetRequiredService<IGitClientFactory>());
        Assert.NotNull(provider.GetRequiredService<RepoLocator>());
        Assert.NotNull(provider.GetRequiredService<RepoStateReader>());
        Assert.NotNull(provider.GetRequiredService<IRepoWatcherFactory>());
        Assert.NotNull(provider.GetRequiredService<IRepoRefService>());
        Assert.NotNull(provider.GetRequiredService<IRepoWorktreeReader>());
    }

    [Fact]
    public void Git_services_are_singletons()
    {
        ServiceProvider provider = BuildAll();

        Assert.Same(provider.GetRequiredService<GitCommandLog>(), provider.GetRequiredService<GitCommandLog>());
        Assert.Same(provider.GetRequiredService<IGitClientFactory>(), provider.GetRequiredService<IGitClientFactory>());
    }

    [Fact]
    public void Placeholders_cover_the_wave_two_contracts_that_wave_one_consumes()
    {
        ServiceProvider provider = BuildAll();

        Assert.IsType<LfsMarkProvider>(provider.GetRequiredService<ILfsMarkProvider>());
        using IServiceScope scope = provider.CreateScope();
        Assert.False(scope.ServiceProvider.GetRequiredService<IBisectSession>().IsActive);
    }

    private static ServiceProvider BuildAll()
    {
        IServiceCollection services = new ServiceCollection()
            .AddGitServices()
            .AddRepoServices()
            .AddStatusServices()
            .AddStagingServices()
            .AddCommitServices()
            .AddDiffServices()
            .AddHistoryServices()
            .AddBranchServices()
            .AddTagServices()
            .AddSyncServices()
            .AddMergeServices()
            .AddStashServices()
            .AddWorktreeServices()
            .AddUndoServices()
            .AddLfsServices()
            .AddBisectServices()
            .AddBlameServices()
            .AddCompareServices()
            .AddConflictServices()
            .AddRebaseServices()
            .AddRepoSettingsServices()
            .AddPatchServices()
            .AddSubmoduleServices();

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }
}
