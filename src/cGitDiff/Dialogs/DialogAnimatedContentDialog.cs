using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using cGitDiff.Themes;
using Wpf.Ui.Controls;

namespace cGitDiff.Dialogs;

/// <summary>A dialog whose card pops in over fading smoke and shrinks away before it closes, unless its window plays no animations.</summary>
public sealed class DialogAnimatedContentDialog : ContentDialog
{
    private const string CardPart = "DialogCard";
    private const string SmokePart = "DialogSmoke";
    private const string OpenScaleKey = "DialogOpenScale";
    private const string OpenDurationKey = "DialogOpenDuration";
    private const string OpenEaseKey = "DialogOpenEase";
    private const string SmokeOpenDurationKey = "DialogSmokeOpenDuration";
    private const string SmokeOpenEaseKey = "DialogSmokeOpenEase";
    private const string CloseScaleKey = "DialogCloseScale";
    private const string CloseDurationKey = "DialogCloseDuration";
    private const string CloseEaseKey = "DialogCloseEase";
    private const double Hidden = 0;
    private const double Shown = 1;
    private const double FullSize = 1;

    private readonly ScaleTransform cardScale = new();
    private FrameworkElement? cardPart;
    private FrameworkElement? smokePart;
    private TaskCompletionSource<ContentDialogResult>? closingShow;

    public DialogAnimatedContentDialog(ContentDialogHost host)
        : base(host)
    {
        // An implicit style matches its exact type only, so this takes the one of ContentDialog.
        SetResourceReference(StyleProperty, typeof(ContentDialog));
    }

    private bool IsClosing => closingShow is not null && closingShow == Tcs;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        cardPart = GetTemplateChild(CardPart) as FrameworkElement;
        smokePart = GetTemplateChild(SmokePart) as FrameworkElement;
        if (cardPart is not null)
        {
            cardPart.RenderTransform = cardScale;
        }
    }

    /// <summary>Gives the result once the card has faded out; a cancelled close changes nothing.</summary>
    public override void Hide(ContentDialogResult result)
    {
        if (Tcs is not { Task.IsCompleted: false } show)
        {
            base.Hide(result);
            return;
        }

        if (show == closingShow)
        {
            return;
        }

        var closing = new ContentDialogClosingEventArgs(ClosingEvent, this) { Result = result };
        RaiseEvent(closing);
        if (closing.Cancel)
        {
            return;
        }

        closingShow = show;
        if (cardPart is null || smokePart is null || !MotionScope.GetAnimationsOn(this))
        {
            show.TrySetResult(result);
            return;
        }

        PopOut(cardPart, smokePart, show, result);
    }

    /// <summary>A click while the card fades out is ignored, so nothing closes twice.</summary>
    protected override void OnButtonClick(ContentDialogButton button)
    {
        if (IsClosing)
        {
            return;
        }

        base.OnButtonClick(button);
    }

    /// <summary>Pops the card in after the first layout, before it is drawn.</summary>
    protected override void OnLoaded()
    {
        base.OnLoaded();
        if (cardPart is null || smokePart is null || IsClosing)
        {
            return;
        }

        if (MotionScope.GetAnimationsOn(this))
        {
            PopIn(cardPart, smokePart);
            return;
        }

        Rest(cardPart, smokePart);
    }

    // Starts hidden as a plain value, since an animation begun in layout first shows a frame later.
    private void PopIn(FrameworkElement card, FrameworkElement smoke)
    {
        var duration = (Duration)FindResource(OpenDurationKey);
        var ease = (IEasingFunction)FindResource(OpenEaseKey);
        var openScale = (double)FindResource(OpenScaleKey);
        cardScale.ScaleX = openScale;
        cardScale.ScaleY = openScale;
        card.Opacity = Hidden;
        smoke.Opacity = Hidden;
        card.CacheMode = MotionCache();

        var fadeIn = Animation(Shown, duration, ease);
        fadeIn.Completed += (_, _) => Rest(card, smoke);
        var smokeIn = Animation(Shown, (Duration)FindResource(SmokeOpenDurationKey), (IEasingFunction)FindResource(SmokeOpenEaseKey));
        Animate(card, smoke, Animation(FullSize, duration, ease), fadeIn, smokeIn);
    }

    private void PopOut(FrameworkElement card, FrameworkElement smoke, TaskCompletionSource<ContentDialogResult> show, ContentDialogResult result)
    {
        var duration = (Duration)FindResource(CloseDurationKey);
        var ease = (IEasingFunction)FindResource(CloseEaseKey);
        card.CacheMode = MotionCache();

        var fadeOut = Animation(Hidden, duration, ease);
        fadeOut.Completed += (_, _) => show.TrySetResult(result);
        Animate(card, smoke, Animation((double)FindResource(CloseScaleKey), duration, ease), fadeOut, Animation(Hidden, duration, ease));
    }

    // Back to the template's values, so no scale or bitmap softens the text.
    private void Rest(FrameworkElement card, FrameworkElement smoke)
    {
        // A pop cut short by a close can still report its end, which must not undo the close.
        if (IsClosing)
        {
            return;
        }

        Animate(card, smoke, null, null, null);
        cardScale.ClearValue(ScaleTransform.ScaleXProperty);
        cardScale.ClearValue(ScaleTransform.ScaleYProperty);
        card.ClearValue(OpacityProperty);
        card.ClearValue(CacheModeProperty);
        smoke.ClearValue(OpacityProperty);
    }

    private void Animate(FrameworkElement card, FrameworkElement smoke, DoubleAnimation? scale, DoubleAnimation? cardFade, DoubleAnimation? smokeFade)
    {
        cardScale.BeginAnimation(ScaleTransform.ScaleXProperty, scale);
        cardScale.BeginAnimation(ScaleTransform.ScaleYProperty, scale);
        card.BeginAnimation(OpacityProperty, cardFade);
        smoke.BeginAnimation(OpacityProperty, smokeFade);
    }

    // From wherever the value is, held at the end so nothing flashes back before the host removes the dialog.
    private static DoubleAnimation Animation(double to, Duration duration, IEasingFunction ease)
    {
        return new DoubleAnimation(to, duration) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd };
    }

    // A moving card is drawn from one bitmap rather than redrawing its content and shadow every frame.
    private static BitmapCache MotionCache()
    {
        return new BitmapCache { EnableClearType = true, SnapsToDevicePixels = true };
    }
}
