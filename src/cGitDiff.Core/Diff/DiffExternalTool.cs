using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Diff;

/// <summary>Opens one file of a diff target in the user's external diff tool through `git difftool`.</summary>
public sealed class DiffExternalTool
{
    private const int GitBadRevisionExitCode = 128;

    private readonly IGitClientFactory clients;

    public DiffExternalTool(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    /// <summary>Returns when the tool has closed; a null or blank tool name uses git's own diff.tool setting.</summary>
    public async Task LaunchAsync(RepoContext repo, DiffTarget target, string path, string? tool, CancellationToken cancellationToken)
    {
        DiffTarget sides = await DiffStashTargets.ForPathAsync(clients, repo, target, path, cancellationToken).ConfigureAwait(false);

        try
        {
            await RunAsync(repo, sides, path, tool, false, cancellationToken).ConfigureAwait(false);
        }
        catch (GitError error) when (DiffTargetRevisions.MayBeRootCommit(sides) && error.ExitCode == GitBadRevisionExitCode)
        {
            await RunAsync(repo, sides, path, tool, true, cancellationToken).ConfigureAwait(false);
        }
    }

    private Task RunAsync(RepoContext repo, DiffTarget target, string path, string? tool, bool rootAsEmptyTree, CancellationToken cancellationToken)
    {
        List<string> args = ["difftool", "--no-prompt"];

        if (!string.IsNullOrWhiteSpace(tool))
        {
            args.Add($"--tool={tool}");
        }

        args.AddRange(DiffTargetRevisions.ToArguments(target, rootAsEmptyTree));
        args.Add("--");
        args.Add(path);
        return clients.For(repo).RunAsync(repo.ReadRequest(args.ToArray()), cancellationToken);
    }
}
