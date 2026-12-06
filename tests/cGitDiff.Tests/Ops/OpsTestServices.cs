using cGitDiff.Core.Branch;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;
using cGitDiff.Core.Sync;
using cGitDiff.Core.Tag;
using cGitDiff.Core.Undo;
using cGitDiff.Core.Worktree;

namespace cGitDiff.Tests.Ops;

/// <summary>The operation services wired over the isolated test git, the way the real container wires them.</summary>
public sealed class OpsTestServices
{
    public OpsTestServices(GitTestContext context)
    {
        Context = context;
        States = new RepoStateReader();
        Probe = new MergeProbe(context.Clients, States);
        Runner = new MergeOperationRunner(context.Clients, Probe);
        Branches = new BranchService(context.Clients);
        Tags = new TagService(context.Clients);
        Stashes = new StashService(context.Clients, Runner);
        Autostash = new StashAutostashService(Stashes, States);
        Merges = new MergeService(context.Clients, Runner, Autostash);
        Sync = new SyncService(context.Clients, Runner);
        Worktrees = new WorktreeService(context.Clients);
        Undo = new UndoService(context.Clients, States, context.Log);
    }

    public GitTestContext Context { get; }

    public RepoStateReader States { get; }

    public MergeProbe Probe { get; }

    public MergeOperationRunner Runner { get; }

    public BranchService Branches { get; }

    public TagService Tags { get; }

    public MergeService Merges { get; }

    public SyncService Sync { get; }

    public StashService Stashes { get; }

    public StashAutostashService Autostash { get; }

    public WorktreeService Worktrees { get; }

    public UndoService Undo { get; }

    public static OpsTestServices Create()
    {
        return new OpsTestServices(GitTestContext.Shared);
    }

    public Task<RepoContext> OpenAsync(TempRepo repo)
    {
        return Context.OpenAsync(repo.Path);
    }

    public Task<RepoContext> OpenAsync(string path)
    {
        return Context.OpenAsync(path);
    }
}
