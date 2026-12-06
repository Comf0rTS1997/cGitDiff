using System.IO;
using cGitDiff.About;
using cGitDiff.AppModes;
using cGitDiff.Bisect;
using cGitDiff.Blame;
using cGitDiff.Branch;
using cGitDiff.Changes;
using cGitDiff.Compare;
using cGitDiff.Conflict;
using cGitDiff.Dialogs;
using cGitDiff.Diff;
using cGitDiff.History;
using cGitDiff.Lfs;
using cGitDiff.Menus;
using cGitDiff.Operations;
using cGitDiff.Palette;
using cGitDiff.Patch;
using cGitDiff.Picker;
using cGitDiff.Platform;
using cGitDiff.Rebase;
using cGitDiff.Reflog;
using cGitDiff.RepoSettings;
using cGitDiff.Safety;
using cGitDiff.Settings;
using cGitDiff.Shell;
using cGitDiff.Stash;
using cGitDiff.Submodule;
using cGitDiff.Themes;
using cGitDiff.Toasts;
using cGitDiff.Welcome;
using cGitDiff.Windowing;
using cGitDiff.Workspace;
using cGitDiff.Worktree;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff;

/// <summary>Builds the service provider: Core registrations, the shared UI services and one module per feature folder.</summary>
public static class AppComposition
{
    private const string SettingsFileName = "settings.json";

    /// <summary>Per-user folder that holds the settings and the crash log.</summary>
    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppIdentity.Name);

    public static IServiceProvider Build()
    {
        // Validating on build surfaces a missing registration at startup instead of at first use.
        return CreateServices().BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    /// <summary>All registrations; tests replace the machine-bound ones before building.</summary>
    public static ServiceCollection CreateServices()
    {
        var services = new ServiceCollection();
        services.AddCoreServices();
        AddPlatformServices(services);
        AddWindowScopedServices(services);
        AddFeatureModules(services);
        return services;
    }

    private static void AddPlatformServices(IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(_ => new SettingsStore(new SettingsFile(Path.Combine(DataDirectory, SettingsFileName))));
        services.AddSingleton<ISettingsStore>(provider => provider.GetRequiredService<SettingsStore>());
        services.AddSingleton<IPlatformUiDispatcher, PlatformUiDispatcher>();
        services.AddSingleton<IPlatformExternalLauncher, PlatformExternalLauncher>();
        services.AddSingleton<IPlatformFileDialogService, PlatformFileDialogService>();
        services.AddSingleton<IThemeService, ThemeService>();
        services.AddSingleton<IMotionSystemSetting, MotionSystemSetting>();
        services.AddSingleton<IMotionService, MotionService>();
        services.AddSingleton<ThemeCodeFont>();
        services.AddSingleton<WindowingPlacementKeeper>();
        services.AddSingleton<WindowingService>();
        services.AddSingleton<AppModeWorktreeRegistry>();
        services.AddScoped<MenuFileAggregator>();
        services.AddSingleton<IWorkspaceViewState, WorkspaceViewState>();
        services.AddSingleton<IOperationAutostash, OperationAutostash>();
    }

    // Everything that shows something in a window is per window, so two windows never share a dialog host, a mode or a focus.
    private static void AddWindowScopedServices(IServiceCollection services)
    {
        services.AddScoped<IWorkspace, WorkspaceFocus>();
        services.AddScoped<IWorkspaceNavigator, WorkspaceNavigator>();
        services.AddScoped<IAppModeGate, AppModeGate>();
        services.AddScoped<IWindowingService, WindowingScopedService>();
        services.AddScoped<AppModeWorktreeFollower>();
        services.AddScoped<WindowingSecondaryLink>();
        services.AddScoped<WindowingPageAccess>();
        services.AddScoped<IDialogService, DialogService>();
        services.AddScoped<IToastService, ToastService>();
        services.AddScoped<IPlatformClipboardService, PlatformClipboardService>();
        services.AddScoped<IOperationRunner, OperationRunner>();
        services.AddScoped<ISafetyGuard, SafetyGuard>();
    }

    private static void AddFeatureModules(IServiceCollection services)
    {
        services.AddShellFeature();
        services.AddWelcomeFeature();
        services.AddPaletteFeature();
        services.AddSettingsFeature();
        services.AddAboutFeature();
        services.AddChangesFeature();
        services.AddDiffFeature();
        services.AddHistoryFeature();
        services.AddPickerFeature();
        services.AddBranchFeature();
        services.AddWorktreeFeature();
        services.AddStashFeature();
        services.AddBlameFeature();
        services.AddCompareFeature();
        services.AddConflictFeature();
        services.AddRebaseFeature();
        services.AddReflogFeature();
        services.AddRepoSettingsFeature();
        services.AddLfsFeature();
        services.AddPatchFeature();
        services.AddSubmoduleFeature();
        services.AddBisectFeature();
    }
}
