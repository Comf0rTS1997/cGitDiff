using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Sync;

/// <summary>The pull.* git settings that the merge and rebase steps of a pull keep honouring, read with `git config --get`.</summary>
internal sealed record SyncPullConfig(string? FastForwardSwitch, bool RebaseMerges, bool Autostash)
{
    private const int MissingKeyExitCode = 1;
    private const string FastForwardKey = "pull.ff";
    private const string RebaseKey = "pull.rebase";
    private const string AutostashKey = "pull.autostash";
    private const string OnlyValue = "only";
    private const string MergesValue = "merges";
    private const string TrueValue = "true";
    private const string FastForwardOnlySwitch = "--ff-only";
    private const string NoFastForwardSwitch = "--no-ff";
    private const string FastForwardSwitchName = "--ff";

    private static readonly string[] TrueSpellings = [TrueValue, "yes", "on", "1"];
    private static readonly string[] FalseSpellings = ["false", "no", "off", "0"];

    public static async Task<SyncPullConfig> ReadAsync(IGitClient client, RepoContext repo, CancellationToken cancellationToken)
    {
        Task<string?> fastForward = ReadValueAsync(client, repo, cancellationToken, "--get", FastForwardKey);
        Task<string?> rebase = ReadValueAsync(client, repo, cancellationToken, "--get", RebaseKey);
        Task<string?> autostash = ReadValueAsync(client, repo, cancellationToken, "--type=bool", "--get", AutostashKey);
        await Task.WhenAll(fastForward, rebase, autostash).ConfigureAwait(false);
        return new SyncPullConfig(
            FastForwardSwitchOf(await fastForward.ConfigureAwait(false)),
            IsRebaseMerges(await rebase.ConfigureAwait(false)),
            await autostash.ConfigureAwait(false) == TrueValue);
    }

    /// <summary>The merge switch that pull.ff stands for, or null when it is not set or not a value git knows.</summary>
    internal static string? FastForwardSwitchOf(string? value)
    {
        string? normal = value?.Trim().ToLowerInvariant();

        if (normal == OnlyValue)
        {
            return FastForwardOnlySwitch;
        }

        if (normal is not null && FalseSpellings.Contains(normal))
        {
            return NoFastForwardSwitch;
        }

        return normal is not null && TrueSpellings.Contains(normal) ? FastForwardSwitchName : null;
    }

    internal static bool IsRebaseMerges(string? value)
    {
        return string.Equals(value?.Trim(), MergesValue, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<string?> ReadValueAsync(IGitClient client, RepoContext repo, CancellationToken cancellationToken, params string[] configArguments)
    {
        GitRequest request = repo.ReadRequest(["config", .. configArguments]) with { AcceptedExitCodes = [MissingKeyExitCode] };
        GitResult result = await client.RunAsync(request, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0 ? result.StdoutText.Trim() : null;
    }
}
