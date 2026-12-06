using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Lfs;

/// <summary>Finds out whether git-lfs runs and whether its filter and hooks are set up for a repository.</summary>
internal sealed class LfsStatusReader
{
    private const string VersionPrefix = "git-lfs/";
    private const string FilterKey = "filter.lfs.clean";
    private const string HooksPath = "hooks";
    private const string HookCommand = "git lfs";
    private const int KeyMissingExitCode = 1;
    private const char LineFeed = '\n';
    private const char Space = ' ';

    private static readonly string[] HookNames = ["pre-push", "post-checkout", "post-commit", "post-merge"];

    private readonly IGitClientFactory clients;

    public LfsStatusReader(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    public async Task<LfsStatus> ReadAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        IGitClient client = clients.For(repo);
        string version;

        try
        {
            GitResult env = await client.RunAsync(repo.ReadRequest("lfs", "env"), cancellationToken).ConfigureAwait(false);
            version = VersionOf(env.StdoutText);
        }
        catch (GitError notAvailable)
        {
            return LfsStatus.Unavailable(notAvailable.Message);
        }

        bool filter = await IsFilterInstalledAsync(client, repo, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<string> missing = await FindMissingHooksAsync(client, repo, cancellationToken).ConfigureAwait(false);
        return new LfsStatus(true, version, filter, missing, null);
    }

    private static string VersionOf(string envOutput)
    {
        string first = envOutput.Split(LineFeed)[0].Trim();
        int end = first.IndexOf(Space);
        string token = end < 0 ? first : first[..end];
        return token.StartsWith(VersionPrefix, StringComparison.Ordinal) ? token[VersionPrefix.Length..] : token;
    }

    private static async Task<bool> IsFilterInstalledAsync(IGitClient client, RepoContext repo, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("config", "--get", FilterKey) with { AcceptedExitCodes = [KeyMissingExitCode] };
        GitResult result = await client.RunAsync(request, cancellationToken).ConfigureAwait(false);
        return result.StdoutText.Trim().Length > 0;
    }

    private static async Task<IReadOnlyList<string>> FindMissingHooksAsync(IGitClient client, RepoContext repo, CancellationToken cancellationToken)
    {
        GitResult located = await client.RunAsync(repo.ReadRequest("rev-parse", "--git-path", HooksPath), cancellationToken).ConfigureAwait(false);
        string directory = Path.Combine(repo.WorktreeRoot, located.StdoutText.Trim());
        var missing = new List<string>();

        foreach (string hook in HookNames)
        {
            if (!await IsLfsHookAsync(Path.Combine(directory, hook), cancellationToken).ConfigureAwait(false))
            {
                missing.Add(hook);
            }
        }

        return missing;
    }

    private static async Task<bool> IsLfsHookAsync(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        string text = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        return text.Contains(HookCommand, StringComparison.OrdinalIgnoreCase);
    }
}
