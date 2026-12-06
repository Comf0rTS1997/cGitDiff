using System.IO;
using cGitDiff.Core.Git;

namespace cGitDiff.Settings;

/// <summary>Reads and writes `commit.gpgsign` in the global git config, the one place that decides whether commits are signed.</summary>
public sealed class SettingsGitSigningConfig
{
    private const string SettingName = "commit.gpgsign";
    private const int UnsetExitCode = 1;

    private readonly IGitClientFactory clients;

    public SettingsGitSigningConfig(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    /// <summary>True when the global config turns signing on; false when it is off or not set at all.</summary>
    public async Task<bool> ReadAsync(CancellationToken cancellationToken)
    {
        var request = GitRequest.Read(Path.GetTempPath(), "config", "--global", "--type=bool", "--get", SettingName) with { AcceptedExitCodes = [UnsetExitCode] };
        var result = await clients.Unscoped.RunAsync(request, cancellationToken);
        return result.ExitCode == 0 && result.StdoutText.Trim() == bool.TrueString.ToLowerInvariant();
    }

    public async Task WriteAsync(bool enabled, CancellationToken cancellationToken)
    {
        var value = enabled ? bool.TrueString.ToLowerInvariant() : bool.FalseString.ToLowerInvariant();
        var request = GitRequest.Write(Path.GetTempPath(), "config", "--global", "--type=bool", SettingName, value);
        await clients.Unscoped.RunAsync(request, cancellationToken);
    }
}
