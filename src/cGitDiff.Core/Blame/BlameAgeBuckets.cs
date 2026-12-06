using cGitDiff.Core.Git;

namespace cGitDiff.Core.Blame;

/// <summary>Sorts the commits of a blame from newest to oldest and spreads them evenly over the heat steps of the gutter.</summary>
public static class BlameAgeBuckets
{
    /// <summary>The number of heat steps, matching the steps of BlameAgeOpacity.</summary>
    public const int BucketCount = 6;

    public static Dictionary<GitObjectId, int> Compute(IReadOnlyCollection<BlameCommit> commits)
    {
        var result = new Dictionary<GitObjectId, int>(commits.Count);
        BlameCommit[] ordered = [.. commits.OrderByDescending(commit => commit.IsUncommitted).ThenByDescending(commit => commit.AuthorTimeUnix)];

        for (int rank = 0; rank < ordered.Length; rank++)
        {
            result[ordered[rank].Id] = Math.Min(BucketCount - 1, rank * BucketCount / ordered.Length);
        }

        return result;
    }
}
