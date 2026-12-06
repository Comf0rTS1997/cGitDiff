using System.Diagnostics;
using System.Text;
using System.Windows;

namespace cGitDiff.Tests.App;

/// <summary>Collects WPF data binding, resource and markup diagnostics at warning level or worse.</summary>
public sealed class AppTraceCollector : TraceListener
{
    private readonly Lock gate = new();
    private readonly List<string> messages = [];
    private readonly StringBuilder pending = new();

    private AppTraceCollector()
    {
    }

    public IReadOnlyList<string> Messages
    {
        get
        {
            lock (gate)
            {
                return messages.ToArray();
            }
        }
    }

    private static IEnumerable<TraceSource> Sources =>
    [
        PresentationTraceSources.DataBindingSource,
        PresentationTraceSources.ResourceDictionarySource,
        PresentationTraceSources.MarkupSource,
    ];

    public static AppTraceCollector Start()
    {
        var collector = new AppTraceCollector();

        // Refresh turns WPF tracing on without a debugger and resets levels, so levels are set after it.
        PresentationTraceSources.Refresh();
        foreach (var source in Sources)
        {
            source.Listeners.Add(collector);
            source.Switch.Level = SourceLevels.Warning;
        }

        return collector;
    }

    public override void Write(string? message)
    {
        lock (gate)
        {
            pending.Append(message);
        }
    }

    public override void WriteLine(string? message)
    {
        lock (gate)
        {
            pending.Append(message);
            messages.Add(pending.ToString());
            pending.Clear();
        }
    }

    protected override void Dispose(bool disposing)
    {
        foreach (var source in Sources)
        {
            source.Listeners.Remove(this);
            source.Switch.Level = SourceLevels.Off;
        }

        base.Dispose(disposing);
    }
}