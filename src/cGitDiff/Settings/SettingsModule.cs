using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Settings;

/// <summary>Registers the Settings feature; its owner extends this.</summary>
public static class SettingsModule
{
    public static IServiceCollection AddSettingsFeature(this IServiceCollection services)
    {
        services.AddSingleton<SettingsGitApplier>();
        services.AddSingleton<SettingsGitSigningConfig>();
        services.AddSingleton<SettingsDialogLauncher>();
        services.AddScoped<SettingsViewModel>();
        return services;
    }
}
