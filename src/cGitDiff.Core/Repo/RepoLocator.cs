using cGitDiff.Core.Git;

namespace cGitDiff.Core.Repo;

/// <summary>Turns a folder path into a RepoContext, or says plainly why it is not a repository.</summary>
public sealed class RepoLocator
{
    private const string NotARepositoryText = "not a git repository";
    private const int ExpectedLineCount = 3;

    private readonly IGitClientFactory clients;

    public RepoLocator(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    public async Task<RepoContext> OpenAsync(string path, CancellationToken cancellationToken)
    {
        string folder = Path.GetFullPath(path);

        if (!Directory.Exists(folder))
        {
            throw new GitError([], GitError.NotStartedExitCode, string.Empty, $"The folder does not exist: {folder}");
        }

        GitRequest request = GitRequest.Read(folder, "rev-parse", "--path-format=absolute", "--show-toplevel", "--absolute-git-dir", "--git-common-dir");
        GitResult result = await RunRevParseAsync(request, folder, cancellationToken).ConfigureAwait(false);
        return Parse(result.StdoutText, request.Args);
    }

    private async Task<GitResult> RunRevParseAsync(GitRequest request, string folder, CancellationToken cancellationToken)
    {
        try
        {
            return await clients.Unscoped.RunAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (GitError ex) when (ex.Stderr.Contains(NotARepositoryText, StringComparison.OrdinalIgnoreCase))
        {
            throw new GitError(ex.Args, ex.ExitCode, ex.Stderr, $"This folder is not a Git repository: {folder}");
        }
    }

    private static RepoContext Parse(string output, IReadOnlyList<string> args)
    {
        string[] lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (lines.Length != ExpectedLineCount)
        {
            throw new GitError(args, 0, output, "Git returned an unexpected answer for the repository location.");
        }

        string worktreeRoot = Normalize(lines[0]);
        string gitDir = Normalize(lines[1]);
        string commonDir = Normalize(lines[2]);
        bool isMain = string.Equals(gitDir, commonDir, StringComparison.OrdinalIgnoreCase);
        return new RepoContext(worktreeRoot, gitDir, commonDir, isMain, Path.GetFileName(worktreeRoot));
    }

    private static string Normalize(string path)
    {
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }
}
