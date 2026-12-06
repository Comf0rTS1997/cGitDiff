using cGitDiff.AppModes;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.Menus;
using cGitDiff.Operations;
using cGitDiff.Palette;
using cGitDiff.Safety;
using cGitDiff.Settings;
using cGitDiff.Shell;
using cGitDiff.Toasts;
using cGitDiff.Windowing;
using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.App;

/// <summary>Builds the real container with validation and resolves what a window needs.</summary>
public sealed class CompositionTests : IDisposable
{
    private readonly AppTestComposition app = new();

    public void Dispose()
    {
        app.Dispose();
    }

    [Fact]
    public void Container_ValidatesEveryRegistrationOnBuild()
    {
        Assert.IsType<ServiceProvider>(app.Provider);
    }

    [Fact]
    public void ShellViewModel_ResolvesInAWindowScope_WithItsSlots()
    {
        using var scope = app.Provider.CreateScope();

        var shell = scope.ServiceProvider.GetRequiredService<ShellViewModel>();

        Assert.NotNull(shell.CommandBar);
        Assert.NotNull(shell.StateBar);
        Assert.NotNull(shell.StatusBar);
        Assert.Same(shell.StatusBar.GitLog, shell.GitLog);
        Assert.Same(scope.ServiceProvider.GetRequiredService<IAppModeGate>(), shell.Gate);
    }

    [Fact]
    public void EveryRegisteredPageViewModel_CanBeCreatedInAWindowScope()
    {
        using var scope = app.Provider.CreateScope();
        var registrations = app.Provider.GetServices<WorkspacePageRegistration>().ToList();

        Assert.Contains(registrations, registration => registration.Key == WorkspacePageKeys.Welcome);
        Assert.Contains(registrations, registration => registration.Key == WorkspacePageKeys.Changes);
        Assert.Contains(registrations, registration => registration.Key == WorkspacePageKeys.History);
        foreach (var registration in registrations)
        {
            var page = ActivatorUtilities.CreateInstance(scope.ServiceProvider, registration.ViewModelType);

            Assert.IsAssignableFrom<IWorkspacePageViewModel>(page);
            (page as IDisposable)?.Dispose();
        }
    }

    [Fact]
    public void EveryWindowViewModel_ResolvesInAWindowScope()
    {
        using var scope = app.Provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<SettingsViewModel>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<cGitDiff.About.AboutViewModel>());
    }

    [Fact]
    public void PaletteCommands_AreUniqueAcrossEverySource()
    {
        using var scope = app.Provider.CreateScope();

        var registry = scope.ServiceProvider.GetRequiredService<PaletteCommandRegistry>();

        Assert.NotEmpty(registry.Commands);
        Assert.Equal(registry.Commands.Count, registry.Commands.Select(command => command.Id).Distinct().Count());
    }

    [Fact]
    public void WindowScopedServices_AreNotSharedBetweenWindows()
    {
        using var first = app.Provider.CreateScope();
        using var second = app.Provider.CreateScope();

        Assert.NotSame(first.ServiceProvider.GetRequiredService<IWorkspace>(), second.ServiceProvider.GetRequiredService<IWorkspace>());
        Assert.NotSame(first.ServiceProvider.GetRequiredService<IDialogService>(), second.ServiceProvider.GetRequiredService<IDialogService>());
        Assert.NotSame(first.ServiceProvider.GetRequiredService<IAppModeGate>(), second.ServiceProvider.GetRequiredService<IAppModeGate>());
        Assert.NotSame(first.ServiceProvider.GetRequiredService<IToastService>(), second.ServiceProvider.GetRequiredService<IToastService>());
        Assert.NotSame(first.ServiceProvider.GetRequiredService<IOperationRunner>(), second.ServiceProvider.GetRequiredService<IOperationRunner>());
        Assert.NotSame(first.ServiceProvider.GetRequiredService<ISafetyGuard>(), second.ServiceProvider.GetRequiredService<ISafetyGuard>());
        Assert.NotSame(first.ServiceProvider.GetRequiredService<IWindowingService>(), second.ServiceProvider.GetRequiredService<IWindowingService>());
    }

    [Fact]
    public void ProcessWideServices_AreSharedBetweenWindows()
    {
        using var first = app.Provider.CreateScope();
        using var second = app.Provider.CreateScope();

        Assert.Same(first.ServiceProvider.GetRequiredService<ISettingsStore>(), second.ServiceProvider.GetRequiredService<ISettingsStore>());
        Assert.Same(first.ServiceProvider.GetRequiredService<WindowingService>(), second.ServiceProvider.GetRequiredService<WindowingService>());
        Assert.Same(first.ServiceProvider.GetRequiredService<AppModeWorktreeRegistry>(), second.ServiceProvider.GetRequiredService<AppModeWorktreeRegistry>());
        Assert.Same(first.ServiceProvider.GetRequiredService<IWorkspaceViewState>(), second.ServiceProvider.GetRequiredService<IWorkspaceViewState>());
        Assert.Same(first.ServiceProvider.GetRequiredService<IRepoWatcherFactory>(), second.ServiceProvider.GetRequiredService<IRepoWatcherFactory>());
    }

    [Fact]
    public void ContributionContracts_AreResolvableAsEmptyOrFilledCollections()
    {
        using var scope = app.Provider.CreateScope();

        Assert.NotEmpty(scope.ServiceProvider.GetServices<IPaletteCommandSource>());
        Assert.NotNull(scope.ServiceProvider.GetServices<IMenuCommitContributor>());
        Assert.NotNull(scope.ServiceProvider.GetServices<IMenuFileContributor>());
        Assert.NotNull(scope.ServiceProvider.GetServices<IMenuRefContributor>());
        Assert.NotNull(scope.ServiceProvider.GetServices<IMenuShellContributor>());
        Assert.NotNull(scope.ServiceProvider.GetServices<IShellStatusModeStrip>());
        Assert.NotNull(scope.ServiceProvider.GetServices<IShellStateBarSource>());
    }
}