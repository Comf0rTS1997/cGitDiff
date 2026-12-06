using cGitDiff.Stash;

namespace cGitDiff.Changes;

/// <summary>Tells the view which rows a refresh moves between the staged and unstaged groups, before and after the list changes; one per page.</summary>
public sealed class ChangesSlide
{
    private readonly IStashTossFaultLog faults;

    public ChangesSlide(IStashTossFaultLog faults)
    {
        this.faults = faults;
    }

    /// <summary>Raised while the rows of the moved files still show where they were.</summary>
    public event EventHandler<IReadOnlyList<ChangesSlideMove>>? Leaving;

    /// <summary>Raised once the list holds the rows of the moved files in their new group.</summary>
    public event EventHandler<IReadOnlyList<ChangesSlideMove>>? Arrived;

    /// <summary>Finds the moves from the shown rows to the next ones and tells the view; nothing is computed while no view listens.</summary>
    public IReadOnlyList<ChangesSlideMove> Leave(IReadOnlyList<ChangesListItem> shown, IReadOnlyList<ChangesListItem> next)
    {
        if (Leaving is null)
        {
            return [];
        }

        IReadOnlyList<ChangesSlideMove> moves = ChangesSlideMoves.Between(shown, next);

        if (moves.Count > 0)
        {
            Raise(Leaving, moves);
        }

        return moves;
    }

    public void Arrive(IReadOnlyList<ChangesSlideMove> moves)
    {
        if (moves.Count > 0)
        {
            Raise(Arrived, moves);
        }
    }

    internal void ReportFault(Exception fault)
    {
        faults.Report(fault);
    }

    /// <summary>Calls every handler on its own, so a fault of the animation is reported and never stops the refresh that moved the rows.</summary>
    private void Raise(EventHandler<IReadOnlyList<ChangesSlideMove>>? handlers, IReadOnlyList<ChangesSlideMove> moves)
    {
        if (handlers is null)
        {
            return;
        }

        foreach (Delegate handler in handlers.GetInvocationList())
        {
            try
            {
                ((EventHandler<IReadOnlyList<ChangesSlideMove>>)handler)(this, moves);
            }
            catch (Exception fault) when (!StashTossFaults.IsCritical(fault))
            {
                ReportFault(fault);
            }
        }
    }
}
