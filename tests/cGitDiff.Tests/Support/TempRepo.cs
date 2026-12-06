using System.Text;

namespace cGitDiff.Tests.Support;

/// <summary>A throwaway git repository in a temp folder, with deterministic commit dates and helpers for the states tests need.</summary>
public sealed class TempRepo : IDisposable
{
    private const string MainBranch = "main";
    private const string RepoFolder = "repo";
    private const string GeneratedWorkRef = "refs/tmp/work";
    private static readonly DateTimeOffset BaseTime = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly GitTestContext context;
    private int tick;

    private TempRepo(GitTestContext context, string root, string path)
    {
        this.context = context;
        Root = root;
        Path = path;
    }

    public string Root { get; }

    public string Path { get; }

    public GitTestContext Context => context;

    public GitObjectId Head => GitObjectId.Parse(Git("rev-parse", "HEAD"));

    public static TempRepo Init()
    {
        return Init(GitTestContext.Shared);
    }

    public static TempRepo Init(GitTestContext context)
    {
        TempRepo repo = Create(context);
        repo.Git("init", "-b", MainBranch);
        return repo;
    }

    public static TempRepo InitReftable()
    {
        TempRepo repo = Create(GitTestContext.Shared);
        repo.Git("init", "-b", MainBranch, "--ref-format=reftable");
        return repo;
    }

    public static TempRepo InitBare()
    {
        TempRepo repo = Create(GitTestContext.Shared);
        repo.Git("init", "--bare", "-b", MainBranch);
        return repo;
    }

    public static TempRepo CloneOf(TempRepo origin)
    {
        TempRepo repo = Create(origin.context);
        repo.GitIn(repo.Root, "clone", origin.Path, RepoFolder);
        return repo;
    }

    public string Git(params string[] args)
    {
        return GitIn(Path, args);
    }

    public GitResult TryGit(params string[] args)
    {
        return TryGitIn(Path, args);
    }

    public string GitIn(string directory, params string[] args)
    {
        GitResult result = TryGitIn(directory, args);

        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"git {string.Join(' ', args)} failed with {result.ExitCode}: {result.Stderr}");
        }

        return result.StdoutText.TrimEnd('\n', '\r');
    }

    public GitResult TryGitIn(string directory, params string[] args)
    {
        return TryGitWithInput(directory, null, args);
    }

    public GitResult TryGitWithInput(string directory, byte[]? stdin, params string[] args)
    {
        GitRequest request = GitRequest.Write(directory, args) with { Stdin = stdin, Environment = DateEnvironment() };
        return TestAsync.Run(context.Runner.ExecuteAsync(request, CancellationToken.None));
    }

    public TempRepo Write(string relativePath, string content)
    {
        string full = FullPath(relativePath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content, new UTF8Encoding(false));
        return this;
    }

    public TempRepo Delete(string relativePath)
    {
        File.Delete(FullPath(relativePath));
        return this;
    }

    public TempRepo Rename(string from, string to)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FullPath(to))!);
        Git("mv", from, to);
        return this;
    }

    public GitObjectId Commit(string message)
    {
        Git("add", "-A");
        Tick();
        Git("commit", "-m", message);
        return Head;
    }

    public GitObjectId CommitFile(string relativePath, string content, string message)
    {
        Write(relativePath, content);
        return Commit(message);
    }

    public GitObjectId CommitEmpty(string message)
    {
        Tick();
        Git("commit", "--allow-empty", "-m", message);
        return Head;
    }

    public TempRepo Branch(string name)
    {
        Git("branch", name);
        return this;
    }

    public TempRepo BranchAt(string name, string startPoint)
    {
        Git("branch", name, startPoint);
        return this;
    }

    public TempRepo Checkout(string rev)
    {
        Git("checkout", rev);
        return this;
    }

    public TempRepo CheckoutNew(string name)
    {
        Git("checkout", "-b", name);
        return this;
    }

    public TempRepo CheckoutDetached(string rev)
    {
        Git("checkout", "--detach", rev);
        return this;
    }

    public GitResult Merge(string rev, bool noFastForward)
    {
        Tick();
        return noFastForward
            ? TryGit("merge", "--no-ff", "--no-edit", rev)
            : TryGit("merge", "--no-edit", rev);
    }

    public GitResult CreateMergeConflict(string relativePath, string sideBranch)
    {
        CommitFile(relativePath, "base\n", $"base of {relativePath}");
        CheckoutNew(sideBranch);
        CommitFile(relativePath, "side\n", $"side change of {relativePath}");
        Checkout(MainBranch);
        CommitFile(relativePath, "main\n", $"main change of {relativePath}");
        return Merge(sideBranch, true);
    }

    public TempRepo Tag(string name)
    {
        Git("tag", name);
        return this;
    }

    public TempRepo AnnotatedTag(string name, string message)
    {
        Tick();
        Git("tag", "-a", name, "-m", message);
        return this;
    }

    public TempRepo Stash(string message)
    {
        Tick();
        Git("stash", "push", "-m", message);
        return this;
    }

    public string AddWorktree(string folderName, string branch, bool createBranch)
    {
        string path = System.IO.Path.Combine(Root, folderName);
        return createBranch
            ? GitIn(Path, "worktree", "add", "-b", branch, path)
            : GitIn(Path, "worktree", "add", path, branch);
    }

    public string WorktreePath(string folderName)
    {
        return System.IO.Path.Combine(Root, folderName);
    }

    public TempRepo AddRemote(string name, TempRepo remote)
    {
        Git("remote", "add", name, remote.Path);
        return this;
    }

    public TempRepo ImportGeneratedHistory(int commits)
    {
        byte[] stream = LargeRepoGenerator.Generate(LargeRepoOptions.Small(commits)).Stream;
        GitResult result = TryGitWithInput(Path, stream, "fast-import", "--quiet");

        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"git fast-import failed: {result.Stderr}");
        }

        Git("update-ref", "-d", GeneratedWorkRef);
        Git("reset", "--hard", MainBranch);
        return this;
    }

    public void Dispose()
    {
        TempDirectory.Delete(Root);
    }

    private static TempRepo Create(GitTestContext context)
    {
        string root = TempDirectory.Create("repo");
        string path = System.IO.Path.Combine(root, RepoFolder);
        Directory.CreateDirectory(path);
        return new TempRepo(context, root, path);
    }

    private string FullPath(string relativePath)
    {
        return System.IO.Path.Combine(Path, relativePath);
    }

    private void Tick()
    {
        tick++;
    }

    private Dictionary<string, string?> DateEnvironment()
    {
        string stamp = BaseTime.AddMinutes(tick).ToString("yyyy-MM-dd'T'HH:mm:ssK", System.Globalization.CultureInfo.InvariantCulture);
        return new Dictionary<string, string?>
        {
            ["GIT_AUTHOR_DATE"] = stamp,
            ["GIT_COMMITTER_DATE"] = stamp,
        };
    }
}
