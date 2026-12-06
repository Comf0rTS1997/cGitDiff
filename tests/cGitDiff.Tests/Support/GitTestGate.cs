namespace cGitDiff.Tests.Support;

/// <summary>Marker files that let a test decide when a running git command ends, so its ordering needs no sleeps.</summary>
public sealed class GitTestGate : IDisposable
{
    public const string Release = "release";

    private const string HoldAlias = "alias.hold=!touch \"$GATE_DIR/$GATE_ME\"; n=0; while [ ! -e \"$GATE_DIR/$GATE_WAIT_FOR\" ] && [ $n -lt 1200 ]; do sleep 0.1; n=$((n+1)); done";
    private const string GateDirectoryVariable = "GATE_DIR";
    private const string GateMeVariable = "GATE_ME";
    private const string GateWaitForVariable = "GATE_WAIT_FOR";
    private const string ReleaseWait = "n=0; while [ ! -e \"$GATE_DIR/release\" ] && [ $n -lt 1200 ]; do sleep 0.1; n=$((n+1)); done";

    private readonly string folder = TempDirectory.Create("git-gate");

    /// <summary>The longest a test waits for a command to reach a marker or to end; far above any loaded machine.</summary>
    public static TimeSpan WaitLimit { get; } = TimeSpan.FromSeconds(60);

    /// <summary>The gate folder with forward slashes, for a script that cannot read the environment of the request.</summary>
    public string FolderPath => folder.Replace('\\', '/');

    /// <summary>A shell command that touches the marker and then waits until the release file exists, for a hook or a filter.</summary>
    public static string TouchThenWaitForRelease(string marker)
    {
        return $"touch \"$GATE_DIR/{marker}\"; {ReleaseWait}";
    }

    /// <summary>A shell command that waits until the release file exists, with a cap so a failed test cannot leave it running.</summary>
    public static string WaitForRelease => ReleaseWait;

    /// <summary>The environment that lets a hook or a filter of the request find the gate folder.</summary>
    public IReadOnlyDictionary<string, string?> Environment()
    {
        return new Dictionary<string, string?> { [GateDirectoryVariable] = folder.Replace('\\', '/') };
    }

    /// <summary>A request whose command creates its own marker and then waits for another one.</summary>
    public GitRequest Holding(TempRepo repo, GitAccess access, string marker, string waitFor)
    {
        GitRequest request = access == GitAccess.Read
            ? GitRequest.Read(repo.Path, "-c", HoldAlias, "hold")
            : GitRequest.Write(repo.Path, "-c", HoldAlias, "hold");
        return request with
        {
            Access = access,
            Environment = new Dictionary<string, string?>(Environment())
            {
                [GateMeVariable] = marker,
                [GateWaitForVariable] = waitFor,
            },
        };
    }

    public void Open(string marker)
    {
        File.WriteAllText(Path.Combine(folder, marker), string.Empty);
    }

    public async Task MarkerAsync(string marker)
    {
        string path = Path.Combine(folder, marker);
        DateTime deadline = DateTime.UtcNow + WaitLimit;

        while (!File.Exists(path))
        {
            Assert.True(DateTime.UtcNow < deadline, $"The command never wrote {marker}.");
            await Task.Delay(TimeSpan.FromMilliseconds(10));
        }
    }

    public void Dispose()
    {
        TempDirectory.Delete(folder);
    }
}
