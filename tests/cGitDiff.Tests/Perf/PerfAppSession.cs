using cGitDiff.Core.Git;
using cGitDiff.Tests.App;
using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Perf;

/// <summary>The real container with one window scope over a real repository; build it on the WPF thread, as the window does.</summary>
public sealed class PerfAppSession : IDisposable
{
    private readonly AppTestComposition app = new();
    private readonly IServiceScope scope;

    public PerfAppSession()
    {
        scope = app.Provider.CreateScope();
    }

    public IServiceProvider Services => scope.ServiceProvider;

    public GitCommandLog Log => app.Provider.GetRequiredService<GitCommandLog>();

    public IWorkspace Workspace => Services.GetRequiredService<IWorkspace>();

    public static async Task<PerfAppSession> OpenAsync(string repositoryPath)
    {
        var session = new PerfAppSession();
        await session.Workspace.SwitchToAsync(repositoryPath, CancellationToken.None);
        return session;
    }

    public T Create<T>()
        where T : class
    {
        return ActivatorUtilities.CreateInstance<T>(Services);
    }

    public void Dispose()
    {
        scope.Dispose();
        app.Dispose();
    }
}
