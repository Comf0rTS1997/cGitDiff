using cGitDiff.Core.Conflict;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Rebase;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Rebase;

public sealed class RebaseRegistrationTests
{
    [Fact]
    public void The_conflict_and_rebase_services_are_registered_and_the_container_validates()
    {
        using ServiceProvider provider = Build();

        Assert.IsType<ConflictService>(provider.GetRequiredService<IConflictService>());
        Assert.IsType<RebaseTodoService>(provider.GetRequiredService<IRebaseTodoService>());
        Assert.IsType<RebaseInteractiveService>(provider.GetRequiredService<IRebaseInteractiveService>());
    }

    [Fact]
    public void The_editors_git_runs_are_the_running_program_in_its_two_editor_modes()
    {
        using ServiceProvider provider = Build();

        RebaseEditorOptions options = provider.GetRequiredService<RebaseEditorOptions>();

        Assert.EndsWith(" --sequence-editor", options.SequenceEditorCommand);
        Assert.EndsWith(" --editor", options.MessageEditorCommand);
        Assert.StartsWith("\"", options.SequenceEditorCommand);
        Assert.DoesNotContain('\\', options.SequenceEditorCommand);
    }

    private static ServiceProvider Build()
    {
        var services = new ServiceCollection();
        services.AddGitServices();
        services.AddRepoServices();
        services.AddStashServices();
        services.AddMergeServices();
        services.AddConflictServices();
        services.AddRebaseServices();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }
}
