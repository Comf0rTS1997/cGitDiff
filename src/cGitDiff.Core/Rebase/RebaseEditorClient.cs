using System.IO.Pipes;
using System.Text;

namespace cGitDiff.Core.Rebase;

/// <summary>The side of the handshake that runs inside git's editor process: sends the file and waits for the app's answer.</summary>
public static class RebaseEditorClient
{
    private static readonly UTF8Encoding Utf8 = new(false);

    /// <summary>Throws TimeoutException when no app listens on the pipe, so the caller can fall back to a dialog of its own.</summary>
    public static async Task<RebaseEditorResponse> ExchangeAsync(string pipeName, RebaseEditorRequest request, CancellationToken cancellationToken)
    {
        await using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.ConnectAsync(RebaseEditorProtocol.ConnectTimeoutMilliseconds, cancellationToken).ConfigureAwait(false);
        using var writer = new StreamWriter(pipe, Utf8, leaveOpen: true) { AutoFlush = true };
        using var reader = new StreamReader(pipe, Utf8, false, leaveOpen: true);
        await writer.WriteLineAsync(RebaseEditorProtocol.Serialize(request).AsMemory(), cancellationToken).ConfigureAwait(false);
        var answer = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        return answer is null ? throw new IOException("The app closed the editor connection without an answer.") : RebaseEditorProtocol.Deserialize<RebaseEditorResponse>(answer);
    }
}
