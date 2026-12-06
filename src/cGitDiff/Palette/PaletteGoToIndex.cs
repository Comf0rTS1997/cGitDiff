using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Workspace;

namespace cGitDiff.Palette;

/// <summary>The names the Go to list searches; kept as plain strings so a search never touches git.</summary>
public sealed record PaletteGoToData(
    IReadOnlyList<string> Files,
    IReadOnlyList<string> Branches,
    IReadOnlyList<string> RemoteBranches,
    IReadOnlyList<string> Tags)
{
    public static PaletteGoToData Empty { get; } = new([], [], [], []);
}

/// <summary>One per window; reads the tracked files once per change of the repository and the refs on each use.</summary>
public sealed class PaletteGoToIndex : IDisposable
{
    private const char PathTerminator = '\0';
    private const RepoChangeFlags FileListFlags = RepoChangeFlags.Index | RepoChangeFlags.Refs;

    private readonly IWorkspace workspace;
    private readonly IGitClientFactory clients;
    private readonly IRepoRefService refs;
    private readonly CancellationTokenSource shutdown = new();
    private Task<IReadOnlyList<string>>? files;

    public PaletteGoToIndex(IWorkspace workspace, IGitClientFactory clients, IRepoRefService refs)
    {
        this.workspace = workspace;
        this.clients = clients;
        this.refs = refs;
        workspace.FocusChanged += OnFocusChanged;
        workspace.RepositoryChanged += OnRepositoryChanged;
    }

    /// <summary>The tracked files of HEAD and the refs of the focused worktree; empty without a repository.</summary>
    public async Task<PaletteGoToData> LoadAsync(CancellationToken cancellationToken)
    {
        var repo = workspace.Repo;
        if (repo is null)
        {
            return PaletteGoToData.Empty;
        }

        var refsTask = refs.GetRefsAsync(repo, cancellationToken);
        var read = files ??= ReadFilesAsync(repo);
        var list = await WaitForFilesAsync(read, cancellationToken);
        var all = await refsTask;
        return new PaletteGoToData(
            list,
            all.Branches.Select(branch => branch.Name).ToList(),
            all.RemoteBranches.Select(branch => branch.Name).ToList(),
            all.Tags.Select(tag => tag.Name).ToList());
    }

    public void Dispose()
    {
        workspace.FocusChanged -= OnFocusChanged;
        workspace.RepositoryChanged -= OnRepositoryChanged;
        shutdown.Cancel();
        shutdown.Dispose();
    }

    // A read that failed must not stay cached, or the list would stay broken until the next change of the index.
    private async Task<IReadOnlyList<string>> WaitForFilesAsync(Task<IReadOnlyList<string>> read, CancellationToken cancellationToken)
    {
        try
        {
            return await read.WaitAsync(cancellationToken);
        }
        catch (Exception) when (read.IsFaulted)
        {
            if (ReferenceEquals(files, read))
            {
                files = null;
            }

            throw;
        }
    }

    private async Task<IReadOnlyList<string>> ReadFilesAsync(RepoContext repo)
    {
        var result = await clients.For(repo).RunAsync(repo.ReadRequest("ls-files", "-z"), shutdown.Token);
        return result.StdoutText.Split(PathTerminator, StringSplitOptions.RemoveEmptyEntries);
    }

    private void OnFocusChanged(object? sender, EventArgs e)
    {
        files = null;
    }

    private void OnRepositoryChanged(object? sender, RepoChangedEventArgs e)
    {
        if ((e.Flags & FileListFlags) != 0)
        {
            files = null;
        }
    }
}
