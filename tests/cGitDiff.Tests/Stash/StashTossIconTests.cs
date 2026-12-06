using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Path = System.Windows.Shapes.Path;
using System.Windows.Threading;
using cGitDiff.Stash;
using cGitDiff.Tests.App;
using cGitDiff.Themes;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Stash;

/// <summary>The status bar stash icon: two stroke parts, a lid and a shake that are named, eased storyboards, and the closed icon as it is drawn.</summary>
[Collection(WpfCollection.Name)]
public sealed class StashTossIconTests : IDisposable
{
    private const double Tolerance = 0.01;
    private const double IconBoxSize = 12;
    private const double GeometryBoxSize = 16;
    private const double ShakeAmplitude = 6;
    private const double ShakeSeconds = 0.35;
    private const double LidOpenSeconds = 0.15;
    private const double MaxLidCloseSeconds = 0.25;
    private const string LidName = "LidRotation";
    private const string ShakeName = "ShakeRotation";
    private const string AnglePath = "Angle";

    private readonly WpfAppFixture wpf;

    public StashTossIconTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    private static async Task<StashPickerButton> LaidOutAsync()
    {
        var button = new StashPickerButton();
        button.Measure(new Size(200, 100));
        button.Arrange(new Rect(0, 0, 200, 100));
        button.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        return button;
    }

    private static Storyboard Board(FrameworkElement owner, string key)
    {
        return (Storyboard)owner.FindResource(key);
    }

    private static double Seconds(object resource)
    {
        return resource switch
        {
            KeyTime keyTime => keyTime.TimeSpan.TotalSeconds,
            Duration duration => duration.TimeSpan.TotalSeconds,
            TimeSpan span => span.TotalSeconds,
            _ => throw new InvalidOperationException($"{resource.GetType().Name} is not a time."),
        };
    }

    private static DoubleAnimationUsingKeyFrames KeyFramesOf(Storyboard board, string target)
    {
        return board.Children.OfType<DoubleAnimationUsingKeyFrames>().Single(animation => Storyboard.GetTargetName(animation) == target);
    }

    private static EasingDoubleKeyFrame[] Keys(DoubleAnimationUsingKeyFrames animation)
    {
        return [.. animation.KeyFrames.Cast<EasingDoubleKeyFrame>()];
    }

    private static T Resource<T>(string key)
    {
        return (T)Application.Current.FindResource(key);
    }

    [Fact]
    public Task The_lid_opens_with_a_named_ease_out_in_about_a_hundred_and_fifty_milliseconds() => wpf.RunAsync(async () =>
    {
        var button = await LaidOutAsync();
        Storyboard open = Board(button, "StashLidOpenStoryboard");

        var animation = Assert.IsType<DoubleAnimation>(Assert.Single(open.Children));

        Assert.Equal(LidName, Storyboard.GetTargetName(animation));
        Assert.Equal(AnglePath, Storyboard.GetTargetProperty(animation).Path);
        Assert.Equal(Resource<double>("StashLidOpenAngle"), animation.To);
        Assert.Equal(LidOpenSeconds, animation.Duration.TimeSpan.TotalSeconds, Tolerance);
        Assert.Equal(Seconds(Resource<Duration>("StashLidOpenDuration")), animation.Duration.TimeSpan.TotalSeconds, Tolerance);
        var ease = Assert.IsType<CubicEase>(animation.EasingFunction);
        Assert.Equal(EasingMode.EaseOut, ease.EasingMode);
        Assert.True(animation.To > 0, "The lid opens about its hinge at the right end, so its left end lifts toward the incoming ball.");
        Assert.Equal(FillBehavior.HoldEnd, open.FillBehavior);
    });

