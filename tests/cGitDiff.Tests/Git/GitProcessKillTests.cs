using System.ComponentModel;
using System.Diagnostics;

namespace cGitDiff.Tests.Git;

/// <summary>A kill that loses the race with the exit of the process is not an error, and any other kill failure still is.</summary>
public sealed class GitProcessKillTests : IDisposable
{
    private const int AccessDenied = 5;
    private const int FileNotFound = 2;
    private const int StressAttempts = 40;
    private const int StressJitterMilliseconds = 8;

    private static readonly TimeSpan StillRunningWait = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ExitWait = TimeSpan.FromSeconds(30);
    private static readonly Func<TimeSpan, bool> Exited = _ => true;
    private static readonly Func<TimeSpan, bool> StillRunning = _ => false;
    private static readonly Action Kill = KillNothing;

    private readonly GitTestContext context = new();
    private readonly TempRepo repo;

    public GitProcessKillTests()
    {
        repo = TempRepo.Init(context);
    }

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public void Killing_a_process_that_already_exited_does_not_throw()
    {
        using Process process = Process.Start(new ProcessStartInfo(context.GitEnv.GitPath, "--version") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
        process.WaitForExit();

        Exception? thrown = Record.Exception(() => GitProcessKill.TryKill(() => process.Kill(entireProcessTree: true), process.WaitForExit));

        Assert.Null(thrown);
    }

    [Fact]
    public void A_tree_kill_that_could_not_stop_every_exiting_process_is_not_an_error()
    {
        var race = new AggregateException(
            "Not all processes in process tree could be terminated.",
            new Win32Exception(AccessDenied),
            new InvalidOperationException("The process has exited."));

        bool killed = GitProcessKill.TryKill(() => throw race, Exited);

        Assert.False(killed);
    }

    [Fact]
    public void An_access_denied_on_a_process_that_is_exiting_is_not_an_error()
    {
        Assert.False(GitProcessKill.TryKill(() => throw new Win32Exception(AccessDenied), Exited));
    }

    [Fact]
    public void A_kill_that_succeeds_says_so()
    {
        Assert.True(GitProcessKill.TryKill(Kill, StillRunning));
    }

    [Fact]
    public void A_nested_aggregate_of_races_is_still_a_race()
    {
        var nested = new AggregateException(new AggregateException(new Win32Exception(AccessDenied)), new InvalidOperationException());

        Assert.False(GitProcessKill.TryKill(() => throw nested, Exited));
    }

    [Fact]
    public void An_aggregate_that_holds_anything_else_fails_loud()
    {
        var failure = new AggregateException(new Win32Exception(AccessDenied), new ArgumentException("not a race"));

        AggregateException thrown = Assert.Throws<AggregateException>(() => GitProcessKill.TryKill(() => throw failure, Exited));

        Assert.Same(failure, thrown);
    }

    [Fact]
    public void A_native_error_other_than_access_denied_fails_loud()
    {
        Assert.Throws<Win32Exception>(() => GitProcessKill.TryKill(() => throw new Win32Exception(FileNotFound), Exited));
    }

    [Fact]
    public void An_unrelated_exception_fails_loud()
    {
        Assert.Throws<NotSupportedException>(() => GitProcessKill.TryKill(() => throw new NotSupportedException(), Exited));
    }

    [Fact]
    public void An_access_denied_on_a_process_that_keeps_running_fails_loud()
    {
        var denied = new Win32Exception(AccessDenied);

        Win32Exception thrown = Assert.Throws<Win32Exception>(() => GitProcessKill.TryKill(() => throw denied, StillRunning));

        Assert.Same(denied, thrown);
    }

    [Fact]
    public void An_invalid_operation_on_a_process_that_keeps_running_fails_loud()
    {
        Assert.Throws<InvalidOperationException>(() => GitProcessKill.TryKill(() => throw new InvalidOperationException("odd"), StillRunning));
    }

    [Fact]
    public void A_failed_tree_kill_waits_for_the_exit_for_the_named_time_before_it_gives_up()
    {
        TimeSpan asked = TimeSpan.Zero;
        var race = new AggregateException(new Win32Exception(AccessDenied));

        Assert.Throws<AggregateException>(() => GitProcessKill.TryKill(() => throw race, wait =>
        {
            asked = wait;
            return false;
        }));

        Assert.Equal(GitProcessKill.ExitConfirmTimeout, asked);
    }

    [Fact]
    public void A_kill_that_succeeds_does_not_ask_whether_the_process_exited()
    {
        bool asked = false;

        GitProcessKill.TryKill(Kill, _ => asked = true);

        Assert.False(asked);
    }

    [Fact]
    public void An_access_denied_on_a_real_process_that_is_still_running_fails_loud_and_the_process_can_still_be_killed()
    {
        using Process process = Process.Start(new ProcessStartInfo(context.GitEnv.GitPath, "-c \"alias.slow=!sleep 30\" slow") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = repo.Path })!;

        try
        {
            Assert.Throws<Win32Exception>(() => GitProcessKill.TryKill(() => throw new Win32Exception(AccessDenied), _ => process.WaitForExit(StillRunningWait)));

            Assert.False(process.HasExited);
        }
        finally
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
        }
    }

    [Fact]
    public void A_kill_that_lost_the_race_to_a_real_exit_is_confirmed_by_the_exit()
    {
        using Process process = Process.Start(new ProcessStartInfo(context.GitEnv.GitPath, "--version") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;

        bool killed = GitProcessKill.TryKill(() => throw new Win32Exception(AccessDenied), _ => process.WaitForExit(ExitWait));

        Assert.False(killed);
    }

    [Fact]
    public async Task Cancelling_a_read_at_every_moment_surfaces_only_a_cancel_or_the_result()
    {
        int finished = 0;
        int cancelled = 0;

        for (int attempt = 0; attempt < StressAttempts; attempt++)
        {
            using var cts = new CancellationTokenSource();
            cts.CancelAfter(TimeSpan.FromMilliseconds(attempt % StressJitterMilliseconds));

            try
            {
                await context.Runner.ExecuteAsync(repo.ReadRequestFor("--version"), cts.Token);
                finished++;
            }
            catch (OperationCanceledException)
            {
                cancelled++;
            }
        }

        // Any other exception would have ended the loop, so every attempt either finished or reported a cancel.
        Assert.Equal(StressAttempts, finished + cancelled);
    }

    private static void KillNothing()
    {
    }
}
