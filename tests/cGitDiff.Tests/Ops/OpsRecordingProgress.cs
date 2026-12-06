namespace cGitDiff.Tests.Ops;

/// <summary>Collects progress reports synchronously, so a test can read them as soon as the operation returns.</summary>
public sealed class OpsRecordingProgress : IProgress<GitProgress>
{
    private readonly object gate = new();
    private readonly List<GitProgress> reports = [];

    public IReadOnlyList<GitProgress> Reports
    {
        get
        {
            lock (gate)
            {
                return reports.ToArray();
            }
        }
    }

    public void Report(GitProgress value)
    {
        lock (gate)
        {
            reports.Add(value);
        }
    }
}
