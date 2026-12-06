using System.Diagnostics;

namespace cGitDiff.Tests.Git;

public sealed class GitPipeTests
{
    private static readonly TimeSpan Grace = TimeSpan.FromMilliseconds(150);

    [Fact]
    public async Task A_read_waits_for_data_while_the_process_still_runs()
    {
        using var exited = new CancellationTokenSource();
        var pipe = new GitPipe(new HangingStream(), exited.Token, Grace);

        ValueTask<int> read = pipe.ReadAsync(new byte[16], CancellationToken.None);
        await Task.Delay(Grace * 3);

        Assert.False(read.IsCompleted);
        await exited.CancelAsync();
        Assert.Equal(0, await read);
    }

    [Fact]
    public async Task A_read_ends_a_grace_period_after_the_process_exit_even_if_a_child_holds_the_pipe()
    {
        using var exited = new CancellationTokenSource();
        await exited.CancelAsync();
        var pipe = new GitPipe(new HangingStream(), exited.Token, Grace);
        long start = Stopwatch.GetTimestamp();

        int read = await pipe.ReadAsync(new byte[16], CancellationToken.None);

        Assert.Equal(0, read);
        Assert.True(Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task Data_that_is_already_buffered_is_still_returned_after_the_process_exit()
    {
        using var exited = new CancellationTokenSource();
        await exited.CancelAsync();
        var pipe = new GitPipe(new MemoryStream([1, 2, 3]), exited.Token, Grace);
        byte[] buffer = new byte[16];

        int first = await pipe.ReadAsync(buffer, CancellationToken.None);
        int second = await pipe.ReadAsync(buffer, CancellationToken.None);

        Assert.Equal(3, first);
        Assert.Equal(0, second);
    }

    [Fact]
    public async Task Data_the_cancelled_read_did_not_take_is_still_returned_after_the_grace_ends_the_read()
    {
        using var exited = new CancellationTokenSource();
        await exited.CancelAsync();
        var pipe = new GitPipe(new CancelWinsOnceStream([1, 2, 3]), exited.Token, TimeSpan.Zero);
        byte[] buffer = new byte[16];

        int first = await pipe.ReadAsync(buffer, CancellationToken.None);
        int second = await pipe.ReadAsync(buffer, CancellationToken.None);

        Assert.Equal(3, first);
        Assert.Equal(0, second);
    }

    [Fact]
    public async Task The_whole_output_of_a_process_that_exited_long_ago_is_read_even_with_no_grace_left()
    {
        var startInfo = new ProcessStartInfo(GitTestContext.Shared.GitEnv.GitPath, "--version") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        using Process process = Process.Start(startInfo)!;
        await process.WaitForExitAsync();
        using var exited = new CancellationTokenSource();
        await exited.CancelAsync();
        var pipe = new GitPipe(process.StandardOutput.BaseStream, exited.Token, TimeSpan.Zero);
        var received = new MemoryStream();

        await pipe.CopyToAsync(received);

        Assert.StartsWith("git version", System.Text.Encoding.UTF8.GetString(received.ToArray()), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_caller_cancel_still_throws()
    {
        using var exited = new CancellationTokenSource();
        using var caller = new CancellationTokenSource();
        var pipe = new GitPipe(new HangingStream(), exited.Token, Grace);

        ValueTask<int> read = pipe.ReadAsync(new byte[16], caller.Token);
        await caller.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await read);
    }

    [Fact]
    public async Task A_slow_consumer_loses_nothing_because_the_grace_applies_per_read()
    {
        using var exited = new CancellationTokenSource();
        await exited.CancelAsync();
        byte[] payload = Enumerable.Range(0, 200).Select(i => (byte)i).ToArray();
        var pipe = new GitPipe(new MemoryStream(payload), exited.Token, Grace);
        var received = new MemoryStream();

        byte[] buffer = new byte[64];
        int read;

        while ((read = await pipe.ReadAsync(buffer, CancellationToken.None)) > 0)
        {
            await Task.Delay(Grace * 2);
            received.Write(buffer, 0, read);
        }

        Assert.Equal(payload, received.ToArray());
    }

    // The first read is cancelled by the grace although bytes are waiting, the way an unserviced pipe read can be; the bytes stay for the next read.
    private sealed class CancelWinsOnceStream : MemoryStream
    {
        private bool cancelled;

        public CancelWinsOnceStream(byte[] data)
            : base(data)
        {
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
        {
            if (!cancelled)
            {
                cancelled = true;
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            return await base.ReadAsync(buffer, cancellationToken);
        }
    }

    private sealed class HangingStream : Stream
    {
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
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
