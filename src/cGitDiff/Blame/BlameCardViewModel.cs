using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Blame;
using cGitDiff.History;

namespace cGitDiff.Blame;

/// <summary>What the hover card of a blame block shows and does; the page view model supplies the actions.</summary>
public sealed partial class BlameCardViewModel : ObservableObject
{
    private const int ShortShaLength = 7;
    private const string ShaDateFormat = "{0} · {1}";
    private const string NotCommittedText = "Not committed yet";
    private const string AddedHereReason = "The file was added in this commit.";
    private const string NotCommittedReason = "These lines are only in your working copy.";

    private readonly BlameChunk chunk;
    private readonly BlameCardActions actions;

    [ObservableProperty]
    private string body = string.Empty;

    public BlameCardViewModel(BlameChunk chunk, DateTimeOffset now, BlameCardActions actions)
    {
        this.chunk = chunk;
        this.actions = actions;
        BlameCommit commit = chunk.Commit;
        AuthorName = commit.IsUncommitted ? NotCommittedText : commit.AuthorName;
        Summary = commit.IsUncommitted ? string.Empty : commit.Summary;
        ShortSha = commit.IsUncommitted ? string.Empty : commit.Id.ToShortString(ShortShaLength);
        AgeText = commit.IsUncommitted ? string.Empty : HistoryTimeText.Age(commit.AuthorTime, now);
        ShaDateText = commit.IsUncommitted ? string.Empty : string.Format(ShaDateFormat, ShortSha, HistoryTimeText.Exact(commit.AuthorTime));
        PathText = chunk.FilePath;
    }

    public BlameChunk Chunk => chunk;

    public string AuthorName { get; }

    public string Summary { get; }

    public string ShortSha { get; }

    public string AgeText { get; }

    public string ShaDateText { get; }

    public string PathText { get; }

    public bool IsUncommitted => chunk.Commit.IsUncommitted;

    public bool HasBody => Body.Length > 0;

    public bool CanBlameBefore => chunk.HasPrevious;

    public string? BlameBeforeToolTip => chunk.HasPrevious ? "Blame this file as it was before this change" : IsUncommitted ? NotCommittedReason : AddedHereReason;

    partial void OnBodyChanged(string value)
    {
        OnPropertyChanged(nameof(HasBody));
    }

    [RelayCommand(CanExecute = nameof(CanOpenCommit))]
    private Task OpenCommitAsync()
    {
        return actions.OpenCommit(chunk);
    }

    [RelayCommand(CanExecute = nameof(CanBlameBefore))]
    private Task BlameBeforeAsync()
    {
        return actions.BlameBefore(chunk);
    }

    [RelayCommand(CanExecute = nameof(CanOpenCommit))]
    private Task ShowDiffAsync()
    {
        return actions.ShowDiff(chunk);
    }

    [RelayCommand]
    private void Close()
    {
        actions.Close();
    }

    [RelayCommand(CanExecute = nameof(CanOpenCommit))]
    private void CopySha()
    {
        actions.CopySha(chunk);
    }

    private bool CanOpenCommit()
    {
        return !IsUncommitted;
    }
}

/// <summary>What the buttons of a blame hover card do.</summary>
public sealed record BlameCardActions(Func<BlameChunk, Task> OpenCommit, Func<BlameChunk, Task> BlameBefore, Func<BlameChunk, Task> ShowDiff, Action<BlameChunk> CopySha, Action Close);
