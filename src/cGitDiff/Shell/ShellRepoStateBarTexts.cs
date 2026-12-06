using cGitDiff.Core.Repo;
using cGitDiff.RichText;

namespace cGitDiff.Shell;

/// <summary>The texts of the bars the shell owns: a bold lead phrase, then the rest in plain words.</summary>
public static class ShellRepoStateBarTexts
{
    private const string RefsPrefix = "refs/heads/";
    private const string Dash = " — ";

    public static RichTextLine InProgress(ShellRepoSnapshot snapshot)
    {
        var state = snapshot.State;
        var details = snapshot.Operation;
        var runs = new List<RichTextRun>();
        switch (state.Kind)
        {
            case RepoStateKind.Rebase:
                runs.Add(RichTextRun.Bold("Rebase in progress"));
                AddRebase(runs, state, details);
                break;
            case RepoStateKind.Merge:
                runs.Add(RichTextRun.Bold("Merge in progress"));
                AddMerge(runs, snapshot);
                break;
            case RepoStateKind.CherryPick:
                runs.Add(RichTextRun.Bold("Cherry-pick in progress"));
                AddStoppedCommit(runs, details.StoppedCommit);
                break;
            case RepoStateKind.Revert:
                runs.Add(RichTextRun.Bold("Revert in progress"));
                AddStoppedCommit(runs, details.StoppedCommit);
                break;
            case RepoStateKind.Am:
                runs.Add(RichTextRun.Bold("Applying a patch series"));
                runs.Add(RichTextRun.Plain($"{Dash}step {state.Step} of {state.Total}."));
                break;
            default:
                return new RichTextLine("An operation is in progress.");
        }

        AddConflicts(runs, snapshot);
        return new RichTextLine(runs);
    }

    public static RichTextLine LooseConflicts(int count)
    {
        return RichTextLine.Of(RichTextRun.Bold(ConflictCount(count)), RichTextRun.Plain($"{Dash}resolve them, then stage the files."));
    }

    public static RichTextLine Detached(string shortId)
    {
        return RichTextLine.Of(
            RichTextRun.Bold("Detached HEAD"),
            RichTextRun.Plain(" at "),
            RichTextRun.Mono(shortId),
            RichTextRun.Plain($"{Dash}new commits here belong to no branch."));
    }

    public static RichTextLine Locked(string reason)
    {
        var because = reason.Length > 0 ? $"{Dash}{reason}" : string.Empty;
        return RichTextLine.Of(RichTextRun.Bold("This worktree is locked"), RichTextRun.Plain($"{because}. Git will not prune or remove it."));
    }

    public static RichTextLine Diverged(string? upstream, int ahead, int behind)
    {
        return RichTextLine.Of(RichTextRun.Bold($"Your branch and {upstream} have diverged"), RichTextRun.Plain($": {ahead} ahead, {behind} behind."));
    }

    public static string ConflictCount(int count)
    {
        return count == 1 ? "1 file in conflict" : $"{count} files in conflict";
    }

    public static string ResolveLabel(int count)
    {
        return count == 1 ? "Resolve 1 conflict" : $"Resolve {count} conflicts";
    }

    // "feature onto abc1234: applying 2 of 5 (def5678 subject)."; a piece git does not hold is left out.
    private static void AddRebase(List<RichTextRun> runs, RepoState state, RepoOperationDetails details)
    {
        var branch = details.RebaseBranch ?? BranchOfHeadName(state.RebaseHeadName);
        runs.Add(RichTextRun.Plain(Dash));
        if (details.RebaseOnto is { } onto)
        {
            runs.Add(RichTextRun.Plain(branch is null ? "onto " : $"{branch} onto "));
            runs.Add(RichTextRun.Mono(onto.ShortId));
            runs.Add(RichTextRun.Plain(": "));
        }
        else if (branch is not null)
        {
            runs.Add(RichTextRun.Plain($"{branch}: "));
        }

        runs.Add(RichTextRun.Plain($"applying {state.Step} of {state.Total}"));
        if (details.StoppedCommit is { } stopped)
        {
            runs.Add(RichTextRun.Plain(" ("));
            runs.Add(RichTextRun.Mono(stopped.ShortId));
            runs.Add(RichTextRun.Plain($" {stopped.Subject})"));
        }

        runs.Add(RichTextRun.Plain("."));
    }

    // "side into main." with the merge head's name, or its id when git kept no name; nothing to name leaves the lead alone.
    private static void AddMerge(List<RichTextRun> runs, ShellRepoSnapshot snapshot)
    {
        var details = snapshot.Operation;
        if (details.MergeHeadName is null && details.MergeHead is null)
        {
            runs.Add(RichTextRun.Plain("."));
            return;
        }

        runs.Add(RichTextRun.Plain(Dash));
        runs.Add(details.MergeHeadName is { } name ? RichTextRun.Plain(name) : RichTextRun.Mono(details.MergeHead!.ShortId));
        runs.Add(RichTextRun.Plain(snapshot.Branch is { } branch ? $" into {branch}." : "."));
    }

    private static void AddStoppedCommit(List<RichTextRun> runs, RepoOperationCommit? stopped)
    {
        if (stopped is null)
        {
            runs.Add(RichTextRun.Plain("."));
            return;
        }

        runs.Add(RichTextRun.Plain(Dash));
        runs.Add(RichTextRun.Mono(stopped.ShortId));
        runs.Add(RichTextRun.Plain($" {stopped.Subject}."));
    }

    private static void AddConflicts(List<RichTextRun> runs, ShellRepoSnapshot snapshot)
    {
        if (snapshot.HasConflicts)
        {
            runs.Add(RichTextRun.Plain($" {ConflictCount(snapshot.ConflictPaths.Count)}."));
        }
        else if (snapshot.State.Kind == RepoStateKind.Merge)
        {
            runs.Add(RichTextRun.Plain(" All conflicts resolved."));
        }
    }

    private static string? BranchOfHeadName(string? headName)
    {
        if (string.IsNullOrEmpty(headName))
        {
            return null;
        }

        return headName.StartsWith(RefsPrefix, StringComparison.Ordinal) ? headName[RefsPrefix.Length..] : headName;
    }
}
