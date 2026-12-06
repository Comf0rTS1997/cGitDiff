using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;
using cGitDiff.Core.Stash;
using cGitDiff.Core.Sync;
using cGitDiff.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Changes;

/// <summary>The real container with fakes for the Core services other slices register, so it builds and validates on its own.</summary>
public sealed class ChangesAppComposition : IDisposable
{
    private readonly string folder = TempDirectory.Create("changes-app");

    public ChangesAppComposition()
    {
        ServiceCollection services = AppComposition.CreateServices();
        services.AddSingleton(_ => new SettingsStore(new SettingsFile(Path.Combine(folder, "settings.json"))));
        services.AddSingleton<IDiffService, FakeDiffService>();
        services.AddSingleton<IStashService, FakeStashService>();
        services.AddSingleton<ISyncService, FakeSyncService>();
        Provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        GitTestEnvironment.Apply(Provider.GetRequiredService<GitEnvironment>());
    }

    public ServiceProvider Provider { get; }

    public void Dispose()
    {
        Provider.Dispose();
        TempDirectory.Delete(folder);
    }
}
