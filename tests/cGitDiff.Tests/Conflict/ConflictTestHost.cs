using cGitDiff.AppModes;
using cGitDiff.Conflict;
using cGitDiff.Core.Repo;
using cGitDiff.Operations;
using cGitDiff.Settings;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Shell;

namespace cGitDiff.Tests.Conflict;

/// <summary>A Conflict page view model over real git in a temp repository, with fakes for the window services.</summary>
public sealed class ConflictTestHost : IDisposable
{
    private readonly string settingsFolder = TempDirectory.Create("conflict-settings");
    private readonly SettingsHolder settingsHolder;

    public ConflictTestHost()
    {
        Repo = TempRepo.Init();
        settingsHolder = new SettingsHolder(settingsFolder);
        Workspace = new FakeWorkspace();
        Dialogs = new FakeDialogService();
        Toasts = new FakeToastService();
        Navigator = new FakeNavigator();
        Gate = new AppModeGate();
        Runner = new OperationRunner(Workspace, Dialogs, Toasts, new FakeAutostash(), new FakeUiDispatcher());
    }

    public TempRepo Repo { get; }

    public ISettingsStore Settings => settingsHolder.Store;

    public FakeRepoMonitor Monitor { get; } = new();

    public ConflictFakeContinuation Continuation { get; } = new();

    public FakeWorkspace Workspace { get; }

    public FakeDialogService Dialogs { get; }

    public FakeToastService Toasts { get; }

    public FakeNavigator Navigator { get; }

    public AppModeGate Gate { get; }

    public OperationRunner Runner { get; }

    public void Dispose()
    {
        settingsHolder.Dispose();
        TempDirectory.Delete(settingsFolder);
        Repo.Dispose();
    }

    public Task<ConflictViewModel> OpenPageAsync(string? path)
    {
        return OpenPageAsync(path, new cGitDiff.Core.Conflict.ConflictService(GitTestContext.Shared.Clients));
    }

    public async Task<ConflictViewModel> OpenPageAsync(string? path, cGitDiff.Core.Conflict.IConflictService service)
    {
        Workspace.Focus(await GitTestContext.Shared.OpenAsync(Repo.Path));
        var model = new ConflictViewModel(
            Workspace,
            service,
            Runner,
            Dialogs,
            Toasts,
            Navigator,
            Settings,
            Monitor,
            Continuation,
            Gate);
        await model.ActivateAsync(path is null ? null : new ConflictPageRequest(path), CancellationToken.None);
        await model.PendingLoad;
        return model;
    }

    /// <summary>Makes a merge that stops with a conflict in each of the files.</summary>
    public void MergeWithConflicts(params string[] files)
    {
        foreach (string file in files)
        {
            Repo.CommitFile(file, "base\n", $"base {file}");
        }

        Repo.CheckoutNew("side");
        foreach (string file in files)
        {
            Repo.CommitFile(file, "side\n", $"side {file}");
        }

        Repo.Checkout("main");
        foreach (string file in files)
        {
            Repo.CommitFile(file, "main\n", $"main {file}");
        }

        Assert.NotEqual(0, Repo.Merge("side", true).ExitCode);
    }
}
