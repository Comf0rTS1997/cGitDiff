using cGitDiff.AppModes;
using cGitDiff.Core.Git;

namespace cGitDiff.Settings;

/// <summary>Feeds the git settings and the askpass hook into the git backend, and keeps the git path in step with the settings.</summary>
public sealed class SettingsGitApplier : IDisposable
{
    private const string AskPassMode = "askpass";

    private readonly ISettingsStore settings;
    private readonly GitEnvironment environment;
    private readonly IGitClientFactory clients;

    public SettingsGitApplier(ISettingsStore settings, GitEnvironment environment, IGitClientFactory clients)
    {
        this.settings = settings;
        this.environment = environment;
        this.clients = clients;
    }

    /// <summary>Applies the settings and points git's askpass hooks at this executable; call once at startup.</summary>
    public void Start()
    {
        environment.AskPassPath = Environment.ProcessPath;
        environment.SetVariable(AppModeRegistry.ModeVariable, AskPassMode);
        ApplyGitPath();
        settings.Changed += OnSettingsChanged;
    }

    /// <summary>Reads the git and git-lfs versions; throws GitError with a plain message when git is missing.</summary>
    public Task ProbeAsync(CancellationToken cancellationToken)
    {
        return environment.ProbeAsync(clients.Unscoped, cancellationToken);
    }

    public void Dispose()
    {
        settings.Changed -= OnSettingsChanged;
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.Affects<SettingsGit>())
        {
            ApplyGitPath();
        }
    }

    private void ApplyGitPath()
    {
        environment.GitPathOverride = settings.Get<SettingsGit>().GitPath;
    }
}
