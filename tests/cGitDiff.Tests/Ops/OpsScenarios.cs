namespace cGitDiff.Tests.Ops;

/// <summary>Repository shapes that several operation tests start from.</summary>
public static class OpsScenarios
{
    public const string Main = "main";
    public const string ConflictFile = "shared.txt";

    /// <summary>Leaves main and the side branch with different edits of the same file, checked out on main.</summary>
    public static void DivergeOnOneFile(TempRepo repo, string side)
    {
        repo.CommitFile(ConflictFile, "base\n", "base");
        repo.CheckoutNew(side);
        repo.CommitFile(ConflictFile, "side\n", "side edit");
        repo.Checkout(Main);
        repo.CommitFile(ConflictFile, "main\n", "main edit");
    }

    /// <summary>Leaves main and the side branch with edits of different files, checked out on main.</summary>
    public static void DivergeCleanly(TempRepo repo, string side)
    {
        repo.CommitFile("base.txt", "base\n", "base");
        repo.CheckoutNew(side);
        repo.CommitFile("side.txt", "side\n", "side edit");
        repo.Checkout(Main);
        repo.CommitFile("main.txt", "main\n", "main edit");
    }

    public static int ParentCount(TempRepo repo, string rev)
    {
        return repo.Git("rev-list", "--parents", "-n", "1", rev).Split(' ').Length - 1;
    }

    public static void ResolveConflictedFile(TempRepo repo, string content)
    {
        repo.Write(ConflictFile, content);
        repo.Git("add", ConflictFile);
    }
}
