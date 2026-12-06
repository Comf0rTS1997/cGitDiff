namespace cGitDiff.Picker;

/// <summary>A commit shown on one line in a picker dialog: its short id and subject, and whether it is HEAD.</summary>
public sealed record PickerCommitSummary(string ShortId, string Message, bool IsHead)
{
    public string HeadMark => IsHead ? "(HEAD)" : string.Empty;

    public bool HasHeadMark => IsHead;
}
