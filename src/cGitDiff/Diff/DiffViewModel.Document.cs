using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;

namespace cGitDiff.Diff;

public sealed partial class DiffViewModel
{
    private const int OffThreadLines = 20_000;

    private DiffExpansion expansion = DiffExpansion.Empty;
    private int documentVersion;
    private bool loadAnyway;
    private IReadOnlyList<string> banners = [];
    private int addedCount;
    private int removedCount;
    private DiffWhitespaceMode? loadedWhitespace;
    private DiffWhitespaceMode sourceWhitespace = DiffWhitespaceMode.Show;
    private GitObjectId? menuCommit;

    public string? ExpandError { get; private set; }

    public IReadOnlyList<string> Banners => banners;

    public bool HasBanners => banners.Count > 0;

    public int AddedCount => addedCount;

    public int RemovedCount => removedCount;

    public bool IsTextState => State == DiffViewState.Text;

    public bool IsImageState => State == DiffViewState.Image;

    public bool IsMessageState => State is not (DiffViewState.Text or DiffViewState.Image);

    public bool ShowLoadDiff => State == DiffViewState.Gated;

    public string MessageTitle => MessageOf(State).Title;

    public string MessageDetail => MessageOf(State).Detail;

    partial void OnSourceChanged(DiffFile? value)
    {
        Selection = DiffSelection.Empty;
        loadAnyway = false;
        ExpandError = null;
        sourceWhitespace = loadedWhitespace ?? Options.Whitespace;
        loadedWhitespace = null;
        ResetContent();
        RefreshWholeFile();
        CountChangedLines(value);
        RefreshState();
        BeginContentLoad();
    }

    partial void OnStagingSideChanged(DiffStagingSide? value)
    {
        RefreshStagingOffer();
    }

    partial void OnIsStagingModeChanged(bool value)
    {
        RefreshStagingOffer();
    }

    partial void OnIsReadOnlyChanged(bool value)
    {
        RefreshStagingOffer();
    }

    partial void OnDisplaySettingsChanged(DiffSettings? oldValue, DiffSettings newValue)
    {
        if (oldValue?.LargeThresholdLines == newValue.LargeThresholdLines || ResolveState() == State)
        {
            return;
        }

        RefreshState();
        BeginContentLoad();
    }

    // Whether staging is on decides the buttons, the banner and what the panes let the user select.
    private void RefreshStagingOffer()
    {
        RebuildDocument();
        RefreshBanners();
        OnPropertyChanged(nameof(CanStageSource));
        OnPropertyChanged(nameof(CanStageFromSource));
        OnPropertyChanged(nameof(CanStageSelection));
        OnPropertyChanged(nameof(CanDiscardSelection));
        OnPropertyChanged(nameof(CanUnstageSelection));
    }

    private void CountChangedLines(DiffFile? file)
    {
        addedCount = 0;
        removedCount = 0;

        foreach (DiffLine line in file?.Hunks.SelectMany(hunk => hunk.Lines) ?? [])
        {
            if (line.Kind == DiffLineKind.Added)
            {
                addedCount++;
            }
            else if (line.Kind == DiffLineKind.Removed)
            {
                removedCount++;
            }
        }
    }

    private int ChangedLines(DiffFile file)
    {
        return addedCount + removedCount;
    }

    private void RefreshState()
    {
        State = ResolveState();
        RebuildDocument();
        RefreshBanners();
        NotifyStateDerived();
    }

    private DiffViewState ResolveState()
    {
        DiffFile? file = Source;

        if (ErrorMessage is not null)
        {
            return DiffViewState.Failed;
        }

        if (file is null)
        {
            return DiffViewState.Empty;
        }

        if (file.IsLfsContentMissing)
        {
            return DiffViewState.LfsMissing;
        }

        if (file.IsBinary)
        {
            return DiffImageKinds.IsImage(file.Path) && Location is not null && !IsTooLargeToDraw(file) ? DiffViewState.Image : DiffViewState.Binary;
        }

        if (file.Hunks.Length == 0)
        {
            return DiffViewState.NoChanges;
        }

        return !loadAnyway && ChangedLines(file) > DisplaySettings.LargeThresholdLines ? DiffViewState.Gated : DiffViewState.Text;
    }

