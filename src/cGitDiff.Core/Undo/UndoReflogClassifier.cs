using System.Text.RegularExpressions;

namespace cGitDiff.Core.Undo;

/// <summary>Maps a HEAD reflog subject to the operation it records; unknown or unsafe subjects map to null so no plan is made.</summary>
internal static partial class UndoReflogClassifier
{
    public const string SoftSwitch = "--soft";
    public const string KeepSwitch = "--keep";
    public const string MixedSwitch = "--mixed";
    public const string ResetSubjectPrefix = "reset: moving to";

    private const string FinishMarker = "(finish)";
    private const string RebasePrefix = "rebase";
    private const string PullPrefix = "pull";
    private const string AmendPrefix = "commit (amend):";
    private const string MergeCommitPrefix = "commit (merge):";
    private const string CommitPrefix = "commit:";
    private const string CherryPickPrefix = "cherry-pick:";
    private const string RevertPrefix = "revert:";

    public static UndoClassification? Classify(string subject)
    {
        if (IsRebaseFinish(subject))
        {
            return new UndoClassification(UndoKind.Rebase, KeepSwitch);
        }

        if (subject.StartsWith(AmendPrefix, StringComparison.Ordinal))
        {
            return new UndoClassification(UndoKind.Amend, SoftSwitch);
        }

        if (subject.StartsWith(CommitPrefix, StringComparison.Ordinal))
        {
            return new UndoClassification(UndoKind.Commit, SoftSwitch);
        }

        if (subject.StartsWith(CherryPickPrefix, StringComparison.Ordinal) || subject.StartsWith(RevertPrefix, StringComparison.Ordinal))
        {
            return new UndoClassification(UndoKind.Commit, KeepSwitch);
        }

        if (subject.StartsWith(MergeCommitPrefix, StringComparison.Ordinal) || MergeOrPull().IsMatch(subject))
        {
            return new UndoClassification(UndoKind.Merge, KeepSwitch);
        }

        return subject.StartsWith(ResetSubjectPrefix, StringComparison.Ordinal) ? new UndoClassification(UndoKind.Reset, null) : null;
    }

    public static bool IsRebaseFinish(string subject)
    {
        return subject.Contains(FinishMarker, StringComparison.Ordinal)
            && (subject.StartsWith(RebasePrefix, StringComparison.Ordinal) || subject.StartsWith(PullPrefix, StringComparison.Ordinal));
    }

    [GeneratedRegex(@"^(?:merge [^:]+|pull[^(:]*): ", RegexOptions.CultureInvariant)]
    private static partial Regex MergeOrPull();
}
