namespace cGitDiff.Core.Git;

/// <summary>A read-only view of a process pipe that ends a grace period after the process exits, so a child that inherited the pipe cannot hold a git call open.</summary>
internal sealed class GitPipe : Stream
{
    private readonly Stream inner;
    private readonly CancellationToken exited;
    private readonly TimeSpan grace;

    public GitPipe(Stream inner, CancellationToken exited, TimeSpan grace)
    {
        this.inner = inner;
        this.exited = exited;
        this.grace = grace;
    }

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        using var read = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using CancellationTokenRegistration afterExit = exited.Register(() => read.CancelAfter(grace));

        try
        {
            return await inner.ReadAsync(buffer, read.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (read.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            // The grace can cancel a read that bytes were waiting for, and they stay in the pipe, so the pipe is only over once none are left.
            return GitPipePeek.HasBufferedBytes(inner) ? await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false) : 0;
        }
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException("A git pipe is only read asynchronously.");
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
    }

    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }
}
