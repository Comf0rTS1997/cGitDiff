namespace cGitDiff.Picker;

/// <summary>The group and orders under which the picker features add their items to the commit menu.</summary>
public static class PickerCommitMenuGroups
{
    public const string Create = "commit.create";

    public const int CreateBranchOrder = 100;
    public const int CreateWorktreeOrder = 101;
}
