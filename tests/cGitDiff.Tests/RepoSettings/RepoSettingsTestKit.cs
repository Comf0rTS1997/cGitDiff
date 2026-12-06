using cGitDiff.Core.Branch;
using cGitDiff.Core.Repo;
using cGitDiff.Core.RepoSettings;
using cGitDiff.AppModes;
using cGitDiff.Operations;
using cGitDiff.RepoSettings;
using cGitDiff.Safety;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Pickers;

namespace cGitDiff.Tests.RepoSettings;

/// <summary>One window's worth of fakes around the real Core services, so the actions run real git against a temp repository.</summary>
public sealed class RepoSettingsTestKit : IDisposable
{
    private readonly string folder = TempDirectory.Create("repokit");
    private readonly SettingsHolder settings;

    public RepoSettingsTestKit()
    {
        GitTestContext context = GitTestContext.Shared;
        settings = new SettingsHolder(folder);
        Context = context;
        Refs = new RepoRefService(context.Clients);
        Branches = new BranchService(context.Clients);
        Remotes = new RepoSettingsRemoteService(context.Clients, Refs);
        Config = new RepoSettingsConfigService(context.Clients);
        DefaultBranch = new RepoDefaultBranchService(context.Clients);
        Runner = new OperationRunner(Workspace, Dialogs, Toasts, new FakeAutostash(), new FakeUiDispatcher());
        Safety = new SafetyGuard(settings.Store, Dialogs);
        RemoteActions = new RepoSettingsRemoteActions(Workspace, Remotes, Runner, Dialogs, Toasts);
    }

    public GitTestContext Context { get; }

    public FakeWorkspace Workspace { get; } = new();

    public AppModeGate Gate { get; } = new();

    public PickerDialogs Dialogs { get; } = new();

    public FakeToastService Toasts { get; } = new();

    public IRepoRefService Refs { get; }

    public IBranchService Branches { get; }

    public IRepoSettingsRemoteService Remotes { get; }

    public IRepoSettingsConfigService Config { get; }

    public IRepoDefaultBranchService DefaultBranch { get; }

    public OperationRunner Runner { get; }

    public SafetyGuard Safety { get; }

    public RepoSettingsRemoteActions RemoteActions { get; }

    public SettingsHolder Settings => settings;

    /// <summary>Locates the repository and focuses the workspace on it.</summary>
    public async Task<RepoContext> OpenAsync(TempRepo repo)
    {
        RepoContext context = await Context.OpenAsync(repo.Path);
        Workspace.Focus(context);
        return context;
    }

    public void Dispose()
    {
        settings.Dispose();
        TempDirectory.Delete(folder);
    }
}
