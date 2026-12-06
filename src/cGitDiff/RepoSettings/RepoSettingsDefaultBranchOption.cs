namespace cGitDiff.RepoSettings;

/// <summary>One entry of the Default branch box: Auto when Value is null, otherwise a branch name as git config stores it.</summary>
public sealed class RepoSettingsDefaultBranchOption
{
    public RepoSettingsDefaultBranchOption(string? value, string label)
    {
        Value = value;
        Label = label;
    }

    public string? Value { get; }

    public string Label { get; }

    public bool IsAuto => Value is null;

    public override string ToString()
    {
        return Label;
    }
}
