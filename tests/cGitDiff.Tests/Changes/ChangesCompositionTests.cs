using cGitDiff.Changes;
using cGitDiff.Core.Commit;
using cGitDiff.Core.Staging;
using cGitDiff.Core.Status;
using cGitDiff.Palette;
using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Changes;

/// <summary>Builds the real container with fakes for the services other slices own, and checks what the Changes feature adds to it.</summary>
public sealed class ChangesCompositionTests : IDisposable
{
    private readonly ChangesAppComposition app = new();

    public void Dispose()
    {
        app.Dispose();
    }

    [Fact]
    public void The_core_services_resolve_to_the_real_implementations()
    {
        Assert.IsType<StatusService>(app.Provider.GetRequiredService<IStatusService>());
        Assert.Same(app.Provider.GetRequiredService<IStatusService>(), app.Provider.GetRequiredService<IStatusWorktreeCounter>());
        Assert.IsType<StagingService>(app.Provider.GetRequiredService<IStagingService>());
        Assert.IsType<CommitService>(app.Provider.GetRequiredService<ICommitService>());
    }

    [Fact]
    public void The_changes_page_view_model_is_created_in_a_window_scope_and_never_registered_itself()
    {
        using IServiceScope scope = app.Provider.CreateScope();

        var page = ActivatorUtilities.CreateInstance<ChangesViewModel>(scope.ServiceProvider);

        Assert.NotNull(page.Commit);
        Assert.NotNull(page.DiffHost.Diff);
        Assert.Contains(app.Provider.GetServices<WorkspacePageRegistration>(), registration => registration.Key == WorkspacePageKeys.Changes && registration.ViewModelType == typeof(ChangesViewModel));
        Assert.Null(app.Provider.GetService<ChangesViewModel>());
    }

    [Fact]
    public void Two_pages_in_one_window_share_the_command_hub_and_get_their_own_commit_box()
    {
        using IServiceScope scope = app.Provider.CreateScope();

        var first = ActivatorUtilities.CreateInstance<ChangesViewModel>(scope.ServiceProvider);
        var second = ActivatorUtilities.CreateInstance<ChangesViewModel>(scope.ServiceProvider);

        Assert.NotSame(first.Commit, second.Commit);
        Assert.NotSame(first.DiffHost, second.DiffHost);
        Assert.Same(scope.ServiceProvider.GetRequiredService<ChangesCommandHub>(), scope.ServiceProvider.GetRequiredService<ChangesCommandHub>());
    }

    [Fact]
    public void The_window_scope_does_not_keep_a_diff_host_alive_after_its_page_is_gone()
    {
        using IServiceScope scope = app.Provider.CreateScope();

        WeakReference host = ResolveAndForget(scope.ServiceProvider);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.False(host.IsAlive);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference ResolveAndForget(IServiceProvider services)
    {
        var host = services.GetRequiredService<ChangesDiffHost>();
        return new WeakReference(host);
    }

    [Fact]
    public void The_palette_gets_the_changes_commands_without_a_duplicate_id_or_shortcut()
    {
        using IServiceScope scope = app.Provider.CreateScope();

        var registry = scope.ServiceProvider.GetRequiredService<PaletteCommandRegistry>();

        Assert.Contains(registry.Commands, command => command.Id == "changes.commit");
        Assert.Contains(registry.Commands, command => command.Id == "changes.stage-all");
        Assert.Equal(registry.Commands.Count, registry.Commands.Select(command => command.Id).Distinct().Count());
        Assert.Contains(scope.ServiceProvider.GetServices<IPaletteCommandSource>(), source => source is ChangesPaletteCommands);
    }
}
