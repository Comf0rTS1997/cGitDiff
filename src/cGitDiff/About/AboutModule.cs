using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.About;

/// <summary>Registers the About feature; the catalog is shared, the dialog launcher is shared and its view model is made per dialog.</summary>
public static class AboutModule
{
    public static IServiceCollection AddAboutFeature(this IServiceCollection services)
    {
        services.AddSingleton<IAboutNoticeCatalog, AboutNoticeCatalog>();
        services.AddScoped<AboutViewModel>();
        services.AddSingleton<AboutDialogLauncher>();
        return services;
    }
}
