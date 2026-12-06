using System.IO;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;
using cGitDiff.Core.Lfs;

namespace cGitDiff.Diff;

public sealed partial class DiffViewModel
{
    private CancellationTokenSource? loadSource;
    private CancellationTokenSource? contentSource;
    private string[]? newSideLines;

    /// <summary>True once the lines of the new side are read and split, which is when a document that shows them is built; tests wait for it.</summary>
    internal bool HasNewSideLines => newSideLines is not null;

    /// <summary>Loads the file diff of the location with the current Options and shows it; a newer call or Clear supersedes a load that is still running.</summary>
    public async Task LoadAsync(DiffLocation newLocation, CancellationToken cancellationToken)
    {
        if (diffs is null)
        {
            throw new InvalidOperationException("This view model has no diff service; create it through dependency injection to load diffs.");
        }

        CancelLoad();
        var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        loadSource = linked;
        DiffOptions requested = Options;
        Location = newLocation;
        IsLoading = true;

        try
        {
            DiffFile diff = await diffs.GetFileDiffAsync(newLocation.Repo, newLocation.Target, newLocation.Path, newLocation.OldPath, requested, linked.Token);
            LfsMark = await ReadLfsMarkAsync(newLocation, linked.Token);
            menuCommit = await ResolveMenuCommitAsync(newLocation, linked.Token);
            linked.Token.ThrowIfCancellationRequested();
            ErrorMessage = null;
            ShowLoaded(diff, requested);
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        {
            // A newer load or Clear took over, so there is nothing to show for this one.
            return;
        }
        catch (Exception error) when (error is GitError or IOException or UnauthorizedAccessException)
        {
            ErrorMessage = error.Message;
            Source = null;
            RefreshState();
        }
        finally
        {
            if (ReferenceEquals(loadSource, linked))
            {
                IsLoading = false;
            }
        }
    }

    // A refresh that brings the same diff leaves the shown one alone, so scroll, selection and opened lines survive repository events.
    private void ShowLoaded(DiffFile diff, DiffOptions requested)
    {
        if (Source is { } shown && DiffContentComparison.HaveSameContent(shown, diff))
        {
            // The same diff read with other whitespace options says the same under either, so what may be staged follows the new options.
            if (sourceWhitespace != requested.Whitespace)
            {
                sourceWhitespace = requested.Whitespace;
                RefreshStagingOffer();
            }

            return;
        }

        loadedWhitespace = requested.Whitespace;
        Source = diff;
    }

    /// <summary>Shows nothing and cancels any load in flight.</summary>
    public void Clear()
    {
        CancelLoad();
        IsLoading = false;
        ErrorMessage = null;
        LfsMark = null;
        Location = null;
        Source = null;
        RefreshState();
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task ReloadAsync()
    {
        return Location is { } current ? LoadAsync(current, CancellationToken.None) : Task.CompletedTask;
    }

    private void CancelLoad()
    {
        loadSource?.Cancel();
        loadSource = null;
    }

    private async Task<LfsMark?> ReadLfsMarkAsync(DiffLocation target, CancellationToken cancellationToken)
    {
        if (lfsMarks is null)
        {
            return null;
        }

        IReadOnlyDictionary<string, LfsMark> marks = await lfsMarks.GetMarksAsync(target.Repo, [target.Path], cancellationToken);
        return marks.GetValueOrDefault(target.Path);
    }

    partial void OnLocationChanged(DiffLocation? value)
    {
        OnPropertyChanged(nameof(CanReload));
        OnPropertyChanged(nameof(HasLocation));

        if (value is not null)
        {
            StagingSide = SideOf(value.Target);
        }
    }

    private static DiffStagingSide? SideOf(DiffTarget target)
    {
        return target switch
        {
            DiffTarget.WorkingTreeVsIndex => DiffStagingSide.Unstaged,
            DiffTarget.IndexVsHead => DiffStagingSide.Staged,
            _ => null,
        };
    }

    public bool HasLocation => Location is not null;

    private sealed record ContentLoad(CancellationToken Token);

    private void BeginContentLoad()
    {
        ResetContent();

        if (Location is null || contents is null || Source is null || Source.IsSubmodule)
        {
            return;
        }

        contentSource = new CancellationTokenSource();
        var request = new ContentLoad(contentSource.Token);

        if (State == DiffViewState.Text && Source.Status is not (DiffFileChangeStatus.Deleted or DiffFileChangeStatus.TypeChanged))
        {
            LoadNewSideLinesCommand.Execute(request);
        }
        else if (State == DiffViewState.Image)
        {
            LoadImagesCommand.Execute(request);
        }
    }

    // Lines and images belong to the file that was shown when they were read, so they go the moment another file arrives.
    private void ResetContent()
    {
        contentSource?.Cancel();
        contentSource = null;
        newSideLines = null;
        OldImage = null;
        NewImage = null;
        ImageError = null;
    }

    private IAsyncRelayCommand<ContentLoad>? loadNewSideLinesCommand;

    private IAsyncRelayCommand<ContentLoad> LoadNewSideLinesCommand => loadNewSideLinesCommand ??= new AsyncRelayCommand<ContentLoad>(LoadNewSideLinesAsync, AsyncRelayCommandOptions.AllowConcurrentExecutions);

    private async Task LoadNewSideLinesAsync(ContentLoad? request)
    {
        ArgumentNullException.ThrowIfNull(request);

        try
        {
            await EnsureNewSideLinesAsync(request.Token);
        }
        catch (OperationCanceledException) when (request.Token.IsCancellationRequested)
        {
            // The file changed while its lines were read, so a newer load owns the document.
            return;
        }
    }

    private async Task EnsureNewSideLinesAsync(CancellationToken cancellationToken)
    {
        if (newSideLines is not null || Location is null || Source is null || contents is null)
        {
            return;
        }

        try
        {
            byte[] bytes = await contents.ReadSideAsync(Location.Repo, Location.Target, DiffSide.New, Source.Path, cancellationToken);
            string[] lines = await Task.Run(() => DiffContentLines.Split(bytes), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            newSideLines = lines;
            RefreshWholeFile();
            RebuildDocument();
        }
        catch (Exception error) when (error is GitError or IOException or UnauthorizedAccessException)
        {
            ExpandError = error.Message;
            RefreshBanners();
        }
    }
}
