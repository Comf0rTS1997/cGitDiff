namespace cGitDiff.Core.Patch;

/// <summary>What a patch would do: the files it touches, how many patches the file holds, whether they apply, and why not when they do not.</summary>
public sealed record PatchCheckResult(IReadOnlyList<PatchFileChange> Files, int PatchCount, bool CanApply, string? Problem)
{
    public static PatchCheckResult Unreadable(string problem)
    {
        return new PatchCheckResult([], 0, false, problem);
    }
}
