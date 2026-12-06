namespace cGitDiff.Stash;

[Flags]
internal enum StashTossWaitStep
{
    None = 0,
    CoverShown = 1,
    Tossed = 2,
    CoverGone = 4,
}

internal enum StashTossWaitPhase
{
    Waiting,
    Covered,
    Uncovering,
    Done,
}

/// <summary>Decides what one stash shows before its toss: nothing at first, a cover once git takes a while, and the toss only after the stash worked.</summary>
internal sealed class StashTossWait
{
    private readonly bool canCover;
    private readonly bool fades;
    private StashTossWaitPhase phase = StashTossWaitPhase.Waiting;
    private double waited;
    private double covered;
    private double uncovered;
    private double opacityAtEnd;

    /// <summary>A stash with rows on screen may get a cover; without fades the cover shows and goes at once.</summary>
    public StashTossWait(bool canCover, bool fades)
    {
        this.canCover = canCover;
        this.fades = fades;
    }

    public StashTossWaitPhase Phase => phase;

    public bool IsDone => phase == StashTossWaitPhase.Done;

    public double CoverOpacity { get; private set; }

    /// <summary>Moves the clock on and reads the outcome of the stash, which the wait follows but never changes.</summary>
    public StashTossWaitStep Advance(double seconds, StashTossOutcome outcome)
    {
        double step = Math.Max(seconds, 0);

        return phase switch
        {
            StashTossWaitPhase.Waiting => Wait(step, outcome),
            StashTossWaitPhase.Covered => Cover(step, outcome),
            StashTossWaitPhase.Uncovering => Uncover(step),
            _ => StashTossWaitStep.None,
        };
    }

    private static StashTossWaitStep TossIf(StashTossOutcome outcome)
    {
        return outcome == StashTossOutcome.Succeeded ? StashTossWaitStep.Tossed : StashTossWaitStep.None;
    }

    private StashTossWaitStep Wait(double seconds, StashTossOutcome outcome)
    {
        if (outcome != StashTossOutcome.Pending)
        {
            phase = StashTossWaitPhase.Done;
            return TossIf(outcome);
        }

        waited += seconds;

        if (!canCover || waited < StashTossMotion.CoverDelaySeconds)
        {
            return StashTossWaitStep.None;
        }

        phase = StashTossWaitPhase.Covered;
        CoverOpacity = fades ? 0 : 1;
        return StashTossWaitStep.CoverShown;
    }

    private StashTossWaitStep Cover(double seconds, StashTossOutcome outcome)
    {
        if (outcome == StashTossOutcome.Pending)
        {
            covered += seconds;
            CoverOpacity = fades ? StashTossMotion.FadeEase.Ease(Math.Clamp(covered / StashTossMotion.CoverFadeInSeconds, 0, 1)) : 1;
            return StashTossWaitStep.None;
        }

        if (!fades)
        {
            phase = StashTossWaitPhase.Done;
            CoverOpacity = 0;
            return TossIf(outcome) | StashTossWaitStep.CoverGone;
        }

        phase = StashTossWaitPhase.Uncovering;
        opacityAtEnd = CoverOpacity;
        return TossIf(outcome) | Uncover(seconds);
    }

    private StashTossWaitStep Uncover(double seconds)
    {
        uncovered += seconds;
        double amount = Math.Clamp(uncovered / StashTossMotion.CoverFadeOutSeconds, 0, 1);
        CoverOpacity = opacityAtEnd * (1 - StashTossMotion.FadeEase.Ease(amount));

        if (amount < 1)
        {
            return StashTossWaitStep.None;
        }

        phase = StashTossWaitPhase.Done;
        CoverOpacity = 0;
        return StashTossWaitStep.CoverGone;
    }
}
