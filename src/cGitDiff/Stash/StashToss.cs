using cGitDiff.Core.Stash;

namespace cGitDiff.Stash;

/// <summary>Which files of the Changes list a stash takes, so the animation knows which rows to crumple.</summary>
public enum StashTossScope
{
    Paths,
    All,
    Staged,
    Unstaged,
}

/// <summary>The group of the Changes list a file row sits in.</summary>
public enum StashTossFileGroup
{
    Conflicts,
    Staged,
    Unstaged,
}

/// <summary>What a stash is about to take, as far as the animation needs to know.</summary>
public sealed record StashTossRequest(StashTossScope Scope, IReadOnlyList<string> Paths, bool IncludeUntracked)
{
    public StashTossRequest(StashTossScope scope, IReadOnlyList<string> paths)
        : this(scope, paths, true)
    {
    }

    public static StashTossRequest Of(StashPushRequest request)
    {
        if (request.Paths.Count > 0)
        {
            return new StashTossRequest(StashTossScope.Paths, request.Paths, request.IncludeUntracked);
        }

        if (request.StagedOnly)
        {
            return new StashTossRequest(StashTossScope.Staged, [], request.IncludeUntracked);
        }

        return new StashTossRequest(request.KeepIndex ? StashTossScope.Unstaged : StashTossScope.All, [], request.IncludeUntracked);
    }

    /// <summary>Whether the row of a file takes part, so the rows of files git leaves in the tree stay where they are.</summary>
    public bool Takes(StashTossFileGroup group, string path, bool isUntracked)
    {
        if (group == StashTossFileGroup.Conflicts || (isUntracked && !IncludeUntracked))
        {
            return false;
        }

        return Scope switch
        {
            StashTossScope.Paths => Paths.Contains(path),
            StashTossScope.Staged => group == StashTossFileGroup.Staged,
            StashTossScope.Unstaged => group == StashTossFileGroup.Unstaged,
            _ => true,
        };
    }
}

public enum StashTossOutcome
{
    Pending,
    Succeeded,
    Failed,
}

/// <summary>One stash on its way into the bin; the stash code settles its outcome and the view reports take-off and landing.</summary>
public sealed class StashTossFlight
{
    private readonly StashToss owner;
    private bool isAirborne;
    private bool isDone;

    internal StashTossFlight(StashToss owner, StashTossRequest request)
    {
        this.owner = owner;
        Request = request;
    }

    /// <summary>Raised once, when the stash is known to have succeeded or failed.</summary>
    public event EventHandler<StashTossFlight>? OutcomeSettled;

    public StashTossRequest Request { get; }

    public StashTossOutcome Outcome { get; private set; }

    public bool IsAirborne => isAirborne;

    public bool IsDone => isDone;

    public void Succeed()
    {
        Settle(StashTossOutcome.Succeeded);
    }

    /// <summary>Settles a stash that failed or took nothing; a no-op once the outcome is known, so it is safe in a finally.</summary>
    public void Fail()
    {
        if (!Settle(StashTossOutcome.Failed))
        {
            return;
        }

        Leave(false);
    }

    /// <summary>The ball left the rows, so the bin opens its lid.</summary>
    public void TakeOff()
    {
        if (isAirborne || isDone)
        {
            return;
        }

        isAirborne = true;
        owner.RaiseTookOff(this);
    }

    /// <summary>The ball fell into the bin.</summary>
    public void Land()
    {
        Leave(true);
    }

    /// <summary>The view dropped the flight, for instance because its window closed; the bin is not told to shake.</summary>
    public void Abandon()
    {
        Leave(false);
    }

    private bool Settle(StashTossOutcome outcome)
    {
        if (Outcome != StashTossOutcome.Pending)
        {
            return false;
        }

        Outcome = outcome;
        owner.Raise(OutcomeSettled, this);
        return true;
    }

    private void Leave(bool landed)
    {
        if (isDone)
        {
            return;
        }

        isDone = true;

        if (!isAirborne)
        {
            return;
        }

        isAirborne = false;
        owner.RaiseLeft(this, landed);
    }
}

/// <summary>Tells the window which stash is under way and how it ended; one per window.</summary>
public sealed class StashToss
{
    private readonly IStashTossFaultLog faults;
    private int airborneCount;

    public StashToss(IStashTossFaultLog faults)
    {
        this.faults = faults;
    }

    /// <summary>For tests and callers without an app: faults go to the trace only.</summary>
    internal StashToss()
        : this(new StashTossTraceFaults())
    {
    }

    /// <summary>Raised when a stash starts, before git runs.</summary>
    public event EventHandler<StashTossFlight>? Started;

    /// <summary>Raised when a ball leaves the rows and the lid should open.</summary>
    public event EventHandler<StashTossFlight>? TookOff;

    /// <summary>Raised when a ball fell into the bin.</summary>
    public event EventHandler<StashTossFlight>? Landed;

    /// <summary>Raised when a ball in the air ended without landing: the stash failed, or the view dropped it.</summary>
    public event EventHandler<StashTossFlight>? Aborted;

    /// <summary>The balls in the air now.</summary>
    public int AirborneCount => airborneCount;

    public StashTossFlight Begin(StashTossRequest request)
    {
        var flight = new StashTossFlight(this, request);
        Raise(Started, flight);
        return flight;
    }

    internal void ReportFault(Exception fault)
    {
        faults.Report(fault);
    }

    /// <summary>Calls every handler on its own, so a fault of one is reported and stops neither the stash nor the other handlers.</summary>
    internal void Raise(EventHandler<StashTossFlight>? handlers, StashTossFlight flight)
    {
        if (handlers is null)
        {
            return;
        }

        foreach (Delegate handler in handlers.GetInvocationList())
        {
            try
            {
                ((EventHandler<StashTossFlight>)handler)(this, flight);
            }
            catch (Exception fault) when (!StashTossFaults.IsCritical(fault))
            {
                ReportFault(fault);
            }
        }
    }

    internal void RaiseTookOff(StashTossFlight flight)
    {
        airborneCount++;
        Raise(TookOff, flight);
    }

    internal void RaiseLeft(StashTossFlight flight, bool landed)
    {
        airborneCount--;
        Raise(landed ? Landed : Aborted, flight);
    }
}
