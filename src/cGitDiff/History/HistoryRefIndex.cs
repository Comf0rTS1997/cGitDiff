using System.IO;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.History;

/// <summary>Maps commit ids to the ref pills drawn before them; built from one refs read, apart from the commit store.</summary>
public sealed class HistoryRefIndex
{
    private const string FolderSeparator = " · ";
    private const string DetachedName = "HEAD";

    private static readonly IReadOnlyList<HistoryRefPill> NoPills = [];

    private readonly Dictionary<GitObjectId, List<HistoryRefPill>> pillsById;
    private readonly HashSet<GitObjectId> tips;

    private HistoryRefIndex(Dictionary<GitObjectId, List<HistoryRefPill>> pillsById, HashSet<GitObjectId> tips, RepoRefs refs)
    {
        this.pillsById = pillsById;
        this.tips = tips;
        Refs = refs;
    }

    public static HistoryRefIndex Empty { get; } = new([], [], new RepoRefs([], [], [], new RepoHeadInfo(null, GitObjectId.Empty), null));

    public RepoRefs Refs { get; }

    public GitObjectId HeadId => Refs.Head.Id;

    public string? HeadBranch => Refs.Head.BranchName;

    /// <summary>The names of the remotes that have at least one branch here.</summary>
    public IReadOnlyList<string> RemoteNames => Refs.RemoteBranches.Select(branch => branch.Remote).Distinct(StringComparer.Ordinal).ToList();

    public IReadOnlyCollection<GitObjectId> Tips => tips;

    public IReadOnlyList<HistoryRefPill> PillsOf(GitObjectId id)
    {
        return pillsById.TryGetValue(id, out List<HistoryRefPill>? pills) ? pills : NoPills;
    }

    public bool IsTip(GitObjectId id)
    {
        return tips.Contains(id);
    }

    public static HistoryRefIndex Build(RepoRefs refs, IReadOnlyList<RepoWorktreeInfo> worktrees, RepoContext repo)
    {
        var pills = new Dictionary<GitObjectId, List<HistoryRefPill>>();
        var tips = new HashSet<GitObjectId>();
        HashSet<string> folded = AddLocalBranches(refs, repo, pills, tips);
        AddRemoteBranches(refs, folded, pills, tips);
        AddTags(refs, pills, tips);
        AddHeads(refs, worktrees, repo, pills, tips);

        foreach (List<HistoryRefPill> list in pills.Values)
        {
            list.Sort((left, right) => Rank(left.Kind).CompareTo(Rank(right.Kind)));
        }

        return new HistoryRefIndex(pills, tips, refs);
    }

    private static HashSet<string> AddLocalBranches(RepoRefs refs, RepoContext repo, Dictionary<GitObjectId, List<HistoryRefPill>> pills, HashSet<GitObjectId> tips)
    {
        var folded = new HashSet<string>(StringComparer.Ordinal);

        foreach (LocalBranchInfo branch in refs.Branches)
        {
            string? synced = FindSyncedRemote(refs, branch);

            if (synced is not null)
            {
                folded.Add(synced);
            }

            tips.Add(branch.Id);
            Add(pills, branch.Id, CreateLocalPill(branch, refs, repo, synced));
        }

        return folded;
    }

    private static HistoryRefPill CreateLocalPill(LocalBranchInfo branch, RepoRefs refs, RepoContext repo, string? synced)
    {
        bool isCurrent = branch.IsCurrent || branch.Name == refs.Head.BranchName;
        bool elsewhere = !isCurrent && branch.WorktreePath is not null && !SamePath(branch.WorktreePath, repo.WorktreeRoot);

        if (elsewhere)
        {
            string folder = FolderOf(branch.WorktreePath!);
            return new HistoryRefPill(HistoryRefPillKind.OtherWorktree, branch.Name + FolderSeparator + folder, branch.Name, $"{branch.Name} is checked out in the worktree {folder}", branch.Id) { SyncedRemote = synced };
        }

        string tooltip = synced is null ? branch.Name : $"{branch.Name} and {synced} are on the same commit";
        HistoryRefPillKind kind = isCurrent ? HistoryRefPillKind.CurrentBranch : HistoryRefPillKind.LocalBranch;
        return new HistoryRefPill(kind, branch.Name, branch.Name, tooltip, branch.Id) { SyncedRemote = synced };
    }

