using System.IO.Pipes;
using System.Text;

namespace cGitDiff.Core.Rebase;

/// <summary>The side of the handshake inside the running app: answers each editor process git starts, one at a time.</summary>
public sealed class RebaseEditorServer : IAsyncDisposable
{
    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly Func<RebaseEditorRequest, CancellationToken, Task<RebaseEditorResponse>> handler;
    private readonly CancellationTokenSource stop = new();
    private Task? loop;

    public RebaseEditorServer(string pipeName, Func<RebaseEditorRequest, CancellationToken, Task<RebaseEditorResponse>> handler)
    {
        PipeName = pipeName;
        this.handler = handler;
    }

    public string PipeName { get; }

    /// <summary>The exception that made the server answer a request as cancelled; null when every request was answered normally.</summary>
    public Exception? Failure { get; private set; }

    /// <summary>Starts listening; the first pipe instance exists when this returns, so a client that connects right away finds it.</summary>
    public void Start()
    {
        var first = CreatePipe();
        loop = Task.Run(() => RunAsync(first, stop.Token));
    }

    public async ValueTask DisposeAsync()
    {
        await stop.CancelAsync().ConfigureAwait(false);

        if (loop is not null)
        {
            await loop.ConfigureAwait(false);
        }

        stop.Dispose();
    }

    private NamedPipeServerStream CreatePipe()
    {
        return new NamedPipeServerStream(
            PipeName,
            PipeDirection.InOut,
            NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
    }

    private async Task RunAsync(NamedPipeServerStream listening, CancellationToken cancellationToken)
    {
        while (true)
        {
            try
            {
                await listening.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                await listening.DisposeAsync().ConfigureAwait(false);
                return;
            }

            var connected = listening;
            listening = CreatePipe();

            await using (connected.ConfigureAwait(false))
            {
                await AnswerAsync(connected, cancellationToken).ConfigureAwait(false);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                await listening.DisposeAsync().ConfigureAwait(false);
                return;
            }
        }
    }

    private async Task AnswerAsync(NamedPipeServerStream pipe, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(pipe, Utf8, false, leaveOpen: true);
        using var writer = new StreamWriter(pipe, Utf8, leaveOpen: true) { AutoFlush = true };
        RebaseEditorResponse response;

        try
        {
            var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) ?? throw new IOException("The editor closed the connection without a request.");
            response = await handler(RebaseEditorProtocol.Deserialize<RebaseEditorRequest>(line), cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception)
        {
            // Boundary: the handler runs app UI code, so any failure is kept in Failure for the owner to rethrow.
            Failure = exception;
            response = new RebaseEditorResponse(false, string.Empty);
        }

        await writer.WriteLineAsync(RebaseEditorProtocol.Serialize(response).AsMemory(), cancellationToken).ConfigureAwait(false);
    }
}