    [RelayCommand]
    private void LoadDiffAnyway()
    {
        loadAnyway = true;
        RefreshState();
        BeginContentLoad();
    }

    private void RebuildDocument()
    {
        int version = ++documentVersion;

        if (State != DiffViewState.Text || Source is null)
        {
            Document = null;
            return;
        }

        var inputs = new DiffDocumentInputs(
            Source,
            Mode,
            expansion,
            newSideLines,
            newSideLines?.Length,
            Location is not null && contents is not null,
            BuildRowActions());

        if (IsBigDocument(inputs))
        {
            BuildBigDocumentCommand.Execute(new BigDocumentBuild(inputs, version));
            return;
        }

        Document = DiffDocumentBuilder.Build(inputs);
    }

    // Every line of the file is a row of a whole-file document, so a long one is laid out and given its editor text away from the UI thread.
    private static bool IsBigDocument(DiffDocumentInputs inputs)
    {
        return ReferenceEquals(inputs.Expansion, DiffExpansion.WholeFile) && inputs.NewSideLines is { Length: > OffThreadLines };
    }

    private sealed record BigDocumentBuild(DiffDocumentInputs Inputs, int Version);

    private IAsyncRelayCommand<BigDocumentBuild>? buildBigDocumentCommand;

    private IAsyncRelayCommand<BigDocumentBuild> BuildBigDocumentCommand => buildBigDocumentCommand ??= new AsyncRelayCommand<BigDocumentBuild>(BuildBigDocumentAsync, AsyncRelayCommandOptions.AllowConcurrentExecutions);

    // The document that was shown stays until the new one is ready, and a build that something newer has overtaken is dropped.
    private async Task BuildBigDocumentAsync(BigDocumentBuild? request)
    {
        ArgumentNullException.ThrowIfNull(request);
        DiffDocumentModel built = await Task.Run(() => BuildAndPrepare(request.Inputs));

        if (request.Version == documentVersion)
        {
            Document = built;
        }
    }

    private static DiffDocumentModel BuildAndPrepare(DiffDocumentInputs inputs)
    {
        DiffDocumentModel model = DiffDocumentBuilder.Build(inputs);
        model.Primary.PrepareDocument();
        model.Secondary?.PrepareDocument();
        return model;
    }

    private DiffRowActions BuildRowActions()
    {
        bool canStage = CanStageSource;
        return new DiffRowActions(
            CanStageFromSource && StagingSide == DiffStagingSide.Unstaged,
            canStage && StagingSide == DiffStagingSide.Staged,
            canStage && StagingSide == DiffStagingSide.Unstaged,
            StageHunkCommand,
            UnstageHunkCommand,
            DiscardHunkCommand,
            ExpandCommand);
    }

    /// <summary>True when hunk and line buttons may show: staging mode, a known side, and plain text that git can patch back, which excludes LFS content, submodules and type changes.</summary>
    public bool CanStageSource => IsStagingMode && !IsReadOnly && StagingSide is not null
        && Source is { IsBinary: false, HasInvalidEncoding: false, IsLfsPointer: false, IsSubmodule: false, Status: not DiffFileChangeStatus.TypeChanged };

    /// <summary>False while whitespace is ignored: that diff prints context from the new side, which `git apply --cached` rejects, so Stage must come from a diff that shows whitespace.</summary>
    public bool CanStageFromSource => CanStageSource && sourceWhitespace == DiffWhitespaceMode.Show;

