using cGitDiff.Core.Git;
using cGitDiff.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.App;

/// <summary>Builds the real container with the machine-bound parts moved into throw-away locations.</summary>
public sealed class AppTestComposition : IDisposable
{
    private readonly string folder = TempDirectory.Create("app");

    public AppTestComposition()
        : this(_ =>
        {
        })
    {
    }

    /// <summary>As above, and lets a test replace registrations before the container is built.</summary>
    public AppTestComposition(Action<IServiceCollection> configure)
    {
        var services = AppComposition.CreateServices();

        // Later registrations win: the settings file moves into the temp folder.
        services.AddSingleton(_ => new SettingsStore(new SettingsFile(Path.Combine(folder, "settings.json"))));
        configure(services);
        Provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        GitTestEnvironment.Apply(Provider.GetRequiredService<GitEnvironment>());
    }

    public ServiceProvider Provider { get; }

    public string Folder => folder;

    public void Dispose()
    {
        Provider.Dispose();
        TempDirectory.Delete(folder);
    }
}