    [Fact]
    public Task The_lid_closes_with_an_ease_in_and_a_tiny_settle_and_then_rests() => wpf.RunAsync(async () =>
    {
        var button = await LaidOutAsync();
        Storyboard close = Board(button, "StashLidCloseStoryboard");

        EasingDoubleKeyFrame[] keys = Keys(KeyFramesOf(close, LidName));

        Assert.Equal(3, keys.Length);
        Assert.All(keys, key => Assert.NotNull(key.EasingFunction));
        var first = Assert.IsType<CubicEase>(keys[0].EasingFunction);
        Assert.Equal(EasingMode.EaseIn, first.EasingMode);
        Assert.Equal(Resource<double>("StashLidClosedAngle"), keys[0].Value);
        Assert.InRange(keys[1].Value, -5, -0.5);
        Assert.Equal(Resource<double>("StashLidClosedAngle"), keys[2].Value);
        Assert.True(keys[0].KeyTime.TimeSpan < keys[1].KeyTime.TimeSpan && keys[1].KeyTime.TimeSpan < keys[2].KeyTime.TimeSpan);
        Assert.True(keys[2].KeyTime.TimeSpan.TotalSeconds <= MaxLidCloseSeconds);
        Assert.Equal(FillBehavior.Stop, close.FillBehavior);
        Assert.DoesNotContain(close.Children, child => Storyboard.GetTargetName(child) == ShakeName);
    });

    [Fact]
    public Task The_shake_is_a_damped_swing_of_about_six_degrees_that_dies_away_in_about_three_hundred_and_fifty_milliseconds() => wpf.RunAsync(async () =>
    {
        var button = await LaidOutAsync();
        Storyboard shake = Board(button, "StashShakeStoryboard");

        EasingDoubleKeyFrame[] keys = Keys(KeyFramesOf(shake, ShakeName));

        Assert.Equal(AnglePath, Storyboard.GetTargetProperty(KeyFramesOf(shake, ShakeName)).Path);
        Assert.Equal(ShakeAmplitude, Math.Abs(keys[0].Value), 0.5);
        Assert.Equal(0, keys[^1].Value);
        Assert.Equal(ShakeSeconds, keys[^1].KeyTime.TimeSpan.TotalSeconds, Tolerance);
        Assert.All(keys, key => Assert.IsType<SineEase>(key.EasingFunction));

        for (int index = 1; index < keys.Length - 1; index++)
        {
            Assert.True(keys[index].Value * keys[index - 1].Value < 0, "Each swing goes the other way.");
            Assert.True(Math.Abs(keys[index].Value) < Math.Abs(keys[index - 1].Value), "Each swing is smaller than the one before.");
            Assert.True(keys[index].KeyTime.TimeSpan > keys[index - 1].KeyTime.TimeSpan);
        }

        Assert.Equal(FillBehavior.Stop, shake.FillBehavior);
    });

    [Fact]
    public Task A_landing_closes_the_lid_first_and_the_icon_calms_and_then_shakes_without_any_delayed_begin() => wpf.RunAsync(async () =>
    {
        var button = await LaidOutAsync();
        Storyboard closeAndShake = Board(button, "StashLidCloseShakeStoryboard");

        EasingDoubleKeyFrame[] lid = Keys(KeyFramesOf(closeAndShake, LidName));
        DoubleAnimationUsingKeyFrames shake = KeyFramesOf(closeAndShake, ShakeName);
        EasingDoubleKeyFrame[] swing = Keys(shake);
        EasingDoubleKeyFrame[] plain = Keys(KeyFramesOf(Board(button, "StashShakeStoryboard"), ShakeName));
        double delay = Seconds(Resource<TimeSpan>("StashShakeDelay"));

        Assert.Equal(lid[^1].KeyTime.TimeSpan, swing[0].KeyTime.TimeSpan);
        Assert.Equal(delay, swing[0].KeyTime.TimeSpan.TotalSeconds, Tolerance);
        Assert.Equal(Resource<double>("StashShakeAngleRest"), swing[0].Value);
        Assert.True(shake.BeginTime is null || shake.BeginTime == TimeSpan.Zero, "A delayed begin would hold a swing already under way.");
        Assert.Equal(plain.Length, swing.Length - 1);
        Assert.All(swing, key => Assert.NotNull(key.EasingFunction));

        for (int index = 0; index < plain.Length; index++)
        {
            Assert.Equal(plain[index].Value, swing[index + 1].Value);
            Assert.Equal(delay + plain[index].KeyTime.TimeSpan.TotalSeconds, swing[index + 1].KeyTime.TimeSpan.TotalSeconds, Tolerance);
        }
    });

