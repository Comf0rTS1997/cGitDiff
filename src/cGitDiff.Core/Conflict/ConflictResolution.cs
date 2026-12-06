namespace cGitDiff.Core.Conflict;

/// <summary>How one conflict chunk is resolved; Unresolved keeps the markers.</summary>
public enum ConflictResolution
{
    Unresolved,
    Ours,
    Theirs,
    OursThenTheirs,
    TheirsThenOurs,
}
