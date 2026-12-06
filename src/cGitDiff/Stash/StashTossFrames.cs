using System.Windows.Media;

namespace cGitDiff.Stash;

/// <summary>Calls back once per rendered frame while it runs, so a test can step the animation by hand instead.</summary>
internal interface IStashTossFrames
{
    bool IsRunning { get; }

    void Start(Action<TimeSpan> onFrame);

    void Stop();
}

/// <summary>The frames of the window's own rendering pass.</summary>
internal sealed class StashTossRenderingFrames : IStashTossFrames
{
    private Action<TimeSpan>? onFrame;
    private TimeSpan lastTime = TimeSpan.MinValue;

    public bool IsRunning => onFrame is not null;

    public void Start(Action<TimeSpan> onFrame)
    {
        if (IsRunning)
        {
            this.onFrame = onFrame;
            return;
        }

        this.onFrame = onFrame;
        lastTime = TimeSpan.MinValue;
        CompositionTarget.Rendering += OnRendering;
    }

    public void Stop()
    {
        CompositionTarget.Rendering -= OnRendering;
        onFrame = null;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        TimeSpan time = ((RenderingEventArgs)e).RenderingTime;

        // The pass can report the same frame twice, which would step the animation by nothing.
        if (time == lastTime)
        {
            return;
        }

        lastTime = time;
        onFrame?.Invoke(time);
    }
}
