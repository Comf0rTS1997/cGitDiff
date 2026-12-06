namespace cGitDiff.Picker;

/// <summary>The groups and orders of the branch and remote ref menu, so contributors from other features land in the right place.</summary>
public static class PickerRefMenuGroups
{
    public const string Switch = "ref.switch";
    public const string Integrate = "ref.integrate";
    public const string Share = "ref.share";
    public const string Remove = "ref.remove";

    public const int CheckoutOrder = 10;
    public const int NewBranchOrder = 20;
    public const int NewWorktreeOrder = 30;
    public const int MergeOrder = 40;
    public const int RebaseOrder = 50;
    public const int CompareWithCurrentOrder = 55;
    public const int ComparePickOrder = 56;
    public const int PushOrder = 60;
    public const int RenameOrder = 70;
    public const int ShowInHistoryOrder = 80;
    public const int DeleteOrder = 90;
}
