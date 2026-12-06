using cGitDiff.Core.Branch;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;
using cGitDiff.Core.Sync;
using cGitDiff.Core.Tag;
using cGitDiff.Core.Undo;
using cGitDiff.Core.Worktree;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Ops;

public sealed class OpsRegistrationTests
{
    [Fact]
    public void Every_operation_service_is_registered_and_the_container_validates()
    {
        using ServiceProvider provider = Build();

        Assert.IsType<BranchService>(provider.GetRequiredService<IBranchService>());
        Assert.IsType<TagService>(provider.GetRequiredService<ITagService>());
        Assert.IsType<SyncService>(provider.GetRequiredService<ISyncService>());
        Assert.IsType<MergeService>(provider.GetRequiredService<IMergeService>());
        Assert.IsType<StashService>(provider.GetRequiredService<IStashService>());
        Assert.IsType<StashAutostashService>(provider.GetRequiredService<IStashAutostashService>());
        Assert.IsType<WorktreeService>(provider.GetRequiredService<IWorktreeService>());
        Assert.IsType<UndoService>(provider.GetRequiredService<IUndoService>());
    }

    [Fact]
    public void The_operation_services_are_shared_instances()
    {
        using ServiceProvider provider = Build();

        Assert.Same(provider.GetRequiredService<IMergeService>(), provider.GetRequiredService<IMergeService>());
        Assert.Same(provider.GetRequiredService<MergeOperationRunner>(), provider.GetRequiredService<MergeOperationRunner>());
    }

    private static ServiceProvider Build()
    {
        var services = new ServiceCollection();
        services.AddGitServices();
        services.AddRepoServices();
        services.AddBranchServices();
        services.AddTagServices();
        services.AddSyncServices();
        services.AddMergeServices();
        services.AddStashServices();
        services.AddWorktreeServices();
        services.AddUndoServices();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }
}
