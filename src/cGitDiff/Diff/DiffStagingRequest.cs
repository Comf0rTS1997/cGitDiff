namespace cGitDiff.Diff;

/// <summary>What the user asked to do with a hunk or some lines.</summary>
public enum DiffStagingAction
{
    Stage,
    Unstage,
    Discard,
}

/// <summary>Whether the request covers a whole hunk or the selected lines of one.</summary>
public enum DiffStagingScope
{
    Hunk,
    Lines,
}

/// <summary>Where the host applies the patch.</summary>
public enum DiffStagingTarget
{
    Index,
    WorkingTree,
}

/// <summary>A ready-to-apply patch for a hunk or line action; the diff view builds it, so hosts only pass it to the staging service.</summary>
public sealed record DiffStagingRequest(
    DiffStagingAction Action,
    DiffStagingScope Scope,
    string Path,
    string Patch,
    bool ApplyReverse,
    DiffStagingTarget Target);