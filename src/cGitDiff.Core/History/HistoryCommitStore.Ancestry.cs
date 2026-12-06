using cGitDiff.Core.Git;

namespace cGitDiff.Core.History;

public sealed partial class HistoryCommitStore
{
    /// <summary>Walks the parent links from the descendant looking for the candidate; Unknown when a commit is not loaded or the loaded part cannot rule it out.</summary>
    public HistoryAncestry IsAncestorOrSelf(GitObjectId candidate, GitObjectId descendant)
    {
        if (!TryGetIndex(candidate, out int target) || !TryGetIndex(descendant, out int start))
        {
            return HistoryAncestry.Unknown;
        }

        bool pruned = IsIndexOrderTopological;
        var seen = new bool[count];
        var pending = new Stack<int>();
        bool sawMissingParent = false;
        pending.Push(start);

        while (pending.TryPop(out int current))
        {
            if (current == target)
            {
                return HistoryAncestry.Yes;
            }

            if (seen[current])
            {
                continue;
            }

            seen[current] = true;
            sawMissingParent |= PushParents(current, target, pruned, pending);
        }

        return pruned || !sawMissingParent ? HistoryAncestry.No : HistoryAncestry.Unknown;
    }

    private bool PushParents(int commit, int target, bool pruned, Stack<int> pending)
    {
        bool sawMissingParent = false;

        foreach (int parent in ParentsOf(commit))
        {
            if (parent == MissingParent)
            {
                sawMissingParent = true;
                continue;
            }

            // In topological order an ancestor always sits after its descendants, so nothing past the target can lead back to it.
            if (!pruned || parent <= target)
            {
                pending.Push(parent);
            }
        }

        return sawMissingParent;
    }
}
