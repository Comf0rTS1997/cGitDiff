using System.Globalization;
using cGitDiff.Core.Git;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Rebase;

/// <summary>Runs `git rebase -i` and its continue and skip over an editor session, and turns the user's cancel into a quiet result.</summary>
public sealed class RebaseInteractiveService : IRebaseInteractiveService
{
    private const string TargetName = "The rebase target";
    private const string CommitName = "The commit";
    private const string RootSwitch = "--root";
    private const string HeadRevision = "HEAD";
    private const string RebaseMergeDirectory = "rebase-merge";
    private const string InteractiveMarkerFile = "interactive";
    private const string CommentKeyPattern = @"^core\.comment(char|string)$";
    private const string CommentStringKey = "core.commentstring";
    private const int NoMatchExitCode = 1;

    private readonly IGitClientFactory clients;
    private readonly MergeOperationRunner runner;
    private readonly IRebaseTodoService todos;
    private readonly RebaseEditorOptions options;

    public RebaseInteractiveService(IGitClientFactory clients, MergeOperationRunner runner, IRebaseTodoService todos, RebaseEditorOptions options)
    {
        this.clients = clients;
        this.runner = runner;
        this.todos = todos;
        this.options = options;
    }

    public Task<InteractiveRebaseResult> StartAsync(RepoContext repo, RebaseBase target, IRebaseEditorResponder responder, CancellationToken cancellationToken)
    {
        return RunAsync(repo, repo.WriteRequest("rebase", "-i", BaseArgument(target)), responder, cancellationToken);
    }

    public Task<InteractiveRebaseResult> ContinueAsync(RepoContext repo, IRebaseEditorResponder responder, CancellationToken cancellationToken)
    {
        return RunAsync(repo, repo.WriteRequest("rebase", "--continue"), responder, cancellationToken);
    }

    public Task<InteractiveRebaseResult> SkipAsync(RepoContext repo, IRebaseEditorResponder responder, CancellationToken cancellationToken)
    {
        return RunAsync(repo, repo.WriteRequest("rebase", "--skip"), responder, cancellationToken);
    }

    public bool IsInteractive(RepoContext repo)
    {
        return File.Exists(Path.Combine(repo.GitDir, RebaseMergeDirectory, InteractiveMarkerFile));
    }

    public async Task<int> CountCommitsAsync(RepoContext repo, RebaseBase target, CancellationToken cancellationToken)
    {
        var range = target.IsRoot ? HeadRevision : MergeArgument.Require(target.Onto, TargetName) + ".." + HeadRevision;
        var result = await clients.For(repo).RunAsync(repo.ReadRequest("rev-list", "--count", range), cancellationToken).ConfigureAwait(false);
        return int.Parse(result.StdoutText.Trim(), CultureInfo.InvariantCulture);
    }

    public async Task<string> ReadMessageAsync(RepoContext repo, string commitId, CancellationToken cancellationToken)
    {
        var request = repo.ReadRequest("log", "-1", "--format=%B", MergeArgument.Require(commitId, CommitName), "--");
        var result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return result.StdoutText.TrimEnd();
    }

    private static string BaseArgument(RebaseBase target)
    {
        return target.IsRoot ? RootSwitch : MergeArgument.Require(target.Onto, TargetName);
    }

    private async Task<InteractiveRebaseResult> RunAsync(RepoContext repo, GitRequest request, IRebaseEditorResponder responder, CancellationToken cancellationToken)
    {
        var comments = await ReadCommentSyntaxAsync(repo, cancellationToken).ConfigureAwait(false);
        var session = new RebaseEditorSession(todos, responder, options, comments, Path.Combine(repo.GitDir, RebaseMergeDirectory));

        await using (session.ConfigureAwait(false))
        {
            session.Start();

            try
            {
                var outcome = await runner.RunAsync(repo, request with { Environment = session.Environment }, cancellationToken).ConfigureAwait(false);
                return new InteractiveRebaseResult(outcome, session.WasCancelled);
            }
            catch (GitError) when (session.WasCancelled)
            {
                return new InteractiveRebaseResult(MergeOperationOutcome.NothingToDo, true);
            }
            catch (GitError error) when (session.Failure is not null)
            {
                throw new GitError(error.Args, error.ExitCode, error.Stderr, session.Failure.Message);
            }
        }
    }

    /// <summary>core.commentString wins over core.commentChar, as in git; neither set means the default.</summary>
    internal async Task<RebaseCommentSyntax> ReadCommentSyntaxAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        var request = repo.ReadRequest("config", "--get-regexp", CommentKeyPattern) with { AcceptedExitCodes = [NoMatchExitCode] };
        var result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        string? configured = null;

        foreach (var line in result.StdoutText.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var space = line.IndexOf(' ');

            if (space > 0 && (configured is null || line[..space].Equals(CommentStringKey, StringComparison.OrdinalIgnoreCase)))
            {
                configured = line[(space + 1)..].TrimEnd('\r');
            }
        }

        return new RebaseCommentSyntax(configured);
    }
}
