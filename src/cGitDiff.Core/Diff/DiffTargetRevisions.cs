using cGitDiff.Core.Git;

namespace cGitDiff.Core.Diff;

/// <summary>Turns a DiffTarget into the git arguments that select its two sides and into the revision of each side.</summary>
internal static class DiffTargetRevisions
{
    private const string Head = "HEAD";
    private const string Sha1EmptyTree = "4b825dc642cb6eb9a060e54bf8d69288fbee4904";
    private const string Sha256EmptyTree = "6ef19b41225c5369f1c104d45d8d85efa9b057b53b14b4b9b9939dd74decc5321";

    /// <summary>The arguments that follow `diff` to select the sides; rootAsEmptyTree diffs a root commit against the empty tree.</summary>
    public static IReadOnlyList<string> ToArguments(DiffTarget target, bool rootAsEmptyTree)
    {
        return target switch
        {
            DiffTarget.WorkingTreeVsIndex => [],
            DiffTarget.IndexVsHead => ["--cached"],
            DiffTarget.CommitVsFirstParent commit => [rootAsEmptyTree ? EmptyTree(commit.Id) : $"{commit.Id}^", commit.Id.ToString()],
            DiffTarget.CommitVsParent commit => [$"{commit.Id}^{commit.ParentNumber}", commit.Id.ToString()],
            DiffTarget.CommitRange range => [range.ThreeDot ? $"{range.From}...{range.To}" : $"{range.From}..{range.To}"],
            DiffTarget.CommitVsWorkingTree working => [working.Rev],
            DiffTarget.StashChanges stash => [$"stash@{{{stash.Index}}}^1", $"stash@{{{stash.Index}}}"],
            DiffTarget.StashCommit stash => [$"{stash.Id}^1", stash.Id.ToString()],
            DiffTarget.StashUntracked stash => [EmptyTree(stash.Id), UntrackedTree(stash.Id)],
            _ => throw new NotSupportedException($"Unknown diff target {target.GetType().Name}."),
        };
    }

    /// <summary>The revision of one side, or null for the old side of a three-dot range, which needs the merge base first.</summary>
    public static string? SideRevision(DiffTarget target, DiffSide side)
    {
        return target switch
        {
            DiffTarget.WorkingTreeVsIndex => side == DiffSide.Old ? DiffRevisions.Index : DiffRevisions.WorkingTree,
            DiffTarget.IndexVsHead => side == DiffSide.Old ? Head : DiffRevisions.Index,
            DiffTarget.CommitVsFirstParent commit => side == DiffSide.Old ? $"{commit.Id}^" : commit.Id.ToString(),
            DiffTarget.CommitVsParent commit => side == DiffSide.Old ? $"{commit.Id}^{commit.ParentNumber}" : commit.Id.ToString(),
            DiffTarget.CommitRange range => side == DiffSide.New ? range.To : range.ThreeDot ? null : range.From,
            DiffTarget.CommitVsWorkingTree working => side == DiffSide.Old ? working.Rev : DiffRevisions.WorkingTree,
            DiffTarget.StashChanges stash => side == DiffSide.Old ? $"stash@{{{stash.Index}}}^1" : $"stash@{{{stash.Index}}}",
            DiffTarget.StashCommit stash => side == DiffSide.Old ? $"{stash.Id}^1" : stash.Id.ToString(),
            DiffTarget.StashUntracked stash => side == DiffSide.Old ? EmptyTree(stash.Id) : UntrackedTree(stash.Id),
            _ => throw new NotSupportedException($"Unknown diff target {target.GetType().Name}."),
        };
    }

    /// <summary>The revision of a stash's untracked files, which git keeps in the third parent of the stash commit.</summary>
    public static string UntrackedTree(GitObjectId stash)
    {
        return $"{stash}^3";
    }

    public static bool NewSideIsWorkingTree(DiffTarget target)
    {
        return SideRevision(target, DiffSide.New) == DiffRevisions.WorkingTree;
    }

    /// <summary>True for targets whose first side is a parent that a root commit does not have.</summary>
    public static bool MayBeRootCommit(DiffTarget target)
    {
        return target is DiffTarget.CommitVsFirstParent;
    }

    private static string EmptyTree(GitObjectId id)
    {
        return id.HexLength == GitObjectId.Sha256HexLength ? Sha256EmptyTree : Sha1EmptyTree;
    }
}
