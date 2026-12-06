namespace cGitDiff.Tests.Bisect;

/// <summary>Histories with a seeded bad commit: a commit is bad when its tree holds bad.txt.</summary>
public static class BisectScenario
{
    public const string BadFile = "bad.txt";

    /// <summary>Commits c0..c{count} on main; bad.txt appears with commit firstBad and stays.</summary>
    public static IReadOnlyList<GitObjectId> Linear(TempRepo repo, int count, int firstBad)
    {
        var ids = new List<GitObjectId>();

        for (int index = 0; index <= count; index++)
        {
            repo.Write("f.txt", $"{index}\n");

            if (index == firstBad)
            {
                repo.Write(BadFile, "bad\n");
            }

            ids.Add(repo.Commit($"c{index}"));
        }

        return ids;
    }

    public static bool IsBad(TempRepo repo, GitObjectId id)
    {
        return repo.TryGit("cat-file", "-e", $"{id}:{BadFile}").ExitCode == 0;
    }
}
