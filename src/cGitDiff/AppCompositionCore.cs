using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Status;
using cGitDiff.Core.Staging;
using cGitDiff.Core.Commit;
using cGitDiff.Core.Diff;
using cGitDiff.Core.FileHistory;
using cGitDiff.Core.History;
using cGitDiff.Core.Branch;
using cGitDiff.Core.Tag;
using cGitDiff.Core.Sync;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Stash;
using cGitDiff.Core.Worktree;
using cGitDiff.Core.Undo;
using cGitDiff.Core.Lfs;
using cGitDiff.Core.Bisect;
using cGitDiff.Core.Blame;
using cGitDiff.Core.Compare;
using cGitDiff.Core.Conflict;
using cGitDiff.Core.Rebase;
using cGitDiff.Core.RepoSettings;
using cGitDiff.Core.Patch;
using cGitDiff.Core.Submodule;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff;

/// <summary>Calls every Core registration, so the app never edits this list when a feature grows.</summary>
internal static class AppCompositionCore
{
    public static IServiceCollection AddCoreServices(this IServiceCollection services)
    {
        services.AddGitServices();
        services.AddRepoServices();
        services.AddStatusServices();
        services.AddStagingServices();
        services.AddCommitServices();
        services.AddDiffServices();
        services.AddHistoryServices();
        services.AddBranchServices();
        services.AddTagServices();
        services.AddSyncServices();
        services.AddMergeServices();
        services.AddStashServices();
        services.AddWorktreeServices();
        services.AddUndoServices();
        services.AddLfsServices();
        services.AddBisectServices();

        services.AddBlameServices();
        services.AddFileHistoryServices();
        services.AddCompareServices();
        services.AddConflictServices();
        services.AddRebaseServices();
        services.AddRepoSettingsServices();
        services.AddPatchServices();
        services.AddSubmoduleServices();
        return services;
    }
}
