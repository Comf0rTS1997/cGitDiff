using System.ComponentModel;
using System.Text;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Lfs;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.Diff;
using cGitDiff.Operations;
using cGitDiff.Platform;
using cGitDiff.Safety;
using cGitDiff.Settings;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Diff;

/// <summary>Hands out the queued diff for each request and records the options it was asked with.</summary>
internal sealed class FakeDiffService : IDiffService
{
    public List<(DiffTarget Target, string Path, string? OldPath, DiffOptions Options)> Requests { get; } = [];

    public Func<DiffOptions, CancellationToken, Task<DiffFile>>? Responder { get; set; }

    public DiffFile? Response { get; set; }

    public Task<IReadOnlyList<DiffFileChange>> GetChangesAsync(RepoContext repo, DiffTarget target, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<DiffFileChange>>([]);
    }

    public Task<DiffFile> GetFileDiffAsync(RepoContext repo, DiffTarget target, string path, DiffOptions options, CancellationToken cancellationToken)
    {
        Requests.Add((target, path, null, options));
        return Responder is not null ? Responder(options, cancellationToken) : Task.FromResult(Response!);
    }

    public Task<DiffFile> GetFileDiffAsync(RepoContext repo, DiffTarget target, string path, string? oldPath, DiffOptions options, CancellationToken cancellationToken)
    {
        Requests.Add((target, path, oldPath, options));
        return Responder is not null ? Responder(options, cancellationToken) : Task.FromResult(Response!);
    }

    public Task<byte[]> GetBlobAsync(RepoContext repo, string rev, string path, CancellationToken cancellationToken)
    {
        return Task.FromResult(Array.Empty<byte>());
    }
}

internal sealed class FakeContentReader : IDiffContentReader
{
    public Dictionary<DiffSide, byte[]> Sides { get; } = [];

    public int Reads { get; private set; }

    /// <summary>Runs in place of the plain read, so a test can hold a read open or make it fail.</summary>
    public Func<DiffSide, string, CancellationToken, Task<byte[]>>? Responder { get; set; }

    public Task<byte[]> ReadSideAsync(RepoContext repo, DiffTarget target, DiffSide side, string path, CancellationToken cancellationToken)
    {
        Reads++;
        return Responder is not null ? Responder(side, path, cancellationToken) : Task.FromResult(Sides.GetValueOrDefault(side, []));
    }
}

internal sealed class FakeLfsMarks : ILfsMarkProvider
{
    public LfsMark? Mark { get; set; }

    public Task<IReadOnlyDictionary<string, LfsMark>> GetMarksAsync(RepoContext repo, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<string, LfsMark> marks = Mark is null ? new Dictionary<string, LfsMark>() : new Dictionary<string, LfsMark> { [paths[0]] = Mark };
        return Task.FromResult(marks);
    }
}

/// <summary>Records every question and answers it the way the test says.</summary>
internal sealed class RecordingSafetyGuard : ISafetyGuard
{
    public bool Answer { get; set; } = true;

    public Action? OnAsked { get; set; }

    public List<(SafetyAction Action, DangerDialogRequest Request)> Asked { get; } = [];

    public bool IsProtectedBranch(string branchName)
    {
        return false;
    }

    public Task<bool> ConfirmProtectedBranchAsync(string branchName, string actionText)
    {
        return Task.FromResult(true);
    }

    public Task<bool> ConfirmDestructiveAsync(SafetyAction action, DangerDialogRequest request)
    {
        Asked.Add((action, request));
        OnAsked?.Invoke();
        return Task.FromResult(Answer);
    }
}

internal sealed class FakeFileDialogs : IPlatformFileDialogService
{
    public string? SaveAs { get; set; }

    public string? PickFolder(string title)
    {
        return null;
    }

    public string? PickFileToOpen(string title, string filter)
    {
        return null;
    }

    public string? PickFileToSave(string title, string suggestedName, string filter)
    {
        return SaveAs;
    }
}

internal sealed class FakeLauncher : IPlatformExternalLauncher
{
    public List<string> Opened { get; } = [];

    public void ShowInExplorer(string path)
    {
    }

    public void OpenFolder(string folder)
    {
    }

    public void OpenTerminal(string folder)
    {
    }

    public void OpenFile(string path)
    {
        Opened.Add(path);
    }

    public bool TryOpenUri(Uri uri)
    {
        return false;
    }
}

internal sealed class FakeOperations : IOperationRunner
{
    public event PropertyChangedEventHandler? PropertyChanged
    {
        add
        {
        }

        remove
        {
        }
    }

    public OperationState? Current => null;

    public List<string> Labels { get; } = [];

    public async Task<OperationRunResult<T>> RunAsync<T>(OperationRequest<T> request)
    {
        Labels.Add(request.Label);

        try
        {
            T value = await request.Run(new Progress<cGitDiff.Core.Git.GitProgress>(), CancellationToken.None);
            return OperationRunResult<T>.Success(value);
        }
        catch (Exception error)
        {
            // Like the real runner, a failed operation comes back as a result and is never thrown.
            return OperationRunResult<T>.Failure(error);
        }
    }
}

/// <summary>The sample diffs of the view model tests, in the shape real git prints them.</summary>
internal static class DiffSamples
{
    public const string Path = "f.txt";

    public const int TotalLines = 50;

    public static DiffFile TwoHunks()
    {
        string text = DiffTestKit.Join(
            "diff --git a/f.txt b/f.txt",
            "index 1111111..2222222 100644",
            "--- a/f.txt",
            "+++ b/f.txt",
            "@@ -1,3 +1,3 @@",
            " line 1",
            "-line 2",
            "+LINE 2",
            " line 3",
            "@@ -39,3 +39,3 @@",
            " line 39",
            "-line 40",
            "+LINE 40",
            " line 41");
        return DiffGitParser.Parse(Encoding.UTF8.GetBytes(text)).Single();
    }

    public static byte[] NewSideContent()
    {
        string text = string.Concat(Enumerable.Range(1, TotalLines).Select(i => (i is 2 or 40 ? $"LINE {i}" : $"line {i}") + "\n"));
        return Encoding.UTF8.GetBytes(text);
    }

    /// <summary>A whole-file diff of a long file in which every twentieth line changed.</summary>
    public static DiffFile LargeFullContext(int fileLines)
    {
        const int Step = 20;
        var text = new StringBuilder();
        text.Append(DiffTestKit.Join("diff --git a/big.txt b/big.txt", "index 1111111..2222222 100644", "--- a/big.txt", "+++ b/big.txt"));
        text.Append(DiffTestKit.Join($"@@ -1,{fileLines} +1,{fileLines} @@"));

        for (int i = 1; i <= fileLines; i++)
        {
            text.Append(i % Step == 0
                ? DiffTestKit.Join($"-    var value{i} = Compute(first{i});", $"+    var value{i} = ComputeAll(first{i}, third);")
                : DiffTestKit.Join($"     var value{i} = Compute(first{i}); // unchanged"));
        }

        return DiffGitParser.Parse(Encoding.UTF8.GetBytes(text.ToString())).Single();
    }

    public static DiffFile Empty()
    {
        return new DiffFile(Path, null, DiffFileChangeStatus.Modified, null, null, false, false, false, false, null, null, string.Empty, []);
    }
}