    [Fact]
    public Task No_storyboard_of_the_icon_waits_to_begin_so_a_second_landing_never_freezes_a_swing() => wpf.RunAsync(async () =>
    {
        var button = await LaidOutAsync();
        var shake = (RotateTransform)button.FindName(ShakeName);

        foreach (string key in new[] { "StashLidOpenStoryboard", "StashLidCloseStoryboard", "StashShakeStoryboard", "StashLidCloseShakeStoryboard" })
        {
            Storyboard board = Board(button, key);

            Assert.All(board.Children, child => Assert.True(child.BeginTime is null || child.BeginTime == TimeSpan.Zero, $"{key} delays an animation."));
        }

        button.Shake();
        button.CloseLid(true);

        Assert.True(shake.HasAnimatedProperties, "The second landing's swing replaced the first one.");
    });

    [Fact]
    public Task Every_duration_angle_and_ease_of_the_icon_is_a_named_resource() => wpf.RunAsync(async () =>
    {
        await LaidOutAsync();
        string[] keys =
        [
            "StashLidOpenAngle", "StashLidClosedAngle", "StashLidSettleAngle", "StashLidOpenDuration", "StashLidCloseTime", "StashLidSettleTime", "StashLidRestTime",
            "StashShakeDelay", "StashLidOpenEase", "StashLidCloseEase", "StashLidSettleEase", "StashLidRestEase", "StashShakeEase", "StashShakeAngle1", "StashShakeTime1",
            "StashShakeTimeRest", "StashBinIconSize", "StashBinHingeX", "StashBinHingeY", "StashBinMouthBounds", "StashBinBodyGeometry", "StashBinLidGeometry",
        ];

        Assert.All(keys, key => Assert.True(Application.Current.TryFindResource(key) is not null, $"{key} is missing."));
    });

    [Fact]
    public Task The_closed_icon_is_a_body_and_a_lid_that_sits_on_it_and_is_as_big_as_the_old_glyph() => wpf.RunAsync(async () =>
    {
        var button = await LaidOutAsync();
        var body = (Path)button.FindName("BodyPath");
        var lid = (Path)button.FindName("LidPath");
        var icon = (FrameworkElement)button.FindName("BinIcon");

        DrawingRecording bodyDrawing = DrawingRecording.OfDrawn(body);
        DrawingRecording lidDrawing = DrawingRecording.OfDrawn(lid);
        Rect bodyBounds = Assert.Single(bodyDrawing.Shapes).Bounds;
        Rect lidBounds = Assert.Single(lidDrawing.Shapes).Bounds;

        Assert.Equal(IconBoxSize, icon.ActualWidth, Tolerance);
        Assert.Equal(IconBoxSize, icon.ActualHeight, Tolerance);
        Assert.Equal(Resource<double>("StashBinIconSize"), icon.ActualWidth, Tolerance);
        Assert.Equal(0, ((RotateTransform)lid.RenderTransform).Angle);
        Assert.Equal(lidBounds.Bottom, bodyBounds.Top, Tolerance);
        Assert.True(lidBounds.Left < bodyBounds.Left && lidBounds.Right > bodyBounds.Right, "The lid overhangs the body.");
        Assert.InRange(lidBounds.Top, 0, GeometryBoxSize / 2);
        Assert.InRange(bodyBounds.Bottom, GeometryBoxSize / 2, GeometryBoxSize);
        Assert.Null(body.Fill);
        Assert.Null(lid.Fill);
        Assert.Equal(Resource<double>("IconPathStroke"), lid.StrokeThickness);
        Assert.Equal(Resource<double>("StashBinHingeX"), ((RotateTransform)lid.RenderTransform).CenterX);
        Assert.True(((RotateTransform)lid.RenderTransform).CenterX > lidBounds.Left + (lidBounds.Width / 2), "The lid is hinged at its right end.");
        Assert.InRange(lidBounds.Right - ((RotateTransform)lid.RenderTransform).CenterX, 0, 2);
        Assert.Equal(lidBounds.Bottom, ((RotateTransform)lid.RenderTransform).CenterY, Tolerance);
    });

