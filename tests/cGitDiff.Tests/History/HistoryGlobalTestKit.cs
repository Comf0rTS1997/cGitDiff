using System.Collections.Immutable;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;

namespace cGitDiff.Tests.History;

/// <summary>Helpers that build Global layouts from hand-made graphs or from a real repository.</summary>
public static class HistoryGlobalTestKit
{
    private const long BaseTime = 1_700_000_000;
    private const string Author = "Test User";
    private const string Email = "test@example.com";
    private const int SideBranchMaxLength = 6;
    private const int RecentWindow = 12;
    private const double PillScanReach = 60;
    private const double PillScanStep = 2;

    public static HistoryGlobalLayout NewLayout(HistoryGlobalRefSet refs)
    {
        return new HistoryGlobalLayout(new HistoryGlobalEstimatedTextMeasurer(), refs);
    }

    public static HistoryGlobalRefSet RefsOf(GitObjectId head, GitObjectId defaultTip, params (GitObjectId Id, string Name)[] branches)
    {
        var tips = new HashSet<GitObjectId> { head };
        var pills = new Dictionary<GitObjectId, ImmutableArray<HistoryGlobalPill>>();

        foreach ((GitObjectId id, string name) in branches)
        {
            tips.Add(id);
            ImmutableArray<HistoryGlobalPill> existing = pills.GetValueOrDefault(id, []);
            pills[id] = existing.Add(new HistoryGlobalPill(HistoryGlobalPillKind.LocalBranch, name, name, name));
        }

        return new HistoryGlobalRefSet(head, defaultTip, tips, pills, []);
    }

    /// <summary>The world point of the first pill hit near a node by scanning the band the labels sit in; null when the row has no label.</summary>
    public static (double X, double Y)? FindPillPoint(HistoryGlobalLayout layout, int row)
    {
        layout.TryGetPosition(row, out double nodeX, out double nodeY);

        for (double dy = -PillScanReach; dy <= PillScanReach; dy += PillScanStep)
        {
            for (double dx = 0; dx <= PillScanReach * 2; dx += PillScanStep)
            {
                HistoryGlobalHit hit = layout.HitTest(nodeX + dx, nodeY + dy, 0, true);

                if (hit.Kind == HistoryGlobalHitKind.Pill && hit.Row == row)
                {
                    return (nodeX + dx, nodeY + dy);
                }
            }
        }

        return null;
    }

    public static IReadOnlyList<HistoryCommitHeader> Linear(int count)
    {
        return HistoryTestGraph.Linear(count);
    }

    /// <summary>Lays a header list out in 500-row batches, like the streaming load does.</summary>
    public static void AppendInBatches(HistoryGlobalLayout layout, IReadOnlyList<HistoryCommitHeader> headers, int batchSize)
    {
        for (int start = 0; start < headers.Count; start += batchSize)
        {
            layout.Append(headers.Skip(start).Take(batchSize).ToArray());
        }

        layout.MarkComplete();
    }

    /// <summary>A deterministic history with short side branches that merge back, newest commit first; tips lists the side-branch heads.</summary>
    public static (IReadOnlyList<HistoryCommitHeader> Headers, IReadOnlyList<GitObjectId> Tips) Synthetic(int mainCommits, int seed, int branchEvery)
    {
        var random = new Random(seed);
        var oldestFirst = new List<HistoryCommitHeader>();
        var tips = new List<GitObjectId>();
        string previous = string.Empty;
        int counter = 0;

        for (int i = 0; i < mainCommits; i++)
        {
            string name = $"m{counter++}";
            oldestFirst.Add(MakeHeader(name, previous.Length == 0 ? [] : [previous], oldestFirst.Count));
            previous = name;

            if (i > 0 && i % branchEvery == 0)
            {
                string mergeParent = AddSideBranch(oldestFirst, tips, random, ref counter, previous, oldestFirst.Count);
                string mergeName = $"m{counter++}";
                oldestFirst.Add(MakeHeader(mergeName, [previous, mergeParent], oldestFirst.Count));
                previous = mergeName;
            }
        }

        oldestFirst.Reverse();
        return (oldestFirst, tips);
    }

    public static HistoryGlobalRefSet RefsOfSynthetic(IReadOnlyList<HistoryCommitHeader> headers, IReadOnlyList<GitObjectId> tips)
    {
        GitObjectId head = headers[0].Id;
        GitObjectId defaultTip = headers[0].Id;
        var named = tips.Select((id, index) => (id, $"feature/branch-number-{index}")).ToList();
        named.Add((head, "main"));
        return RefsOf(head, defaultTip, [.. named]);
    }

    public static async Task<HistoryGlobalLayout> LoadFromRepoAsync(RepoContext repo, GitTestContext context)
    {
        (HistoryGlobalLayout layout, _) = await LoadWithRefsAsync(repo, context);
        return layout;
    }

    public static async Task<(HistoryGlobalLayout Layout, HistoryGlobalRefSet Refs)> LoadWithRefsAsync(RepoContext repo, GitTestContext context)
    {
        var refService = new RepoRefService(context.Clients);
        RepoRefs refs = await refService.GetRefsAsync(repo, CancellationToken.None);
        var loader = new HistoryGlobalLoader(context.Clients);
        HistoryGlobalStashPlan stashes = await loader.ReadStashesAsync(repo, CancellationToken.None);
        IReadOnlyList<GitObjectId> worktreeHeads = await HistoryWorktreeHeads.ReadDetachedAsync(repo, CancellationToken.None);
        IEnumerable<GitObjectId> tips = HistoryGlobalRefSetBuilder.TipsOf(refs).Concat(worktreeHeads);
        HistoryGlobalRefSet set = HistoryGlobalRefSetBuilder.Build(refs, tips, id => HistoryGlobalRefSetBuilder.SimplePillsOf(refs, id), stashes.Entries);
        HistoryGlobalLayout layout = NewLayout(set);
        await loader.LoadAsync(repo, layout, stashes, CancellationToken.None);
        return (layout, set);
    }

    private static string AddSideBranch(List<HistoryCommitHeader> oldestFirst, List<GitObjectId> tips, Random random, ref int counter, string forkPoint, int position)
    {
        int length = 1 + random.Next(SideBranchMaxLength);
        int back = Math.Min(random.Next(RecentWindow), oldestFirst.Count - 1);
        string parent = oldestFirst[oldestFirst.Count - 1 - back].Subject;
        string last = parent;

        for (int k = 0; k < length; k++)
        {
            string name = $"s{counter++}";
            oldestFirst.Add(MakeHeader(name, [last], position + k));
            last = name;
        }

        tips.Add(HistoryTestGraph.IdOf(last));
        return last;
    }

    private static HistoryCommitHeader MakeHeader(string name, string[] parents, int position)
    {
        ImmutableArray<GitObjectId> parentIds = [.. parents.Select(HistoryTestGraph.IdOf)];
        long time = BaseTime + position;
        return new HistoryCommitHeader(HistoryTestGraph.IdOf(name), parentIds, Author, Email, Author, Email, time, time, name);
    }
}
