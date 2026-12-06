namespace cGitDiff.Core.Stash;

/// <summary>How an autostash run ended when nothing went wrong; the stash is only left in the list in the last case.</summary>
public enum StashAutostashOutcome
{
    NothingToStash,
    Restored,
    KeptForUnfinishedOperation,
}
