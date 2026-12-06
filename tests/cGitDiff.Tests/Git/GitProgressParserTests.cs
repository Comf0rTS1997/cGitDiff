namespace cGitDiff.Tests.Git;

public sealed class GitProgressParserTests
{
    [Theory]
    [InlineData("Receiving objects:  45% (450/1000), 1.20 MiB | 2.00 MiB/s", "Receiving objects", 45, 450, 1000)]
    [InlineData("remote: Counting objects: 100% (5/5), done.", "Counting objects", 100, 5, 5)]
    [InlineData("Resolving deltas:   0% (0/12)", "Resolving deltas", 0, 0, 12)]
    [InlineData("Updating files: 100% (73/73), done.", "Updating files", 100, 73, 73)]
    [InlineData("Enumerating objects: 7, done.", "", 0, 0, 0)]
    public void TryParse_reads_phase_percent_and_counts(string line, string phase, int percent, long current, long total)
    {
        bool parsed = GitProgressParser.TryParse(line, out GitProgress progress);

        if (phase.Length == 0)
        {
            Assert.False(parsed);
            return;
        }

        Assert.True(parsed);
        Assert.Equal(phase, progress.Phase);
        Assert.Equal(percent, progress.Percent);
        Assert.Equal(current, progress.Current);
        Assert.Equal(total, progress.Total);
    }

    [Theory]
    [InlineData("fatal: not a git repository")]
    [InlineData("Cloning into 'x'...")]
    [InlineData("")]
    public void TryParse_rejects_lines_that_are_not_progress(string line)
    {
        Assert.False(GitProgressParser.TryParse(line, out _));
    }
}
