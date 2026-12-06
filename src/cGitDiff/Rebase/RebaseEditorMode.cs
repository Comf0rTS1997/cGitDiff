using System.IO;
using System.Text;
using cGitDiff.AppModes;
using cGitDiff.Core.Rebase;

namespace cGitDiff.Rebase;

/// <summary>Runs as git's editor for the todo list or a commit message: hands the file to the app that started the rebase and writes back its answer.</summary>
public abstract class RebaseEditorMode : IAppModeHandler
{
    public const int CancelledExitCode = 1;
    public const int FailedExitCode = 2;

    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly Func<string?> pipeName;
    private readonly Func<string, string, string?> fallback;

    protected RebaseEditorMode()
        : this(ReadPipeName, RebaseEditorFallback.Show)
    {
    }

    /// <summary>Lets a test choose the pipe and answer the fallback without a window.</summary>
    internal RebaseEditorMode(Func<string?> pipeName, Func<string, string, string?> fallback)
    {
        this.pipeName = pipeName;
        this.fallback = fallback;
    }

    public abstract string Switch { get; }

    /// <summary>The kind of file this editor is asked for, from RebaseEditorProtocol.</summary>
    protected abstract string Kind { get; }

    /// <summary>The title of the dialog shown when no app is waiting.</summary>
    protected abstract string FallbackTitle { get; }

    public int Run(IReadOnlyList<string> arguments)
    {
        if (arguments.Count == 0)
        {
            Console.Error.WriteLine($"{Switch}: git did not pass a file to edit.");
            return FailedExitCode;
        }

        var path = Path.GetFullPath(arguments[^1]);

        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"{Switch}: the file to edit does not exist: {path}");
            return FailedExitCode;
        }

        var content = File.ReadAllText(path, Utf8);
        var answer = Ask(path, content);

        if (answer is null)
        {
            return CancelledExitCode;
        }

        File.WriteAllText(path, answer, Utf8);
        return 0;
    }

    private static string? ReadPipeName()
    {
        return Environment.GetEnvironmentVariable(RebaseEditorProtocol.PipeVariable);
    }

    private string? Ask(string path, string content)
    {
        var pipe = pipeName();

        if (string.IsNullOrEmpty(pipe))
        {
            return fallback(FallbackTitle, content);
        }

        try
        {
            // This process has no UI thread yet, so waiting for the answer cannot deadlock.
            var response = RebaseEditorClient.ExchangeAsync(pipe, new RebaseEditorRequest(Kind, path, content), CancellationToken.None).GetAwaiter().GetResult();
            return response.Accepted ? response.Content : null;
        }
        catch (TimeoutException)
        {
            return fallback(FallbackTitle, content);
        }
    }
}
