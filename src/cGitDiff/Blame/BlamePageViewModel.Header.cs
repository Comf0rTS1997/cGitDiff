using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Blame;
using cGitDiff.Core.FileHistory;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Blame;

/// <summary>The header of the Blame page: the file and revision pickers, the revision pill and the state of a file that is not there.</summary>
public sealed partial class BlamePageViewModel
{
    private const string RevisionBadgeFormat = "{0} · {1}";
    private const string MissingAtFormat = "{0} does not exist at {1}";
    private const string MissingInWorkingCopyText = "{0} does not exist in the working copy";

    private readonly IFileHistoryService fileHistory;

    [ObservableProperty]
    private string pathText = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<string> fileChoices = [];

    [ObservableProperty]
    private string revisionBadgeText = WorkingCopyText;

    [ObservableProperty]
    private bool isAtHead = true;

    [ObservableProperty]
    private bool isPickingRevision;

    [ObservableProperty]
    private bool isFileMissing;

    [ObservableProperty]
    private string addedInSha = string.Empty;

    [ObservableProperty]
    private string addedInSubject = string.Empty;

    public bool HasAddedIn => AddedInSha.Length > 0;

    partial void OnIsAtHeadChanged(bool value)
    {
        BackToHeadCommand.NotifyCanExecuteChanged();
    }

    partial void OnAddedInShaChanged(string value)
    {
        OnPropertyChanged(nameof(HasAddedIn));
    }

    [RelayCommand]
    private void PickRevision()
    {
        IsPickingRevision = true;
    }

    [RelayCommand]
    private void CancelPickRevision()
    {
        RevisionText = Revision ?? WorkingCopyText;
        IsPickingRevision = false;
    }

    [RelayCommand]
    private Task ApplyPathAsync()
    {
        string requested = PathText.Trim();

        if (requested.Length == 0 || string.Equals(requested, Path, StringComparison.Ordinal))
        {
            PathText = Path;
            return Task.CompletedTask;
        }

        return launcher.OpenBlameAsync(requested, Revision, null);
    }

    [RelayCommand(CanExecute = nameof(CanBackToHead))]
    private Task BackToHeadAsync()
    {
        return launcher.OpenBlameAsync(Path, null, null);
    }

    private bool CanBackToHead()
    {
        return !IsAtHead;
    }

    private async Task LoadHeaderAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        RepoRefs all = await refs.GetRefsAsync(repo, cancellationToken);
        List<string> choices = [WorkingCopyText, HeadText];
        choices.AddRange(all.Branches.Select(branch => branch.Name));
        choices.AddRange(all.RemoteBranches.Select(branch => branch.Name));
        choices.AddRange(all.Tags.Select(tag => tag.Name));
        RevisionChoices = choices;

        if (await ShowRevisionBadgeAsync(repo, all, cancellationToken))
        {
            FileChoices = await blame.ListFilesAsync(repo, Revision, cancellationToken);
        }
    }

    // False when the revision does not resolve; the load of the text reports that.
    private async Task<bool> ShowRevisionBadgeAsync(RepoContext repo, RepoRefs all, CancellationToken cancellationToken)
    {
        if (Revision is null)
        {
            IsAtHead = true;
            RevisionBadgeText = WorkingCopyText;
            return true;
        }

        if (await logs.ResolveAsync(repo, Revision, cancellationToken) is not { } resolved)
        {
            IsAtHead = false;
            RevisionBadgeText = Revision;
            return false;
        }

        IsAtHead = resolved == all.Head.Id;
        string? label = IsAtHead ? HeadText : RefNameAt(all, resolved);
        string shortId = resolved.ToShortString(ShortShaLength);
        RevisionBadgeText = label is null ? shortId : string.Format(RevisionBadgeFormat, shortId, label);
        return true;
    }

    private static string? RefNameAt(RepoRefs all, GitObjectId id)
    {
        return all.Branches.FirstOrDefault(branch => branch.Id == id)?.Name
            ?? all.Tags.FirstOrDefault(tag => tag.CommitId == id)?.Name
            ?? all.RemoteBranches.FirstOrDefault(branch => branch.Id == id)?.Name;
    }

    private async Task<BlameText?> ReadTextOrNullAsync(RepoContext repo, CancellationToken token)
    {
        try
        {
            return await blame.ReadTextAsync(repo, Revision, Path, token);
        }
        catch (Exception exception) when (exception is GitError or FileNotFoundException or DirectoryNotFoundException)
        {
            IReadOnlyList<string> files = await blame.ListFilesAsync(repo, Revision, token);

            if (files.Contains(Path, StringComparer.Ordinal))
            {
                throw;
            }

            await ShowMissingFileAsync(repo, token);
            return null;
        }
    }

    private async Task ShowMissingFileAsync(RepoContext repo, CancellationToken token)
    {
        string name = System.IO.Path.GetFileName(Path);
        Error = Revision is null ? string.Format(MissingInWorkingCopyText, name) : string.Format(MissingAtFormat, name, RevisionLabel(Revision));
        IsFileMissing = true;
        FileHistoryEntry? added = await FindAddingCommitAsync(repo, token);

        if (added is not null)
        {
            AddedInSubject = added.Header.Subject;
            AddedInSha = added.Header.Id.ToShortString(ShortShaLength);
        }
    }

    private static string RevisionLabel(string revision)
    {
        return GitObjectId.TryParse(revision, out GitObjectId id) ? id.ToShortString(ShortShaLength) : revision;
    }

    private async Task<FileHistoryEntry?> FindAddingCommitAsync(RepoContext repo, CancellationToken token)
    {
        FileHistoryEntry? oldest = null;

        await foreach (FileHistoryBatch batch in fileHistory.StreamAsync(repo, Path, null, token))
        {
            oldest = batch.Entries.Count > 0 ? batch.Entries[^1] : oldest;
        }

        return oldest;
    }
}
