namespace cGitDiff.Tests.Rebase;

/// <summary>A stand-in for the rebase-merge folder git keeps, with the done file git writes, for tests of a session that run without git.</summary>
public sealed class RebaseTestSessions : IDisposable
{
    /// <summary>A folder that does not exist, for sessions that need no done file and no store.</summary>
    public static readonly string NoDirectory = Path.Combine(Path.GetTempPath(), "cgitdiff-no-rebase-folder");

    private readonly string directory = TempDirectory.Create("rebase-merge");

    public string Directory => directory;

    public string StorePath => Path.Combine(directory, "cgitdiff-rewords.json");

    /// <summary>Writes the done file the way git does: the last line is the command it is working on.</summary>
    public void WriteDone(params string[] commands)
    {
        File.WriteAllText(Path.Combine(directory, "done"), string.Join('\n', commands) + "\n");
    }

    public void Dispose()
    {
        TempDirectory.Delete(directory);
    }
}
