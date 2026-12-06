using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace cGitDiff.Tests.App;

/// <summary>Owns the single WPF application a process may have, with the app's resources, on a dedicated STA thread that pumps messages.</summary>
public sealed class WpfAppFixture : IDisposable
{
    private const string ThreadName = "WPF test dispatcher";
    private const double PinnedScale = 1;

    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(30);

    private readonly Thread thread;
    private readonly ManualResetEventSlim started = new(false);
    private readonly Lock gate = new();
    private readonly List<Exception> unhandledExceptions = [];
    private Dispatcher? startedDispatcher;
    private Exception? startupFailure;

    public WpfAppFixture()
    {
        thread = new Thread(RunDispatcher) { IsBackground = true, Name = ThreadName };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!started.Wait(StartTimeout))
        {
            throw new TimeoutException("The WPF test application did not start in time.");
        }

        if (startupFailure is not null)
        {
            throw new InvalidOperationException("The WPF test application could not start.", startupFailure);
        }

        Dispatcher = startedDispatcher!;
    }

    public Dispatcher Dispatcher { get; }

    public Task RunAsync(Func<Task> action) => Dispatcher.InvokeAsync(action).Task.Unwrap();

    public Task<T> RunAsync<T>(Func<T> action) => Dispatcher.InvokeAsync(action).Task;

    public Task<T> RunTaskAsync<T>(Func<Task<T>> action) => Dispatcher.InvokeAsync(action).Task.Unwrap();

    public Task RunAsync(Action action) => Dispatcher.InvokeAsync(action).Task;

    /// <summary>Returns and clears the exceptions that escaped to the dispatcher since the last call.</summary>
    public IReadOnlyList<Exception> TakeUnhandledExceptions()
    {
        lock (gate)
        {
            var taken = unhandledExceptions.ToArray();
            unhandledExceptions.Clear();
            return taken;
        }
    }

    public void Dispose()
    {
        Dispatcher.InvokeShutdown();
        thread.Join(ShutdownTimeout);
    }

    private void RunDispatcher()
    {
        try
        {
            // WPF keeps the first DPI set in the process as the default of every visual made later, so 100 % is set before any test builds one.
            VisualTreeHelper.SetRootDpi(new DrawingVisual(), new DpiScale(PinnedScale, PinnedScale));

            // Not the real App, whose constructor queues the whole startup for the first pump; its resources are the real ones read from App.xaml.
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            AppResourcesLoader.MergeInto(app.Resources);
            app.DispatcherUnhandledException += OnDispatcherUnhandledException;
            startedDispatcher = Dispatcher.CurrentDispatcher;
        }
        catch (Exception exception)
        {
            // Handed to the constructor, which rethrows it on the test thread.
            startupFailure = exception;
            return;
        }
        finally
        {
            started.Set();
        }

        Dispatcher.Run();
    }

    // Recorded rather than left to crash the test host; every test asserts the list stays empty.
    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        lock (gate)
        {
            unhandledExceptions.Add(e.Exception);
        }

        e.Handled = true;
    }
}

/// <summary>Tests that need the WPF application share one dispatcher thread and never run in parallel, nor beside a perf test, which is why they join the perf collection.</summary>
public static class WpfCollection
{
    public const string Name = PerfCollection.Name;
}