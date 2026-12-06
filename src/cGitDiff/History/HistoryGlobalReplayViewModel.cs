using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.History;
using cGitDiff.Platform;

namespace cGitDiff.History;

/// <summary>The replay of the Global map: its state, speed and position, and the clock that drives it; the map view model owns what a replay does to the camera and the tooltip.</summary>
public sealed partial class HistoryGlobalReplayViewModel : ObservableObject, IDisposable
{
    public const string ReplayName = "Replay history";
    public const string QuitName = "Quit replay";
    public const string PlayName = "Play";
    public const string PauseName = "Pause";
    public const string PreparingText = "Preparing…";
    public const string LoadingReason = "Replay is not available while the map is loading";
    public const string ErrorReason = "Replay is not available because the map could not be loaded";
    public const string EmptyReason = "Replay is not available because the repository has no commits";
    private const string DateFormat = "d";
    private const string CountFormat = "{0:N0} / {1:N0} commits";
    private const string PositionFormat = "{0} · {1}";

    /// <summary>How often the clock looks at the wall time while a replay plays.</summary>
    public static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(16);

    private readonly HistoryGlobalViewModel owner;
    private readonly TimeProvider time;
    private readonly IPlatformUiDispatcher dispatcher;

    private HistoryGlobalReplayState state;
    private HistoryGlobalReplaySpeed speed;
    private HistoryGlobalReplayPlan? plan;
    private HistoryGlobalLayout? planLayout;
    private bool planShowsUncommitted;
    private CancellationTokenSource? preparation;
    private ITimer? timer;
    private Task enterTask = Task.CompletedTask;
    private long replaySeconds;
    private int count;
    private int total;
    private double position;
    private bool isDisposed;

    public HistoryGlobalReplayViewModel(HistoryGlobalViewModel owner, TimeProvider time, IPlatformUiDispatcher dispatcher)
    {
        this.owner = owner;
        this.time = time;
        this.dispatcher = dispatcher;
    }

    public HistoryGlobalReplayState State => state;

    public bool IsOpen => state != HistoryGlobalReplayState.Closed;

    public bool IsPlaying => state == HistoryGlobalReplayState.Playing;

    public bool IsPreparing => state == HistoryGlobalReplayState.Preparing;

    /// <summary>True once the plan is there, which is when the position bar and Play can be used.</summary>
    public bool IsReady => state is HistoryGlobalReplayState.Playing or HistoryGlobalReplayState.Paused or HistoryGlobalReplayState.Ended;

    public IReadOnlyList<HistoryGlobalReplaySpeedItem> Speeds => HistoryGlobalReplaySpeedItem.All;

    public HistoryGlobalReplaySpeed Speed
    {
        get => speed;
        set => SetProperty(ref speed, value);
    }

    /// <summary>Where the replay stands in its span, from 0 to 1; setting it seeks.</summary>
    public double Position
    {
        get => position;
        set
        {
            if (value != position)
            {
                SeekTo(value);
            }
        }
    }

    /// <summary>How many commits the map shows.</summary>
    public int Count => count;

    /// <summary>How many commits the replay has.</summary>
    public int Total => total;

    /// <summary>The date the replay stands at and how many commits it shows, such as "1/2/2024 · 1,204 / 98,880 commits".</summary>
    public string PositionText => state switch
    {
        HistoryGlobalReplayState.Closed => string.Empty,
        HistoryGlobalReplayState.Preparing => PreparingText,
        _ => FormatPosition(FormatDate(), count, total, CultureInfo.CurrentCulture),
    };

    public string ButtonName => IsOpen ? QuitName : ReplayName;

    /// <summary>The tooltip of the button: what it does, or why it cannot be used.</summary>
    public string ButtonToolTip => IsOpen ? QuitName : owner.ReplayUnavailableReason ?? ReplayName;

    public string PlayPauseName => IsPlaying ? PauseName : PlayName;

    /// <summary>How the plan is made; tests swap it to make the build fail or wait.</summary>
    internal Func<HistoryGlobalLayout, CancellationToken, HistoryGlobalReplayPlan> PlanBuilder { get; set; } = HistoryGlobalReplayPlan.Build;

    /// <summary>Completes when the replay in preparation has started or was given up; tests await it.</summary>
    internal Task EnterTask => enterTask;

    public void Dispose()
    {
        isDisposed = true;
        preparation?.Cancel();
        StopTimer();
    }