    private static string? FindSyncedRemote(RepoRefs refs, LocalBranchInfo branch)
    {
        if (branch.Upstream is null)
        {
            return null;
        }

        RemoteBranchInfo? remote = refs.RemoteBranches.FirstOrDefault(candidate => candidate.Name == branch.Upstream);
        return remote is not null && remote.Id == branch.Id ? remote.Name : null;
    }

    private static void AddRemoteBranches(RepoRefs refs, HashSet<string> folded, Dictionary<GitObjectId, List<HistoryRefPill>> pills, HashSet<GitObjectId> tips)
    {
        foreach (RemoteBranchInfo remote in refs.RemoteBranches)
        {
            tips.Add(remote.Id);

            if (!folded.Contains(remote.Name))
            {
                Add(pills, remote.Id, new HistoryRefPill(HistoryRefPillKind.RemoteBranch, remote.Name, remote.Name, remote.Name, remote.Id));
            }
        }
    }

    private static void AddTags(RepoRefs refs, Dictionary<GitObjectId, List<HistoryRefPill>> pills, HashSet<GitObjectId> tips)
    {
        foreach (TagInfo tag in refs.Tags)
        {
            tips.Add(tag.CommitId);
            Add(pills, tag.CommitId, new HistoryRefPill(HistoryRefPillKind.Tag, tag.Name, tag.Name, tag.Name, tag.CommitId));
        }
    }

    private static void AddHeads(RepoRefs refs, IReadOnlyList<RepoWorktreeInfo> worktrees, RepoContext repo, Dictionary<GitObjectId, List<HistoryRefPill>> pills, HashSet<GitObjectId> tips)
    {
        if (!refs.Head.Id.IsEmpty)
        {
            tips.Add(refs.Head.Id);
        }

        if (refs.Head.IsDetached && !refs.Head.Id.IsEmpty)
        {
            Add(pills, refs.Head.Id, new HistoryRefPill(HistoryRefPillKind.DetachedHead, DetachedName, string.Empty, "HEAD is detached here", refs.Head.Id));
        }

        foreach (RepoWorktreeInfo worktree in worktrees)
        {
            if (!worktree.IsDetached || worktree.IsBare || !worktree.FolderExists || SamePath(worktree.Path, repo.WorktreeRoot))
            {
                continue;
            }

            tips.Add(worktree.HeadId);
            Add(pills, worktree.HeadId, new HistoryRefPill(HistoryRefPillKind.OtherWorktree, DetachedName + FolderSeparator + worktree.DisplayName, string.Empty, $"HEAD is detached in the worktree {worktree.DisplayName}", worktree.HeadId));
        }
    }

    private static void Add(Dictionary<GitObjectId, List<HistoryRefPill>> pills, GitObjectId id, HistoryRefPill pill)
    {
        if (!pills.TryGetValue(id, out List<HistoryRefPill>? list))
        {
            list = [];
            pills[id] = list;
        }

        list.Add(pill);
    }

    private static int Rank(HistoryRefPillKind kind)
    {
        return kind switch
        {
            HistoryRefPillKind.CurrentBranch => 0,
            HistoryRefPillKind.DetachedHead => 1,
            HistoryRefPillKind.LocalBranch => 2,
            HistoryRefPillKind.OtherWorktree => 3,
            HistoryRefPillKind.RemoteBranch => 4,
            _ => 5,
        };
    }

    private static bool SamePath(string left, string right)
    {
        return string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(left)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)),
            StringComparison.OrdinalIgnoreCase);
    }

    private static string FolderOf(string path)
    {
        return Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
    }
}