    [Theory]
    [InlineData(ThemePreference.Light)]
    [InlineData(ThemePreference.Dark)]
    public Task Both_parts_are_stroked_in_the_theme_foreground_of_the_button(ThemePreference preference) => wpf.RunAsync(async () =>
    {
        using var app = new AppTestComposition();
        app.Provider.GetRequiredService<IThemeService>().SetPreference(preference);
        var button = await LaidOutAsync();
        var toggle = (Wpf.Ui.Controls.Button)button.FindName("ToggleButton");
        var expected = ((SolidColorBrush)Application.Current.FindResource("T1Brush")).Color;

        foreach (string name in new[] { "BodyPath", "LidPath" })
        {
            var part = (Path)button.FindName(name);
            Assert.Equal(expected, ((SolidColorBrush)part.Stroke).Color);
            Assert.Equal(((SolidColorBrush)toggle.Foreground).Color, ((SolidColorBrush)part.Stroke).Color);
        }
    });

    [Fact]
    public Task The_mouth_is_empty_until_the_icon_has_a_layout_and_then_sits_on_the_top_of_the_body() => wpf.RunAsync(async () =>
    {
        var cold = new StashPickerButton();
        Assert.True(cold.MouthIn(cold).IsEmpty);

        var button = await LaidOutAsync();
        var icon = (FrameworkElement)button.FindName("BinIcon");
        var body = (Path)button.FindName("BodyPath");
        Rect mouth = button.MouthIn(button);
        Rect bodyBox = body.TransformToAncestor(button).TransformBounds(new Rect(0, 0, body.ActualWidth, body.ActualHeight));
        var declared = Resource<Rect>("StashBinMouthBounds");
        double scale = IconBoxSize / GeometryBoxSize;

        Assert.False(mouth.IsEmpty);
        Assert.Equal(declared.Width * scale, mouth.Width, Tolerance);
        Assert.Equal(bodyBox.Left + (declared.Left * scale), mouth.Left, Tolerance);
        Assert.Equal(bodyBox.Top + (declared.Top * scale), mouth.Top, Tolerance);
        Assert.True(icon.TransformToAncestor(button).TransformBounds(new Rect(0, 0, icon.ActualWidth, icon.ActualHeight)).Contains(mouth));
    });

    [Fact]
    public Task Opening_the_lid_animates_the_lid_only_and_a_close_without_a_shake_leaves_the_icon_still() => wpf.RunAsync(async () =>
    {
        var button = await LaidOutAsync();
        var lid = (RotateTransform)button.FindName(LidName);
        var shake = (RotateTransform)button.FindName(ShakeName);

        button.OpenLid();

        Assert.True(lid.HasAnimatedProperties);
        Assert.False(shake.HasAnimatedProperties);

        button.CloseLid(false);

        Assert.True(lid.HasAnimatedProperties);
        Assert.False(shake.HasAnimatedProperties);
    });

    [Fact]
    public Task A_close_with_a_shake_and_a_lone_shake_both_swing_the_icon() => wpf.RunAsync(async () =>
    {
        var button = await LaidOutAsync();
        var lid = (RotateTransform)button.FindName(LidName);
        var shake = (RotateTransform)button.FindName(ShakeName);

        button.CloseLid(true);

        Assert.True(lid.HasAnimatedProperties);
        Assert.True(shake.HasAnimatedProperties);

        button.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));

        Assert.False(lid.HasAnimatedProperties);
        Assert.False(shake.HasAnimatedProperties);

        button.Shake();

        Assert.False(lid.HasAnimatedProperties);
        Assert.True(shake.HasAnimatedProperties);
    });

    [Fact]
    public Task Unloading_the_button_lets_go_of_a_lid_held_open() => wpf.RunAsync(async () =>
    {
        var button = await LaidOutAsync();
        var lid = (RotateTransform)button.FindName(LidName);
        button.OpenLid();

        button.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));

        Assert.False(lid.HasAnimatedProperties);
        Assert.Equal(0, lid.Angle);
    });
}
