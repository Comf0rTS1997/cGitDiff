using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Undo;

/// <summary>Decides what the last operation was and builds the plan that reverses it, or none when it cannot be sure.</summary>
internal sealed class UndoPlanner
{
    private const int ReflogWindow = 20;
    private const int BranchReflogWindow = 2;
    private const int MissingExitCode = 1;
    private const int ShortLength = 7;
    private const string DetachedLabel = "HEAD";
    private const string HeadRef = "HEAD";
    private const string KeepDescription = ", updating the files to match";
    private const string SoftDescription = ", keeping its changes staged";
    private const string MixedDescription = ", keeping the files as they are";

    private readonly IGitClientFactory clients;
    private readonly RepoStateReader states;
    private readonly UndoReflogReader reflogs;
    private readonly UndoBranchDeletion deletions;

    public UndoPlanner(IGitClientFactory clients, RepoStateReader states, GitCommandLog log)
    {
        this.clients = clients;
        this.states = states;
        reflogs = new UndoReflogReader(clients);
        deletions = new UndoBranchDeletion(log);
    }

    public async Task<UndoPlan?> PlanAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        RepoState state = await states.ReadAsync(repo, cancellationToken).ConfigureAwait(false);

        if (state.IsInProgress)
        {
            return null;
        }

        (string Name, string AbbreviatedTip)? deleted = deletions.FindNewest(repo);

        if (deleted is not null)
        {
            return await PlanBranchRestoreAsync(repo, deleted.Value.Name, deleted.Value.AbbreviatedTip, cancellationToken).ConfigureAwait(false);
        }

        return await PlanFromReflogAsync(repo, state.Head, cancellationToken).ConfigureAwait(false);
    }

    private async Task<UndoPlan?> PlanBranchRestoreAsync(RepoContext repo, string name, string abbreviatedTip, CancellationToken cancellationToken)
    {
        GitObjectId existing = await ResolveAsync(repo, RepoRefNames.LocalBranchPrefix + name, cancellationToken).ConfigureAwait(false);
        GitObjectId tip = await ResolveAsync(repo, abbreviatedTip + "^{commit}", cancellationToken).ConfigureAwait(false);

        if (!existing.IsEmpty || tip.IsEmpty)
        {
            return null;
        }

        string description = $"Recreate branch '{name}' at {tip.ToShortString(ShortLength)}.";
        return new UndoPlan(UndoKind.BranchDelete, description, [new UndoStep(["branch", name, tip.ToString()])], false);
    }

    private async Task<UndoPlan?> PlanFromReflogAsync(RepoContext repo, RepoHeadInfo head, CancellationToken cancellationToken)
    {
        GitObjectId current = await ResolveAsync(repo, HeadRef, cancellationToken).ConfigureAwait(false);

        if (current.IsEmpty)
        {
            return null;
        }

        IReadOnlyList<UndoReflogEntry> entries = await reflogs.ReadAsync(repo, HeadRef, ReflogWindow, cancellationToken).ConfigureAwait(false);
        int top = IndexOfLastOperation(entries);

        if (top < 0 || top + 1 >= entries.Count || entries[top].Id != current)
        {
            return null;
        }

        UndoReflogEntry entry = entries[top];
        UndoClassification? kind = UndoReflogClassifier.Classify(entry.Subject);

        if (kind is null)
        {
            return null;
        }

        GitObjectId before = kind.Kind == UndoKind.Rebase
            ? await ReadRebaseOriginAsync(repo, head, current, cancellationToken).ConfigureAwait(false)
            : entries[top + 1].Id;

        if (before.IsEmpty || before == current)
        {
            return null;
        }

        string? resetSwitch = kind.ResetSwitch ?? await ChooseResetSwitchAsync(repo, before, cancellationToken).ConfigureAwait(false);
        return resetSwitch is null ? null : Build(kind.Kind, head, entry.Subject, before, resetSwitch);
    }

    private async Task<GitObjectId> ReadRebaseOriginAsync(RepoContext repo, RepoHeadInfo head, GitObjectId current, CancellationToken cancellationToken)
    {
        if (head.BranchName is null)
        {
            return GitObjectId.Empty;
        }

        string branchRef = RepoRefNames.LocalBranchPrefix + head.BranchName;
        IReadOnlyList<UndoReflogEntry> entries = await reflogs.ReadAsync(repo, branchRef, BranchReflogWindow, cancellationToken).ConfigureAwait(false);
        bool isFinish = entries.Count == BranchReflogWindow && entries[0].Id == current && UndoReflogClassifier.IsRebaseFinish(entries[0].Subject);
        return isFinish ? entries[1].Id : GitObjectId.Empty;
    }

    private async Task<string?> ChooseResetSwitchAsync(RepoContext repo, GitObjectId before, CancellationToken cancellationToken)
    {
        if (await IsCleanAsync(repo, cancellationToken).ConfigureAwait(false))
        {
            return UndoReflogClassifier.KeepSwitch;
        }

        if (await MatchesAsync(repo, before, true, cancellationToken).ConfigureAwait(false))
        {
            return UndoReflogClassifier.SoftSwitch;
        }

        return await MatchesAsync(repo, before, false, cancellationToken).ConfigureAwait(false) ? UndoReflogClassifier.MixedSwitch : null;
    }

    private async Task<bool> IsCleanAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        GitResult status = await clients.For(repo).RunAsync(repo.ReadRequest("status", "--porcelain", "--untracked-files=no"), cancellationToken).ConfigureAwait(false);
        return status.Stdout.IsEmpty;
    }

    private async Task<bool> MatchesAsync(RepoContext repo, GitObjectId commit, bool indexOnly, CancellationToken cancellationToken)
    {
        string[] args = indexOnly ? ["diff", "--cached", "--quiet", commit.ToString()] : ["diff", "--quiet", commit.ToString()];
        GitRequest request = repo.ReadRequest(args) with { AcceptedExitCodes = [MissingExitCode] };
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0;
    }

    private async Task<GitObjectId> ResolveAsync(RepoContext repo, string rev, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("rev-parse", "--verify", "--quiet", rev) with { AcceptedExitCodes = [MissingExitCode] };
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0 ? GitObjectId.Parse(result.StdoutText.Trim()) : GitObjectId.Empty;
    }

    private static int IndexOfLastOperation(IReadOnlyList<UndoReflogEntry> entries)
    {
        int index = 0;

        while (index + 1 < entries.Count && IsNoOp(entries[index], entries[index + 1]))
        {
            index++;
        }

        return entries.Count == 0 ? -1 : index;
    }

    private static bool IsNoOp(UndoReflogEntry entry, UndoReflogEntry older)
    {
        return entry.Id == older.Id && entry.Subject.StartsWith(UndoReflogClassifier.ResetSubjectPrefix, StringComparison.Ordinal);
    }

    private static UndoPlan Build(UndoKind kind, RepoHeadInfo head, string subject, GitObjectId before, string resetSwitch)
    {
        string where = head.BranchName ?? DetachedLabel;
        string description = $"Move {where} back to {before.ToShortString(ShortLength)} (before '{subject}'){DescribeSwitch(resetSwitch)}.";
        return new UndoPlan(kind, description, [new UndoStep(["reset", resetSwitch, before.ToString()])], false);
    }

    private static string DescribeSwitch(string resetSwitch)
    {
        return resetSwitch switch
        {
            UndoReflogClassifier.SoftSwitch => SoftDescription,
            UndoReflogClassifier.KeepSwitch => KeepDescription,
            _ => MixedDescription,
        };
    }
}
