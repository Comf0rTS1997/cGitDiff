using System.Text.RegularExpressions;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Rebase;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.Operations;
using cGitDiff.Platform;
using cGitDiff.Safety;
using cGitDiff.Toasts;
using cGitDiff.Workspace;

namespace cGitDiff.Rebase;

/// <summary>Starts an interactive rebase from a commit or from a typed revision and reports how it ended; one per window.</summary>
public sealed partial class RebaseActions
{
    public const string NotOnBranchMessage = "That commit is not part of the checked-out branch, so a rebase cannot start there.";
    public const string NothingToRebaseMessage = "There are no commits to rebase.";
    public const string CancelledMessage = "The rebase was cancelled; nothing changed.";
    public const string StoppedMessage = "The rebase stopped. Resolve it from the bar above, then continue.";
    public const string DoneMessage = "The rebase finished.";

    private const string RootText = "the first commit";
    private const string DetachedText = "HEAD";
    private const int ShortIdLength = 7;
    private const string OperationLabel = "Interactive rebase";
    private const string ProtectedAction = "rewrite its history with an interactive rebase";
    private const string PromptTitle = "Interactive rebase";
    private const string PromptLabel = "Rebase the commits after (branch, tag or commit, for example HEAD~5)";
    private const string PromptConfirm = "Continue";
    private const string PromptDefault = "HEAD~5";
    private const string EmptyRevisionProblem = "Enter a branch, tag or commit.";
    private const string OptionProblem = "A revision cannot start with a dash.";

    private readonly IWorkspace workspace;
    private readonly IRebaseInteractiveService rebases;
    private readonly IRebaseTodoService todos;
    private readonly IHistoryLogService log;
    private readonly IRepoRefService refs;
    private readonly IOperationRunner runner;
    private readonly IDialogService dialogs;
    private readonly ISafetyGuard safety;
    private readonly IToastService toasts;
    private readonly IPlatformUiDispatcher dispatcher;

    public RebaseActions(
        IWorkspace workspace,
        IRebaseInteractiveService rebases,
        IRebaseTodoService todos,
        IHistoryLogService log,
        IRepoRefService refs,
        IOperationRunner runner,
        IDialogService dialogs,
        ISafetyGuard safety,
        IToastService toasts,
        IPlatformUiDispatcher dispatcher)
    {
        this.workspace = workspace;
        this.rebases = rebases;
        this.todos = todos;
        this.log = log;
        this.refs = refs;
        this.runner = runner;
        this.dialogs = dialogs;
        this.safety = safety;
        this.toasts = toasts;
        this.dispatcher = dispatcher;
    }

    public bool HasRepository => workspace.Repo is not null;

    /// <summary>Makes the commit the first one of the rebase, so every commit from it to HEAD is listed.</summary>
    public Task StartFromCommitAsync(GitObjectId commit)
    {
        return StartAsync(async (repo, head, token) =>
        {
            var header = await log.GetHeaderAsync(repo, commit.ToString(), token);
            var onBranch = header is not null && await log.IsAncestorAsync(repo, commit, head, token);

            if (!onBranch)
            {
                throw new GitError([], GitError.NotStartedExitCode, string.Empty, NotOnBranchMessage);
            }

            return header!.Parents.Length == 0 ? RebaseBase.Root : RebaseBase.ParentOf(commit.ToString());
        });
    }

    /// <summary>Asks which revision to rebase after, then starts the rebase.</summary>
    public async Task StartFromPromptAsync()
    {
        var revision = await dialogs.PromptTextAsync(new PromptDialogRequest(PromptTitle, PromptLabel, PromptDefault, PromptConfirm, Validate));

        if (revision is not null)
        {
            await StartAsync((_, _, _) => Task.FromResult(new RebaseBase(revision.Trim())));
        }
    }

    private static string? Validate(string text)
    {
        var trimmed = text.Trim();
        return trimmed.Length == 0 ? EmptyRevisionProblem : trimmed[0] == '-' ? OptionProblem : null;
    }

    private async Task StartAsync(Func<RepoContext, GitObjectId, CancellationToken, Task<RebaseBase>> resolveTarget)
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var current = (await refs.GetRefsAsync(repo, CancellationToken.None)).Head;

        if (current.BranchName is { } branch && !await safety.ConfirmProtectedBranchAsync(branch, ProtectedAction))
        {
            return;
        }

        var result = await runner.RunAsync(new OperationRequest<InteractiveRebaseResult>(
            OperationLabel,
            (_, token) => RunAsync(repo, current, resolveTarget, token),
            RepoChangeFlags.All) { OfferAutostash = true });

        if (result.IsSuccess)
        {
            Report(result.Value!);
        }
    }

    private async Task<InteractiveRebaseResult> RunAsync(
        RepoContext repo,
        RepoHeadInfo head,
        Func<RepoContext, GitObjectId, CancellationToken, Task<RebaseBase>> resolveTarget,
        CancellationToken token)
    {
        var target = await resolveTarget(repo, head.Id, token);

        if (await rebases.CountCommitsAsync(repo, target, token) == 0)
        {
            return new InteractiveRebaseResult(MergeOperationOutcome.NothingToDo, false);
        }

        var responder = new RebaseDialogResponder(dialogs, dispatcher, todos, id => rebases.ReadMessageAsync(repo, id, token), TitleFor(head, target));
        return await rebases.StartAsync(repo, target, responder, token);
    }

    /// <summary>"Interactive rebase · branch onto base", as the demo words it, with every full commit id cut to seven characters.</summary>
    internal static string TitleFor(RepoHeadInfo head, RebaseBase target)
    {
        var onto = target.IsRoot ? RootText : FullIdPattern().Replace(target.Onto!, match => match.Value[..ShortIdLength]);
        return $"{RebaseDialogResponder.DefaultTitle} · {head.BranchName ?? DetachedText} onto {onto}";
    }

    private void Report(InteractiveRebaseResult result)
    {
        if (result.WasCancelled)
        {
            toasts.Info(CancelledMessage);
        }
        else if (result.Outcome == MergeOperationOutcome.NothingToDo)
        {
            toasts.Info(NothingToRebaseMessage);
        }
        else if (result.Outcome == MergeOperationOutcome.Stopped)
        {
            toasts.Warning(StoppedMessage);
        }
        else
        {
            toasts.Success(DoneMessage);
        }
    }

    [GeneratedRegex("[0-9a-f]{40}")]
    private static partial Regex FullIdPattern();
}
