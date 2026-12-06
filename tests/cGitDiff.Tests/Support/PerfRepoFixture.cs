using System.Text;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Support;

/// <summary>Builds a generated perf repository once, caches it under the temp folder and shares it between processes.</summary>
public abstract class PerfRepoFixture : IDisposable
{
    private const string MarkerFileName = ".complete";
    private const string MutexPrefix = "cgitdiff-perf-";
    private const string WorkRef = "refs/tmp/work";
    private const string MainBranch = "main";
    private const string CommitIdentityDate = "2024-06-01T00:00:00+00:00";
    private const int WorktreeBackstep = 100;
    private const int LostChainStep = 2;
    private const int ReflogCommitPool = 64;
    private const long ReflogFirstTime = 1_704_067_200;
    private const string ReflogIdentity = "Perf Fixture <perf@example.com>";
    private const string ReflogTimeZone = "+0000";
    private const char LineFeed = '\n';
    private const char Tab = '\t';

    /// <summary>How many entries the HEAD reflog holds at least, so a reflog page read is measured on a real reflog.</summary>
    public const int MinimumHeadReflogEntries = 10_000;

    private readonly Lazy<Task<RepoContext>> openedRepo;
    private readonly Lazy<bool> built;
    private readonly PerfRepoSpec spec;
    private readonly string repoPath;
    private readonly string worktreeAPath;
    private readonly string worktreeBPath;

    protected PerfRepoFixture(PerfRepoSpec spec)
    {
        this.spec = spec;
        GitContext = GitTestContext.Shared;
        CacheRoot = Path.Combine(TempDirectory.ExpandShortNames(Path.Combine(Path.GetTempPath(), "cgitdiff-perf")), spec.FolderName);
        repoPath = Path.Combine(CacheRoot, "repo");
        worktreeAPath = Path.Combine(CacheRoot, "wt-a");
        worktreeBPath = Path.Combine(CacheRoot, "wt-b");
        built = new Lazy<bool>(BuildOnce);
        openedRepo = new Lazy<Task<RepoContext>>(() => GitContext.OpenAsync(RepoPath));
    }

    public GitTestContext GitContext { get; }

    public string CacheRoot { get; }

    /// <summary>Each path first builds the repository when it is not cached, so a run that never touches it never pays for it.</summary>
    public string RepoPath => Built(repoPath);

    public string WorktreeAPath => Built(worktreeAPath);

    public string WorktreeBPath => Built(worktreeBPath);

    public Task<RepoContext> OpenAsync()
    {
        return openedRepo.Value;
    }

    public void Dispose()
    {
    }

    private string Built(string path)
    {
        _ = built.Value;
        return path;
    }

    private bool BuildOnce()
    {
        EnsureBuilt();
        return true;
    }

