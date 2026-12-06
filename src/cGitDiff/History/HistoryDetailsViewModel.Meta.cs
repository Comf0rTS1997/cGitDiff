using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace cGitDiff.History;

public sealed partial class HistoryDetailsViewModel
{
    private const string OneParentLabel = "parent";
    private const string SeveralParentsLabel = "parents";
    private const string NoChangesText = "No file changes";
    private const string MergeNoChangesText = "No file changes (merge took first parent)";

    [ObservableProperty]
    private bool canClearComparison;

    [ObservableProperty]
    private bool canClose = true;

    [ObservableProperty]
    private bool hasTitleBand = true;

    [ObservableProperty]
    private string authorName = string.Empty;

    /// <summary>Raised when the user clears the comparison; the host goes back to the one commit it came from.</summary>
    public event EventHandler? ClearComparisonRequested;

    public string ParentsLabel => Parents.Count > 1 ? SeveralParentsLabel : OneParentLabel;

    public bool IsRootCommit => !IsComparison && ShortSha.Length > 0 && Parents.Count == 0;

    public string EmptyFilesText => !IsComparison && commitIsMerge ? MergeNoChangesText : NoChangesText;

    [RelayCommand]
    private async Task OpenInCompareAsync()
    {
        if (IsComparison)
        {
            await compare.OpenCommitsAsync(ComparisonFrom, ComparisonTo);
        }
    }

    [RelayCommand]
    private void ClearComparison()
    {
        ClearComparisonRequested?.Invoke(this, EventArgs.Empty);
    }
}
