using System.Collections.Immutable;
using cGitDiff.Core.Bisect;
using cGitDiff.Core.History;

namespace cGitDiff.Tests.Bisect;

/// <summary>Hand-made bisect states over five commits, for tests that need no repository.</summary>
public static class BisectTestStates
{
    public static readonly DateTimeOffset BadTime = new(2024, 3, 1, 12, 0, 0, TimeSpan.Zero);

    public static readonly GitObjectId Good = Id(1);
    public static readonly GitObjectId Skipped = Id(2);
    public static readonly GitObjectId Test = Id(3);
    public static readonly GitObjectId Middle = Id(4);
    public static readonly GitObjectId Bad = Id(5);
    public static readonly GitObjectId Outside = Id(9);

    public static GitObjectId Id(int number)
    {
        return GitObjectId.Parse(number.ToString("x").PadRight(GitObjectId.Sha1HexLength, '0'));
    }

    /// <summary>Testing: Good is outside the range, Skipped was skipped, Test is checked out, Bad ends the range; one commit on each side of Test.</summary>
    public static BisectState Testing()
    {
        return new BisectState(
            BisectTerms.Default,
            Bad,
            new HashSet<GitObjectId> { Good },
            new HashSet<GitObjectId> { Skipped },
            Good,
            new HashSet<GitObjectId> { Skipped, Test, Middle, Bad },
            BisectPhase.Testing,
            Test,
            1,
            1,
            1,
            [],
            "main",
            new Dictionary<GitObjectId, HistoryCommitHeader>
            {
                [Good] = Header(Good, "the good one", "Bo", BadTime.AddDays(-9)),
                [Test] = Header(Test, "under test", "Cy", BadTime.AddDays(-3)),
                [Bad] = Header(Bad, "the bad one", "Ada", BadTime),
            });
    }

    public static BisectState Found()
    {
        return Testing() with
        {
            Phase = BisectPhase.FirstBadFound,
            Test = GitObjectId.Empty,
            Candidates = new HashSet<GitObjectId> { Bad },
            Left = 0,
            Right = 0,
            StepsLeft = 0,
        };
    }

    public static BisectState SkippedOnly()
    {
        return Testing() with
        {
            Phase = BisectPhase.SkippedOnly,
            Test = GitObjectId.Empty,
            Left = 0,
            Right = 0,
            StepsLeft = 0,
            Possible = [Skipped, Bad],
        };
    }

    public static HistoryCommitHeader Header(GitObjectId id, string subject, string author, DateTimeOffset time)
    {
        return new HistoryCommitHeader(id, ImmutableArray<GitObjectId>.Empty, author, "a@example.com", author, "a@example.com", time.ToUnixTimeSeconds(), time.ToUnixTimeSeconds(), subject);
    }
}