    [RelayCommand]
    private async Task ExpandAsync(DiffExpandRequest request)
    {
        DiffFile? file = Source;

        if (file is null || Location is null || file.IsSubmodule)
        {
            return;
        }

        CancellationToken token = contentSource?.Token ?? CancellationToken.None;

        try
        {
            await EnsureNewSideLinesAsync(token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The file was switched or cleared while its lines were read, so the click no longer applies.
            return;
        }

        DiffGap[] gaps = DiffGapGeometry.Compute(file.Hunks, newSideLines?.Length);

        if (!ReferenceEquals(Source, file) || request.GapIndex >= gaps.Length || !gaps[request.GapIndex].IsKnown)
        {
            return;
        }

        expansion = expansion.Expand(request.GapIndex, request.Direction, gaps[request.GapIndex].Count);
        RebuildDocument();
    }

    private void RefreshBanners()
    {
        DiffFile? file = Source;
        var list = new List<string>();

        if (file is not null && State is not (DiffViewState.Failed or DiffViewState.Empty))
        {
            AddFileBanners(file, list);
        }

        if (IsStagingMode && !IsReadOnly && StagingSide == DiffStagingSide.Unstaged && sourceWhitespace != DiffWhitespaceMode.Show && Source is { Hunks.Length: > 0 })
        {
            list.Add("Stage is off while whitespace is ignored. Show whitespace changes to stage hunks or lines.");
        }

        if (ExpandError is not null)
        {
            list.Add($"The unchanged lines could not be read: {ExpandError}");
        }

        banners = list;
        OnPropertyChanged(nameof(Banners));
        OnPropertyChanged(nameof(HasBanners));
    }

    private static void AddFileBanners(DiffFile file, List<string> list)
    {
        if (file.IsEolOnly)
        {
            list.Add("Only the line endings changed in this file.");
        }

        if (file.IsEncodingOnly)
        {
            list.Add("Only the encoding mark (BOM) changed in this file.");
        }

        if (file.IsModeChanged && file.Hunks.Length > 0)
        {
            list.Add($"File mode changed: {file.OldMode} → {file.NewMode}.");
        }

        if (file.IsLfsPointer && !file.IsLfsContentMissing)
        {
            list.Add("Git LFS file: this shows the real content, not the pointer.");
        }

        if (file.HasInvalidEncoding)
        {
            list.Add("Some bytes are not valid UTF-8 and show as �. Staging by hunk or line is off for this file.");
        }
    }

    private void NotifyStateDerived()
    {
        OnPropertyChanged(nameof(IsTextState));
        OnPropertyChanged(nameof(IsImageState));
        OnPropertyChanged(nameof(IsMessageState));
        OnPropertyChanged(nameof(ShowLoadDiff));
        OnPropertyChanged(nameof(MessageTitle));
        OnPropertyChanged(nameof(MessageDetail));
        OnPropertyChanged(nameof(MessageSymbol));
        OnPropertyChanged(nameof(AddedCount));
        OnPropertyChanged(nameof(RemovedCount));
        OnPropertyChanged(nameof(CanStageSource));
        OnPropertyChanged(nameof(CanStageFromSource));
        OnPropertyChanged(nameof(HasFile));
        OnPropertyChanged(nameof(IsBinaryFile));
        OnPropertyChanged(nameof(ShowLineCounts));
        OnPropertyChanged(nameof(StatusLetter));
        OnPropertyChanged(nameof(StatusKind));
        OnPropertyChanged(nameof(PathDirectory));
        OnPropertyChanged(nameof(PathName));
        OnPropertyChanged(nameof(PathStem));
        OnPropertyChanged(nameof(PathExtension));
        OnPropertyChanged(nameof(RenamedFromText));
        OnPropertyChanged(nameof(IsLfsFile));
        OnPropertyChanged(nameof(PathToolTip));
    }

    partial void OnStateChanged(DiffViewState value)
    {
        NotifyStateDerived();
    }

    partial void OnErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(MessageDetail));
    }
}
