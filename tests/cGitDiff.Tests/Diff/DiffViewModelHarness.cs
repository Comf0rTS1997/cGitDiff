using cGitDiff.Core.Diff;
using cGitDiff.Core.Repo;
using cGitDiff.Diff;
using cGitDiff.Menus;
using cGitDiff.Settings;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Diff;

/// <summary>A DiffViewModel on fakes of every service it uses, and a real settings file in a temp folder.</summary>
internal sealed class DiffViewModelHarness : IDisposable
{
    private readonly string folder = TempDirectory.Create("diffvm");
    private const int ContentWaitRounds = 500;
    private const int ContentWaitMilliseconds = 20;

    private readonly SettingsHolder holder;

    public DiffViewModelHarness()
        : this(null)
    {
    }

    public DiffViewModelHarness(TempRepo? realRepo)
        : this(realRepo, [])
    {
    }

    /// <summary>Uses the real diff service and content reader on the real git when a repository is given, and the given file menu contributors.</summary>
    public DiffViewModelHarness(TempRepo? realRepo, IReadOnlyList<IMenuFileContributor> contributors)
    {
        holder = new SettingsHolder(folder);
        Repo = realRepo is null ? FakeWorkspace.MakeRepo("diff-vm-test") : TestAsync.Run(GitTestContext.Shared.OpenAsync(realRepo.Path));
        Active = new DiffActiveView();
        var actions = new DiffFileActions(Clipboard, Dialogs, Launcher, Operations, new DiffExternalTool(GitTestContext.Shared.Clients), holder.Store);
        IDiffService diffs = realRepo is null ? Diffs : DiffTestKit.CreateService();
        IDiffContentReader contents = realRepo is null ? Contents : DiffTestKit.CreateContentReader();
        ViewModel = new DiffViewModel(diffs, contents, Marks, holder.Store, Safety, actions, Active, contributors);
        ViewModel.StagingRequested += (_, request) => Requests.Add(request);
    }

    public string Folder => folder;

    public DiffViewModel ViewModel { get; }

    public RepoContext Repo { get; }

    public FakeDiffService Diffs { get; } = new() { Response = DiffSamples.TwoHunks() };

    public FakeContentReader Contents { get; } = new();

    public FakeLfsMarks Marks { get; } = new();

    public RecordingSafetyGuard Safety { get; } = new();

    public FakeClipboard Clipboard { get; } = new();

    public FakeFileDialogs Dialogs { get; } = new();

    public FakeLauncher Launcher { get; } = new();

    public FakeOperations Operations { get; } = new();

    public DiffActiveView Active { get; }

    public SettingsStore Settings => holder.Store;

    public List<DiffStagingRequest> Requests { get; } = [];

    public DiffLocation Unstaged => new(Repo, new DiffTarget.WorkingTreeVsIndex(), DiffSamples.Path, null);

    public DiffLocation Staged => new(Repo, new DiffTarget.IndexVsHead(), DiffSamples.Path, null);

    /// <summary>Loads the sample through the fake service with the new side available for expanding.</summary>
    public async Task LoadAsync(DiffLocation location)
    {
        Contents.Sides[DiffSide.New] = DiffSamples.NewSideContent();
        await ViewModel.LoadAsync(location, CancellationToken.None);
    }

    /// <summary>Loads with the new side the test set, whole or collapsed as asked, and waits until the document that shows that side is built.</summary>
    public async Task LoadShowingAsync(DiffLocation location, bool isWholeFile)
    {
        DiffViewMode mode = ViewModel.Mode;
        Settings.Update<DiffSettings>(current => current with { CollapseUnchanged = !isWholeFile, Mode = mode });
        ViewModel.AttachToSettings();
        await ViewModel.LoadAsync(location, CancellationToken.None);

        for (int round = 0; round < ContentWaitRounds && !IsContentShown(isWholeFile); round++)
        {
            await Task.Delay(ContentWaitMilliseconds);
        }

        Assert.True(IsContentShown(isWholeFile), "The document of the new side was not built in time.");
    }

    // The whole file leaves no collapsed row, and the collapsed view has some once the file is read, so the regions after the last hunk are known.
    private bool IsContentShown(bool isWholeFile)
    {
        bool hasCollapsedRow = ViewModel.Document?.Primary.Rows.Any(row => row.Kind == DiffRowKind.Gap) == true;
        return ViewModel.Document is not null && ViewModel.HasNewSideLines && (isWholeFile ? !hasCollapsedRow : hasCollapsedRow);
    }

    public void Dispose()
    {
        holder.Dispose();
        TempDirectory.Delete(folder);
    }
}
