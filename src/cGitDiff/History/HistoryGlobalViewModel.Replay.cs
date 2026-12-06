using cGitDiff.Core.History;

namespace cGitDiff.History;

public sealed partial class HistoryGlobalViewModel
{
    private const double Half = 2;
    private HistoryGlobalReveal? reveal;
    private ReplayCameraSnapshot? savedCamera;
    private bool followSuspended;
    private bool snapFollow;

    /// <summary>The replay of this map.</summary>
    public HistoryGlobalReplayViewModel Replay { get; }

    /// <summary>The commits a replay shows right now, or null while the map shows everything.</summary>
    public HistoryGlobalReveal? Reveal => reveal;

    /// <summary>True from the moment a replay starts until it quits.</summary>
    public bool IsReplaying => Replay.IsOpen;

    /// <summary>The layout a replay may run on: a complete, loaded one that has commits.</summary>
    internal HistoryGlobalLayout? ReplayLayout => ReplayUnavailableReason is null ? layout : null;

    /// <summary>Why no replay can start now, or null when one can.</summary>
    internal string? ReplayUnavailableReason
    {
        get
        {
            if (HasLoadError)
            {
                return HistoryGlobalReplayViewModel.ErrorReason;
            }

            if (IsLoading || layout is { IsComplete: false })
            {
                return HistoryGlobalReplayViewModel.LoadingReason;
            }

            return layout is null || layout.RowCount == 0 || IsEmpty ? HistoryGlobalReplayViewModel.EmptyReason : null;
        }
    }

    internal CancellationToken LifetimeToken => lifetime.Token;

    partial void OnIsLoadingChanged(bool value)
    {
        Replay.RefreshAvailability();
    }

    partial void OnIsEmptyChanged(bool value)
    {
        Replay.RefreshAvailability();
    }

    partial void OnLoadErrorChanged(string? value)
    {
        Replay.RefreshAvailability();
    }

    internal void ReplayEntering()
    {
        savedCamera = new ReplayCameraSnapshot(Camera.Zoom, Camera.WorldX(Camera.ViewWidth / Half), Camera.WorldY(Camera.ViewHeight / Half), Camera.IsFit);
        followSuspended = false;
        snapFollow = true;
        ForgetReplayTooltip();
        OnPropertyChanged(nameof(IsReplaying));
        RaiseSelectionChanged();
    }

    internal void ReplayLeft()
    {
        ApplyReveal(null);
        ForgetReplayTooltip();
        RestoreCamera();
        OnPropertyChanged(nameof(IsReplaying));
        RaiseSelectionChanged();
    }

    internal void ReplayEnded()
    {
        ForgetReplayTooltip();
    }

    internal void ApplyReveal(HistoryGlobalReveal? value)
    {
        reveal = value;
        OnPropertyChanged(nameof(Reveal));
        CameraChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Play was pressed again: the camera follows once more.</summary>
    internal void ResumeReplayFollow(bool snap)
    {
        followSuspended = false;
        snapFollow = snap;
    }

    /// <summary>A manual pan or zoom: the camera stops following until Play or Re-focus.</summary>
    internal void SuspendReplayFollow()
    {
        if (IsReplaying)
        {
            followSuspended = true;
        }
    }

    internal Task RunGuarded(Func<Task> work, string failure)
    {
        return GuardAsync(work, failure);
    }

    private void RestoreCamera()
    {
        if (savedCamera is not { } saved)
        {
            return;
        }

        savedCamera = null;

        if (saved.IsFit)
        {
            Camera.Fit();
            return;
        }

        Camera.CenterOn(saved.CenterX, saved.CenterY, saved.Zoom);
    }

    private readonly record struct ReplayCameraSnapshot(double Zoom, double CenterX, double CenterY, bool IsFit);
}