    private void EnsureBuilt()
    {
        using var mutex = new Mutex(false, MutexPrefix + spec.FolderName);
        bool previousOwnerDied = !TryAcquire(mutex);

        try
        {
            if (!previousOwnerDied && File.Exists(Path.Combine(CacheRoot, MarkerFileName)))
            {
                return;
            }

            TempDirectory.Delete(CacheRoot);
            Build();
            File.WriteAllText(Path.Combine(CacheRoot, MarkerFileName), "complete");
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    private static bool TryAcquire(Mutex mutex)
    {
        try
        {
            mutex.WaitOne();
            return true;
        }
        catch (AbandonedMutexException)
        {
            return false;
        }
    }

    private void Build()
    {
        Directory.CreateDirectory(repoPath);
        Run(repoPath, null, "init", "-b", MainBranch);

        LargeRepoPlan plan = LargeRepoGenerator.Generate(spec.Options);
        Run(repoPath, plan.Stream, "fast-import", "--quiet");
        Run(repoPath, null, "update-ref", "-d", WorkRef);
        Run(repoPath, null, "reset", "--hard", MainBranch);
        Run(repoPath, null, "worktree", "add", "-b", "wt/a", worktreeAPath);
        Run(repoPath, null, "worktree", "add", "--detach", worktreeBPath, $"{MainBranch}~{WorktreeBackstep}");
        CreateStashes();
        CreateLostCommits();
        CreateHeadReflog();
        Run(repoPath, null, "commit-graph", "write", "--reachable");
    }

    // One `git update-ref -m` per entry costs about 150 ms, so the entries are appended to the log file, which git reads as written by itself.
    private void CreateHeadReflog()
    {
        string[] pool = Capture("rev-list", $"--max-count={ReflogCommitPool}", MainBranch).Split(LineFeed, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string logFile = Path.Combine(repoPath, ".git", "logs", "HEAD");
        string previous = Capture("rev-parse", "HEAD");
        var lines = new StringBuilder();

        for (int entry = 0; entry < MinimumHeadReflogEntries; entry++)
        {
            string next = pool[(MinimumHeadReflogEntries - 1 - entry) % pool.Length];
            long time = ReflogFirstTime + entry;
            lines.Append(previous).Append(' ').Append(next).Append(' ').Append(ReflogIdentity).Append(' ').Append(time).Append(' ').Append(ReflogTimeZone);
            lines.Append(Tab).Append("commit: reflog entry ").Append(entry).Append(LineFeed);
            previous = next;
        }

        File.AppendAllText(logFile, lines.ToString());
        int written = Capture("reflog", "show", "--format=%H", "HEAD").Split(LineFeed, StringSplitOptions.RemoveEmptyEntries).Length;

        if (written < MinimumHeadReflogEntries)
        {
            throw new InvalidOperationException($"The perf repo has {written} HEAD reflog entries, expected at least {MinimumHeadReflogEntries}.");
        }
    }

    private void CreateStashes()
    {
        string[] tracked = Directory.EnumerateFiles(Path.Combine(repoPath, "src"), "*.txt", SearchOption.AllDirectories).Take(spec.StashCount).ToArray();

        for (int i = 0; i < tracked.Length; i++)
        {
            File.AppendAllText(tracked[i], "stashed edit\n");
            Run(repoPath, null, "stash", "push", "-m", $"perf fixture stash {i + 1}");
        }
    }

    // Each chain survives only in a reflog: even chains through a detached HEAD visit, odd ones through a branch reset away from them.
    private void CreateLostCommits()
    {
        string tree = Capture("rev-parse", $"{MainBranch}^{{tree}}");

        for (int chain = 0; chain < spec.LostChains; chain++)
        {
            string parent = Capture("rev-parse", MainBranch);
            string first = Capture("commit-tree", tree, "-p", parent, "-m", $"Lost chain {chain} first");
            string last = Capture("commit-tree", tree, "-p", first, "-m", $"Lost chain {chain} second");

            if (chain % LostChainStep == 0)
            {
                Run(repoPath, null, "checkout", "--detach", last);
                Run(repoPath, null, "checkout", MainBranch);
                continue;
            }

            string branch = $"lost/{chain}";
            Run(repoPath, null, "branch", branch, last);
            Run(repoPath, null, "branch", "-f", branch, MainBranch);
        }
    }

    private string Capture(params string[] args)
    {
        return Execute(repoPath, null, args).StdoutText.Trim();
    }

    private void Run(string directory, byte[]? stdin, params string[] args)
    {
        Execute(directory, stdin, args);
    }

    private GitResult Execute(string directory, byte[]? stdin, string[] args)
    {
        Dictionary<string, string?> fixedDate = new() { ["GIT_AUTHOR_DATE"] = CommitIdentityDate, ["GIT_COMMITTER_DATE"] = CommitIdentityDate };
        GitRequest request = GitRequest.Write(directory, args) with { Stdin = stdin, Environment = fixedDate };
        GitResult result = TestAsync.Run(GitContext.Runner.ExecuteAsync(request, CancellationToken.None));

        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"Building the perf repo failed at 'git {string.Join(' ', args)}': {result.Stderr}");
        }

        return result;
    }
}
