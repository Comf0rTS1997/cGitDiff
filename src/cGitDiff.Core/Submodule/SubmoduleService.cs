using cGitDiff.Core.Git;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Submodule;

/// <summary>Lists submodules from .gitmodules plus git submodule status, and updates them with git submodule update.</summary>
public sealed class SubmoduleService : ISubmoduleService
{
    private const string GitmodulesFile = ".gitmodules";
    private const string PathLabel = "A submodule path";
    private const int NoMatchExitCode = 1;

    private readonly IGitClientFactory clients;

    public SubmoduleService(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    public async Task<IReadOnlyList<SubmoduleInfo>> ListAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        if (!File.Exists(Path.Combine(repo.WorktreeRoot, GitmodulesFile)))
        {
            return [];
        }

        IGitClient client = clients.For(repo);
        GitRequest declared = repo.ReadRequest("config", "-f", GitmodulesFile, "-z", "--get-regexp", SubmoduleParser.GitmodulesPattern) with { AcceptedExitCodes = [NoMatchExitCode] };
        GitResult declarations = await client.RunAsync(declared, cancellationToken).ConfigureAwait(false);
        GitResult status = await client.RunAsync(repo.ReadRequest("submodule", "status"), cancellationToken).ConfigureAwait(false);
        return SubmoduleParser.ParseStatus(status.StdoutText, SubmoduleParser.ParseDeclarations(declarations.StdoutText));
    }

    public async Task UpdateAsync(RepoContext repo, string? relativePath, bool initialize, IProgress<GitProgress> progress, CancellationToken cancellationToken)
    {
        var args = new List<string> { "submodule", "update", "--recursive", "--progress" };

        if (initialize)
        {
            args.Add("--init");
        }

        if (relativePath is not null)
        {
            args.Add("--");
            args.Add(MergeArgument.Require(relativePath, PathLabel));
        }

        GitRequest request = repo.WriteRequest([.. args]) with { Progress = progress };
        await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
    }
}
