using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Animation;
using cGitDiff.Themes;

namespace cGitDiff.History;

/// <summary>The Global map with its legend, replay control, floating controls and tooltip, wired to its model.</summary>
public partial class HistoryGlobalView : UserControl
{
    private const string SlideOffsetKey = "HistoryGlobalReplaySlideOffset";
    private const string MorphScaleKey = "HistoryGlobalReplayMorphScale";
    private const string MorphTurnBackKey = "HistoryGlobalReplayMorphTurnBack";
    private const string MorphTurnKey = "HistoryGlobalReplayMorphTurn";
    private const string OpenKey = "HistoryGlobalReplayOpen";
    private const string CloseKey = "HistoryGlobalReplayClose";
    private const string ToQuitKey = "HistoryGlobalReplayToQuit";
    private const string ToReplayKey = "HistoryGlobalReplayToReplay";

    public static readonly DependencyProperty IsLegendOpenProperty = DependencyProperty.Register(
        nameof(IsLegendOpen),
        typeof(bool),
        typeof(HistoryGlobalView),
        new PropertyMetadata(false));

    private readonly List<Storyboard> running = [];
    private readonly TriggerBase[] legendTriggers;
    private HistoryGlobalReplayViewModel? hooked;
    private bool legendAnimated = true;
    private bool replayShownOpen;

    public HistoryGlobalView()
    {
        InitializeComponent();
        legendTriggers = [.. Legend.Triggers];
        DataContextChanged += OnDataContextChanged;
        IsVisibleChanged += OnIsVisibleChanged;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    /// <summary>True while the legend shows its names, which is while the pointer is on it or the keyboard focus is in it.</summary>
    public bool IsLegendOpen
    {
        get => (bool)GetValue(IsLegendOpenProperty);
        set => SetValue(IsLegendOpenProperty, value);
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);

        if (e.Property == MotionScope.AnimationsOnProperty)
        {
            ApplyMotion((bool)e.NewValue);
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ApplyMotion(MotionScope.GetAnimationsOn(this));
        Hook(DataContext as HistoryGlobalViewModel);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        Hook(null);
    }

    // Without motion the legend still changes size and the replay control still opens, but nothing fades, grows or slides on the way.
    private void ApplyMotion(bool animationsOn)
    {
        SetLegendMotion(animationsOn);

        if (!animationsOn)
        {
            SnapReplay(hooked?.IsOpen ?? false);
        }
    }

    // The legend triggers are put back when motion comes on again, so a switch of the setting needs no restart.
    private void SetLegendMotion(bool animationsOn)
    {
        if (animationsOn == legendAnimated)
        {
            return;
        }

        legendAnimated = animationsOn;
        Legend.Triggers.Clear();

        if (animationsOn)
        {
            foreach (TriggerBase trigger in legendTriggers)
            {
                Legend.Triggers.Add(trigger);
            }
        }
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        Hook(e.NewValue as HistoryGlobalViewModel);
        SnapReplay(hooked?.IsOpen ?? false);
    }

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!(bool)e.NewValue && DataContext is HistoryGlobalViewModel model)
        {
            model.Replay.Quit();
        }
    }

    private void OnLegendMouseChanged(object sender, MouseEventArgs e)
    {
        UpdateLegendState();
    }

    private void OnLegendFocusChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        UpdateLegendState();
    }

    private void UpdateLegendState()
    {
        IsLegendOpen = Legend.IsMouseOver || Legend.IsKeyboardFocusWithin;
    }

    private void Hook(HistoryGlobalViewModel? model)
    {
        HistoryGlobalReplayViewModel? replay = model?.Replay;

        if (ReferenceEquals(hooked, replay))
        {
            return;
        }

        if (hooked is not null)
        {
            hooked.PropertyChanged -= OnReplayPropertyChanged;
        }

        hooked = replay;

        if (hooked is not null)
        {
            hooked.PropertyChanged += OnReplayPropertyChanged;
        }
    }

    private void OnReplayPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HistoryGlobalReplayViewModel.IsOpen) && hooked is not null)
        {
            ShowReplay(hooked.IsOpen);
        }
    }

    private void ShowReplay(bool open)
    {
        if (open == replayShownOpen)
        {
            return;
        }

        replayShownOpen = open;

        if (MotionScope.GetAnimationsOn(this))
        {
            Begin(open ? OpenKey : CloseKey);
            Begin(open ? ToQuitKey : ToReplayKey);
            return;
        }

        SnapReplay(open);
    }

    private void Begin(string key)
    {
        var storyboard = (Storyboard)Resources[key];
        storyboard.Begin(this, HandoffBehavior.SnapshotAndReplace, true);

        if (!running.Contains(storyboard))
        {
            running.Add(storyboard);
        }
    }

    private void SnapReplay(bool open)
    {
        replayShownOpen = open;

        foreach (Storyboard storyboard in running)
        {
            storyboard.Remove(this);
        }

        running.Clear();
        ReplayStrip.Reveal = open ? 1 : 0;
        ReplaySlide.X = open ? 0 : (double)Resources[SlideOffsetKey];
        ReplayControl.Opacity = open ? 1 : 0;
        ReplayGlyph.Opacity = open ? 0 : 1;
        ReplayGlyphTurn.Angle = open ? (double)Resources[MorphTurnKey] : 0;
        ReplayGlyphScale.ScaleX = ReplayGlyphScale.ScaleY = open ? (double)Resources[MorphScaleKey] : 1;
        QuitGlyph.Opacity = open ? 1 : 0;
        QuitGlyphTurn.Angle = open ? 0 : (double)Resources[MorphTurnBackKey];
        QuitGlyphScale.ScaleX = QuitGlyphScale.ScaleY = open ? 1 : (double)Resources[MorphScaleKey];
    }

    private void OnReplayBarKeyDown(object sender, KeyEventArgs e)
    {
        if (hooked is { } replay && HistoryGlobalReplayBarKeys.TryApply(e.Key, replay))
        {
            e.Handled = true;
        }
    }

    private void OnReplayBarDragStarted(object sender, DragStartedEventArgs e)
    {
        hooked?.BeginScrub();
    }

    private void OnReplayBarDragCompleted(object sender, DragCompletedEventArgs e)
    {
        hooked?.EndScrub();
    }
}
