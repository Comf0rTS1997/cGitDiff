using System.Buffers;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace cGitDiff.Core.Git;

public sealed partial class GitRunner
{
    /// <summary>What is left to know once a git process has exited and its pipes are drained.</summary>
    private readonly record struct ProcessExit(int ExitCode, string Stderr, TimeSpan Duration, IOException? StdinError);

    /// <summary>One running git process with stderr and stdin pumped on the side; a cancel kills the whole tree only for requests that allow it.</summary>
    private sealed class RunningProcess : IAsyncDisposable
    {
        private const int StderrBufferSize = 4096;
        private const int StderrTextLimit = 1024 * 1024;

        private static readonly TimeSpan PipeDrainGrace = TimeSpan.FromSeconds(2);
        private static readonly UTF8Encoding Utf8 = new(false);

        private readonly Process process;
        private readonly bool killOnCancel;
        private readonly CancellationTokenSource exited = new();
        private readonly Task exitWatch;
        private readonly Task<string> stderrTask;
        private readonly Task<IOException?> stdinTask;
        private readonly CancellationTokenRegistration cancellation;
        private readonly long startTimestamp = Stopwatch.GetTimestamp();
        private Task? killTask;

        private RunningProcess(Process process, GitRequest request, CancellationToken cancellationToken)
        {
            this.process = process;
            killOnCancel = request.CancelKillsProcess;
            exitWatch = WatchExitAsync();
            Stdout = new GitPipe(process.StandardOutput.BaseStream, exited.Token, PipeDrainGrace);
            stderrTask = PumpStderrAsync(new GitPipe(process.StandardError.BaseStream, exited.Token, PipeDrainGrace), request.Progress);
            stdinTask = WriteStdinAsync(process.StandardInput.BaseStream, request.Stdin);
            cancellation = killOnCancel ? cancellationToken.Register(QueueKill) : default;
        }

        public Stream Stdout { get; }

        public static RunningProcess Start(ProcessStartInfo startInfo, GitRequest request, CancellationToken cancellationToken)
        {
            var process = new Process { StartInfo = startInfo };

            try
            {
                process.Start();
            }
            catch (Win32Exception ex)
            {
                process.Dispose();
                throw new GitError(request.Args, GitError.NotStartedExitCode, ex.Message, $"Could not start git: {ex.Message}");
            }

            return new RunningProcess(process, request, cancellationToken);
        }

        public async Task<ProcessExit> CompleteAsync(CancellationToken cancellationToken)
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            string stderr = await stderrTask.ConfigureAwait(false);
            IOException? stdinError = await stdinTask.ConfigureAwait(false);
            return new ProcessExit(process.ExitCode, stderr, Stopwatch.GetElapsedTime(startTimestamp), stdinError);
        }

        public async ValueTask DisposeAsync()
        {
            cancellation.Dispose();

            if (killOnCancel && !process.HasExited)
            {
                TryKillTree();
            }

            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            await exitWatch.ConfigureAwait(false);
            await Task.WhenAll(stderrTask, stdinTask, Volatile.Read(ref killTask) ?? Task.CompletedTask).ConfigureAwait(false);
            exited.Dispose();
            process.Dispose();
        }

        private static async Task<IOException?> WriteStdinAsync(Stream stdin, byte[]? data)
        {
            try
            {
                if (data is { Length: > 0 })
                {
                    await stdin.WriteAsync(data).ConfigureAwait(false);
                }

                return null;
            }
            catch (IOException ex)
            {
                return ex;
            }
            finally
            {
                await stdin.DisposeAsync().ConfigureAwait(false);
            }
        }

        private static async Task<string> PumpStderrAsync(Stream pipe, IProgress<GitProgress>? progress)
        {
            using var reader = new StreamReader(pipe, Utf8);
            var text = new StringBuilder();
            var line = new StringBuilder();
            char[] buffer = ArrayPool<char>.Shared.Rent(StderrBufferSize);

            try
            {
                int read;

                while ((read = await reader.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) > 0)
                {
                    for (int i = 0; i < read; i++)
                    {
                        AppendChar(buffer[i], line, text, progress);
                    }
                }

                FlushLine(line, text, progress);
                return text.ToString();
            }
            finally
            {
                ArrayPool<char>.Shared.Return(buffer);
            }
        }

        private static void AppendChar(char c, StringBuilder line, StringBuilder text, IProgress<GitProgress>? progress)
        {
            if (c is '\r' or '\n')
            {
                FlushLine(line, text, progress);
                return;
            }

            line.Append(c);
        }

        private static void FlushLine(StringBuilder line, StringBuilder text, IProgress<GitProgress>? progress)
        {
            if (line.Length == 0)
            {
                return;
            }

            string value = line.ToString();
            line.Clear();

            if (progress is not null && GitProgressParser.TryParse(value, out GitProgress parsed))
            {
                progress.Report(parsed);
                return;
            }

            if (text.Length < StderrTextLimit)
            {
                text.Append(value).Append('\n');
            }
        }

        private async Task WatchExitAsync()
        {
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            await exited.CancelAsync().ConfigureAwait(false);
        }

        // The tree snapshot behind Kill takes tens of milliseconds, so the cancelling thread must not pay for it.
        private void QueueKill()
        {
            Volatile.Write(ref killTask, Task.Run(TryKillTree));
        }

        private bool TryKillTree()
        {
            return GitProcessKill.TryKill(() => process.Kill(entireProcessTree: true), process.WaitForExit);
        }
    }
}
