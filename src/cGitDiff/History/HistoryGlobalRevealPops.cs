using cGitDiff.Core.History;

namespace cGitDiff.History;

/// <summary>One node that is appearing: its rank in the replay plan and how far its animation has come, from 0 to 1.</summary>
public readonly record struct HistoryGlobalRevealPop(int Rank, double Progress);

/// <summary>Tracks the nodes a replay revealed lately, so the canvas can draw their appear animation; only the newest few ever animate.</summary>
public sealed class HistoryGlobalRevealPops
{
    public const int PopLimit = 32;
    public static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(350);

    private const int NoCount = -1;
    private const double OvershootStrength = 1.70158;

    private readonly List<Segment> segments = [];
    private HistoryGlobalReplayPlan? plan;
    private int lastCount = NoCount;

    /// <summary>How big a popping node is at a point of its animation: from nothing, past its size, back to it.</summary>
    public static double ScaleAt(double progress)
    {
        double behind = Math.Clamp(progress, 0, 1) - 1;
        return 1 + ((OvershootStrength + 1) * behind * behind * behind) + (OvershootStrength * behind * behind);
    }

    /// <summary>True while a pop still runs, so the canvas keeps drawing frames until it ends.</summary>
    public bool IsAnimating => segments.Count > 0;

    /// <summary>The ranks below this one are settled; the nodes from it up to the revealed count are still popping and the chunks leave them out.</summary>
    public int SettledCount(HistoryGlobalReveal reveal)
    {
        return segments.Count > 0 ? Math.Min(segments[0].First, reveal.Count) : reveal.Count;
    }

    /// <summary>Takes the reveal of a new frame; growth starts pops for the newest ranks, while a first frame, a seek back or a stopped animation starts none.</summary>
    public void Update(HistoryGlobalReveal? reveal, TimeSpan now, bool animate)
    {
        if (reveal is not { } current)
        {
            Reset(null, NoCount);
            return;
        }

        bool isFirstFrame = !ReferenceEquals(plan, current.Plan) || lastCount == NoCount;

        if (!animate || isFirstFrame || current.Count < lastCount)
        {
            Reset(current.Plan, current.Count);
            return;
        }

        if (current.Count > lastCount)
        {
            Start(lastCount, current.Count, now);
        }

        lastCount = current.Count;

        while (segments.Count > 0 && now - segments[0].Start >= Duration)
        {
            segments.RemoveAt(0);
        }
    }

    /// <summary>The pops that run at a frame time, oldest first.</summary>
    public void CopyActive(TimeSpan now, List<HistoryGlobalRevealPop> result)
    {
        result.Clear();

        foreach (Segment segment in segments)
        {
            double progress = Math.Clamp((now - segment.Start) / Duration, 0, 1);

            for (int rank = segment.First; rank < segment.End; rank++)
            {
                result.Add(new HistoryGlobalRevealPop(rank, progress));
            }
        }
    }

    private void Reset(HistoryGlobalReplayPlan? newPlan, int count)
    {
        segments.Clear();
        plan = newPlan;
        lastCount = count;
    }

    private void Start(int from, int to, TimeSpan now)
    {
        segments.Add(new Segment(from, to, now));
        int surplus = RunningCount() - PopLimit;

        while (surplus > 0)
        {
            Segment oldest = segments[0];
            int cut = Math.Min(surplus, oldest.End - oldest.First);
            surplus -= cut;

            if (cut == oldest.End - oldest.First)
            {
                segments.RemoveAt(0);
                continue;
            }

            segments[0] = oldest with { First = oldest.First + cut };
        }
    }

    private int RunningCount()
    {
        int total = 0;

        foreach (Segment segment in segments)
        {
            total += segment.End - segment.First;
        }

        return total;
    }

    private readonly record struct Segment(int First, int End, TimeSpan Start);
}
