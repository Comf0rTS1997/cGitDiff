namespace cGitDiff.Core.Patch;

/// <summary>How an apply ended; CanAbort is true when git am stopped and left a session to abort.</summary>
public sealed record PatchApplyResult(bool Succeeded, string? Message, bool CanAbort)
{
    public static PatchApplyResult Success()
    {
        return new PatchApplyResult(true, null, false);
    }
}