    /// <summary>The map changed what a replay may do, such as a load starting, so the button asks again.</summary>
    internal void RefreshAvailability()
    {
        ToggleCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(ButtonToolTip));
    }

    /// <summary>The layout the plan was built for is gone.</summary>
    internal void DropPlan()
    {
        plan = null;
        planLayout = null;
    }

    /// <summary>Quits the replay and shows the full map again; does nothing when no replay is open.</summary>
    [RelayCommand(CanExecute = nameof(IsOpen))]
    public void Quit()
    {
        if (!IsOpen)
        {
            return;
        }

        preparation?.Cancel();
        preparation = null;
        StopTimer();
        isScrubbing = false;
        count = 0;
        position = 0;
        SetState(HistoryGlobalReplayState.Closed);
        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(Position));
        owner.ReplayLeft();
    }

    [RelayCommand(CanExecute = nameof(CanToggle))]
    private void Toggle()
    {
        if (IsOpen)
        {
            Quit();
            return;
        }

        enterTask = owner.RunGuarded(EnterAsync, "Could not start the replay");
    }

    private bool CanToggle()
    {
        return IsOpen || owner.ReplayLayout is not null;
    }

    private async Task EnterAsync()
    {
        if (owner.ReplayLayout is not { } layout)
        {
            return;
        }

        CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(owner.LifetimeToken);
        preparation = cancellation;
        SetState(HistoryGlobalReplayState.Preparing);
        owner.ReplayEntering();

        try
        {
            bool showsUncommitted = layout.Uncommitted.Count > 0;
            HistoryGlobalReplayPlan built = await PlanOfAsync(layout, showsUncommitted, cancellation.Token);

            if (!cancellation.IsCancellationRequested && state == HistoryGlobalReplayState.Preparing)
            {
                Begin(built, layout, showsUncommitted);
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return;
        }
        catch
        {
            Quit();
            throw;
        }
        finally
        {
            if (ReferenceEquals(preparation, cancellation))
            {
                preparation = null;
            }

            cancellation.Dispose();
        }
    }

    /// <summary>Reuses the cached plan only while the layout and the shown state of its uncommitted row are as they were at the build.</summary>
    private async Task<HistoryGlobalReplayPlan> PlanOfAsync(HistoryGlobalLayout layout, bool showsUncommitted, CancellationToken token)
    {
        if (plan is { } cached && ReferenceEquals(planLayout, layout) && planShowsUncommitted == showsUncommitted)
        {
            return cached;
        }

        return await Task.Run(() => PlanBuilder(layout, token), token);
    }

    private void Begin(HistoryGlobalReplayPlan built, HistoryGlobalLayout layout, bool showsUncommitted)
    {
        plan = built;
        planLayout = layout;
        planShowsUncommitted = showsUncommitted;
        total = built.Count;
        replaySeconds = built.StartSeconds;
        isScrubbing = false;
        Speed = HistoryGlobalReplayClock.DefaultSpeed(built.EndSeconds - built.StartSeconds);
        SetState(HistoryGlobalReplayState.Playing);
        ShowCount(0);
        StartTimer();
    }

    private void SetState(HistoryGlobalReplayState value)
    {
        if (state == value)
        {
            return;
        }

        bool wasOpen = IsOpen;
        state = value;
        OnPropertyChanged(nameof(State));

        if (wasOpen != IsOpen)
        {
            OnPropertyChanged(nameof(IsOpen));
        }

        OnPropertyChanged(nameof(IsPlaying));
        OnPropertyChanged(nameof(IsPreparing));
        OnPropertyChanged(nameof(IsReady));
        OnPropertyChanged(nameof(ButtonName));
        OnPropertyChanged(nameof(ButtonToolTip));
        OnPropertyChanged(nameof(PlayPauseName));
        OnPropertyChanged(nameof(PositionText));
        ToggleCommand.NotifyCanExecuteChanged();
        PlayPauseCommand.NotifyCanExecuteChanged();
        QuitCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The date and the commit counts on one line, the counts grouped as the culture groups thousands.</summary>
    internal static string FormatPosition(string date, int shown, int all, CultureInfo culture)
    {
        return string.Format(culture, PositionFormat, date, string.Format(culture, CountFormat, shown, all));
    }

    private string FormatDate()
    {
        if (plan is null)
        {
            return string.Empty;
        }

        DateTimeOffset moment = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeSeconds(replaySeconds), time.LocalTimeZone);
        return moment.ToString(DateFormat, CultureInfo.CurrentCulture);
    }
}
