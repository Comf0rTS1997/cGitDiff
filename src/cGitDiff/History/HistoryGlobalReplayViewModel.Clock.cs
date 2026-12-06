using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.History;

namespace cGitDiff.History;

public sealed partial class HistoryGlobalReplayViewModel
{
    private const double PageFraction = 0.1;
    private const double WholeSpan = 1;

    // A stall of the UI thread must not make the replay leap over years when it comes back.
    private static readonly TimeSpan LongestStep = TimeSpan.FromMilliseconds(250);

    private long lastTick;
    private int tickPending;
    private bool isScrubbing;

    [RelayCommand(CanExecute = nameof(IsReady))]
    private void PlayPause()
    {
        switch (state)
        {
            case HistoryGlobalReplayState.Playing:
                StopTimer();
                SetState(HistoryGlobalReplayState.Paused);
                owner.UpdateReplayFrame(TimeSpan.Zero, false);
                break;
            case HistoryGlobalReplayState.Paused:
                Resume();
                break;
            case HistoryGlobalReplayState.Ended:
                Restart();
                break;
        }
    }

    /// <summary>Jumps to a place in the replay span, from 0 to 1; a replay that plays keeps playing, and the end stops it.</summary>
    public void Seek(double fraction)
    {
        SeekTo(fraction);
        OnPropertyChanged(nameof(Position));
    }

    /// <summary>Moves by a fraction of the span without announcing the position, for the bar that asked for it and already shows it.</summary>
    private void SeekTo(double fraction)
    {
        if (!IsReady || plan is not { } current)
        {
            return;
        }

        position = Math.Clamp(fraction, 0, WholeSpan);
        replaySeconds = current.StartSeconds + (long)Math.Round(position * (current.EndSeconds - current.StartSeconds));
        ArriveAt(current.CountAt(replaySeconds));
    }

    /// <summary>Moves by whole commits and pauses there, as the arrow keys do.</summary>
    public void Step(int direction)
    {
        if (!IsReady || plan is not { } current)
        {
            return;
        }

        int target = Math.Clamp(count + direction, 0, total);
        replaySeconds = target == 0 ? current.StartSeconds : current.SecondsAt(target - 1);

        if (state == HistoryGlobalReplayState.Playing)
        {
            StopTimer();
            SetState(HistoryGlobalReplayState.Paused);
        }

        ArriveAt(target);
        RefreshPosition();
    }

    /// <summary>Moves a tenth of the span, as PageUp and PageDown do.</summary>
    public void PageStep(int direction)
    {
        Seek(position + (direction * PageFraction));
    }

    /// <summary>The thumb is held: the clock stands still so it cannot pull the thumb away.</summary>
    public void BeginScrub()
    {
        isScrubbing = true;
    }

    public void EndScrub()
    {
        isScrubbing = false;
        lastTick = time.GetTimestamp();
    }

    private void Resume()
    {
        SetState(HistoryGlobalReplayState.Playing);
        owner.ResumeReplayFollow(false);
        StartTimer();
    }

    private void Restart()
    {
        if (plan is not { } current)
        {
            return;
        }

        replaySeconds = current.StartSeconds;
        SetState(HistoryGlobalReplayState.Playing);
        ShowCount(0);
        RefreshPosition();
        owner.ResumeReplayFollow(true);
        StartTimer();
    }

    private void End()
    {
        StopTimer();
        SetState(HistoryGlobalReplayState.Ended);
        owner.ReplayEnded();
    }

    private void StartTimer()
    {
        StopTimer();
        lastTick = time.GetTimestamp();
        timer = time.CreateTimer(OnTimer, null, TickInterval, TickInterval);
    }

    private void StopTimer()
    {
        timer?.Dispose();
        timer = null;
    }

    private void OnTimer(object? token)
    {
        if (Interlocked.Exchange(ref tickPending, 1) == 0)
        {
            dispatcher.Post(Tick);
        }
    }

    private void Tick()
    {
        Volatile.Write(ref tickPending, 0);

        if (isDisposed || state != HistoryGlobalReplayState.Playing || plan is not { } current)
        {
            return;
        }

        TimeSpan elapsed = TimeSpan.FromTicks(Math.Min(time.GetElapsedTime(lastTick).Ticks, LongestStep.Ticks));
        lastTick = time.GetTimestamp();

        if (isScrubbing)
        {
            return;
        }

        replaySeconds = HistoryGlobalReplayClock.Advance(current, replaySeconds, elapsed, speed);
        ShowCount(current.CountAt(replaySeconds));
        RefreshPosition();

        owner.UpdateReplayFrame(elapsed, true);

        if (count >= total)
        {
            End();
        }
    }

    private void ArriveAt(int shown)
    {
        ShowCount(shown);

        if (shown < total && state == HistoryGlobalReplayState.Ended)
        {
            SetState(HistoryGlobalReplayState.Paused);
        }

        owner.UpdateReplayFrame(TimeSpan.Zero, false);

        if (shown < total)
        {
            return;
        }

        if (state == HistoryGlobalReplayState.Ended)
        {
            owner.ReplayEnded();
            return;
        }

        End();
    }

    private void ShowCount(int shown)
    {
        bool changed = shown != count || owner.Reveal is null;
        count = shown;

        if (changed && plan is { } current)
        {
            owner.ApplyReveal(new HistoryGlobalReveal(current, shown));
        }

        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(PositionText));
    }

    private void RefreshPosition()
    {
        if (plan is not { } current)
        {
            return;
        }

        long span = current.EndSeconds - current.StartSeconds;
        position = span <= 0 ? (count >= total ? WholeSpan : 0) : Math.Clamp((double)(replaySeconds - current.StartSeconds) / span, 0, WholeSpan);
        OnPropertyChanged(nameof(Position));
    }
}
