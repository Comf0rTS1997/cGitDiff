using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Dialogs;
using cGitDiff.Themes;
using Wpf.Ui.Controls;

namespace cGitDiff.Tests.App;

/// <summary>A dialog pops in over fading smoke and fades out before its result is given, unless the window plays no animations.</summary>
[Collection(WpfCollection.Name)]
public sealed class DialogAnimationTests : IDisposable
{
    private const double HostWidth = 900;
    private const double HostHeight = 700;
    private const double Hidden = 0;
    private const double Shown = 1;
    private const int PollMilliseconds = 10;

    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(5);

    private readonly WpfAppFixture wpf;

    public DialogAnimationTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public Task TheOpening_PopsTheCardFromALittleSmallerOverFadingSmoke_AndRestsWithNoTransformLeft() => wpf.RunAsync(async () =>
    {
        using var frames = new DialogTestFrames();
        var host = new ContentDialogHost();
        var dialog = Dialog(host, "Delete", "Cancel");
        _ = Show(host, dialog);
        var card = Part(dialog, "DialogCard");
        var smoke = Part(dialog, "DialogSmoke");
        var scale = (ScaleTransform)card.RenderTransform;

        Open(dialog);

        Assert.Equal(Hidden, card.Opacity);
        Assert.Equal(Hidden, smoke.Opacity);
        Assert.Equal((double)Application.Current.FindResource("DialogOpenScale"), scale.ScaleX);
        Assert.Equal(scale.ScaleX, scale.ScaleY);
        Assert.IsType<BitmapCache>(card.CacheMode);
        Assert.True(card.HasAnimatedProperties && smoke.HasAnimatedProperties && scale.HasAnimatedProperties, "the card, its scale and the smoke animate");

        await Until(() => !card.HasAnimatedProperties, "the pop did not come to rest");

        Assert.Equal(Shown, card.Opacity);
        Assert.Equal(Shown, smoke.Opacity);
        Assert.True(scale.Value.IsIdentity, "the card ends at its own size, so its text stays crisp");
        Assert.False(scale.HasAnimatedProperties || smoke.HasAnimatedProperties);
        Assert.Null(card.CacheMode);
        Assert.Equal(DependencyProperty.UnsetValue, card.ReadLocalValue(UIElement.OpacityProperty));
    });

    [Fact]
    public Task WithAnimationsOff_TheDialogOpensAtRest() => wpf.RunAsync(() =>
    {
        var host = new ContentDialogHost();
        MotionScope.SetAnimationsOn(host, false);
        var dialog = Dialog(host, "Delete", "Cancel");
        _ = Show(host, dialog);
        var card = Part(dialog, "DialogCard");

        Open(dialog);

        Assert.False(card.HasAnimatedProperties || Part(dialog, "DialogSmoke").HasAnimatedProperties);
        Assert.Equal(Shown, card.Opacity);
        Assert.True(card.RenderTransform.Value.IsIdentity);
        Assert.Null(card.CacheMode);
    });

    [Theory]
    [InlineData("PrimaryButton", ContentDialogResult.Primary)]
    [InlineData("SecondaryButton", ContentDialogResult.Secondary)]
    [InlineData("CloseButton", ContentDialogResult.None)]
    public Task AClose_FadesTheCardOutFirst_ThenGivesItsResultUntouched(string button, ContentDialogResult expected) => wpf.RunAsync(async () =>
    {
        using var frames = new DialogTestFrames();
        var host = new ContentDialogHost();
        var dialog = Dialog(host, "Pop", "Close");
        DialogService.AddSecondaryButton(dialog, new CustomDialogRequest("stash@{0}", dialog.Content, "Pop", "Close") { SecondaryText = "Apply", SecondaryConfirms = true });
        var showing = Show(host, dialog);
        var card = Part(dialog, "DialogCard");

        Click(dialog, button);

        Assert.False(showing.IsCompleted, "the result waits for the card to fade out");
        Assert.Same(dialog, host.Content);
        Assert.True(card.HasAnimatedProperties && Part(dialog, "DialogSmoke").HasAnimatedProperties, "the card and the smoke fade out");

        Assert.Equal(expected, await Within(showing));
        Assert.Null(host.Content);
        Assert.Equal(Hidden, card.Opacity);
    });

    [Fact]
    public Task ACancelledClose_NeitherAnimatesNorCloses_AndTheDialogStaysUsable() => wpf.RunAsync(async () =>
    {
        using var frames = new DialogTestFrames();
        var host = new ContentDialogHost();
        var dialog = Dialog(host, string.Empty, "Close");
        var copies = 0;
        DialogService.AddSecondaryButton(dialog, new CustomDialogRequest("About", dialog.Content, string.Empty, "Close") { SecondaryText = "Copy version info", SecondaryAction = () => copies++ });
        var showing = Show(host, dialog);
        var card = Part(dialog, "DialogCard");

        Click(dialog, "SecondaryButton");
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);

        Assert.Equal(1, copies);
        Assert.False(showing.IsCompleted);
        Assert.Same(dialog, host.Content);
        Assert.False(card.HasAnimatedProperties || Part(dialog, "DialogSmoke").HasAnimatedProperties, "a cancelled close plays nothing");
        Assert.Equal(Shown, card.Opacity);

        Click(dialog, "CloseButton");

        Assert.Equal(ContentDialogResult.None, await Within(showing));
        Assert.Equal(1, copies);
    });

    [Fact]
    public Task ASecondClickWhileTheCardFadesOut_NeitherClosesAgainNorReportsAnotherButton() => wpf.RunAsync(async () =>
    {
        using var frames = new DialogTestFrames();
        var host = new ContentDialogHost();
        var dialog = Dialog(host, "Delete", "Cancel");
        var closings = 0;
        var clicks = 0;
        dialog.Closing += (_, _) => closings++;
        dialog.ButtonClicked += (_, _) => clicks++;
        var showing = Show(host, dialog);

        Click(dialog, "PrimaryButton");
        Click(dialog, "CloseButton");
        Click(dialog, "PrimaryButton");
        dialog.Hide(ContentDialogResult.Secondary);

        Assert.Equal(ContentDialogResult.Primary, await Within(showing));
        Assert.Equal(1, closings);
        Assert.Equal(1, clicks);
    });

    [Fact]
    public Task AClose_ThatCutsThePopShort_FadesOutFromThereAndKeepsItsResult() => wpf.RunAsync(async () =>
    {
        using var frames = new DialogTestFrames();
        var host = new ContentDialogHost();
        var dialog = Dialog(host, "Delete", "Cancel");
        var showing = Show(host, dialog);
        var card = Part(dialog, "DialogCard");

        Open(dialog);
        Click(dialog, "PrimaryButton");

        Assert.Equal(ContentDialogResult.Primary, await Within(showing));
        Assert.Equal(Hidden, card.Opacity);
    });

    [Fact]
    public Task WithAnimationsOff_ACloseGivesItsResultAtOnce() => wpf.RunAsync(async () =>
    {
        var host = new ContentDialogHost();
        MotionScope.SetAnimationsOn(host, false);
        var dialog = Dialog(host, "Delete", "Cancel");
        var showing = Show(host, dialog);

        // No frames tick here, so a close that waited for an animation would never finish.
        Click(dialog, "PrimaryButton");

        Assert.False(Part(dialog, "DialogCard").HasAnimatedProperties);
        Assert.Equal(ContentDialogResult.Primary, await Within(showing));
        Assert.Null(host.Content);
    });

    [Fact]
    public Task QueuedDialogs_NeverOverlap_TheNextOneWaitsForTheFadeOut() => wpf.RunAsync(async () =>
    {
        var service = new DialogService(new FakeClipboard());
        var host = new ContentDialogHost();
        service.AttachHost(host);
        var first = service.ConfirmAsync(new ConfirmDialogRequest("One", "First?", "Yes", "No"));
        var second = service.ConfirmAsync(new ConfirmDialogRequest("Two", "Second?", "Yes", "No"));
        LayOut(host);
        var firstDialog = Assert.IsAssignableFrom<ContentDialog>(host.Content);

        Click(firstDialog, "PrimaryButton");
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);

        Assert.Same(firstDialog, host.Content);
        Assert.False(first.IsCompleted);

        using var frames = new DialogTestFrames();
        Assert.True(await Within(first));
        await Until(() => host.Content is ContentDialog { Title: "Two" }, "the second dialog did not follow");
        var secondDialog = (ContentDialog)host.Content;
        LayOut(host);

        Click(secondDialog, "CloseButton");

        Assert.False(await Within(second));
    });

    [Fact]
    public Task ThePromptsConfirmButton_StillFollowsItsValidation() => wpf.RunAsync(async () =>
    {
        var service = new DialogService(new FakeClipboard());
        var host = new ContentDialogHost();
        MotionScope.SetAnimationsOn(host, false);
        service.AttachHost(host);
        var prompt = service.PromptTextAsync(new PromptDialogRequest("New branch", "Name", string.Empty, "Create", text => text.Length == 0 ? "Enter a name." : null));
        LayOut(host);
        var dialog = Assert.IsType<DialogAnimatedContentDialog>(host.Content);
        var model = (DialogPromptViewModel)((FrameworkElement)dialog.Content).DataContext;

        Assert.False(dialog.IsPrimaryButtonEnabled);

        model.Text = "feature";

        Assert.True(dialog.IsPrimaryButtonEnabled);
        Click(dialog, "PrimaryButton");
        Assert.Equal("feature", await Within(prompt));
    });

    private static DialogAnimatedContentDialog Dialog(ContentDialogHost host, string primary, string close)
    {
        return new DialogAnimatedContentDialog(host)
        {
            Title = "Delete branch",
            Content = new System.Windows.Controls.TextBlock { Text = "This cannot be undone." },
            PrimaryButtonText = primary,
            CloseButtonText = close,
        };
    }

    private static Task<ContentDialogResult> Show(ContentDialogHost host, ContentDialog dialog)
    {
        var showing = dialog.ShowAsync(CancellationToken.None);
        LayOut(host);
        return showing;
    }

    // No window ever loads in these tests, so the dialog is told it has loaded as its host would on screen.
    private static void Open(ContentDialog dialog)
    {
        dialog.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent, dialog));
    }

    private static void LayOut(FrameworkElement host)
    {
        host.Measure(new Size(HostWidth, HostHeight));
        host.Arrange(new Rect(0, 0, HostWidth, HostHeight));
        host.UpdateLayout();
    }

    private static void Click(ContentDialog dialog, string name)
    {
        var button = (Wpf.Ui.Controls.Button)Part(dialog, name);
        button.Command.Execute(button.CommandParameter);
    }

    private static FrameworkElement Part(ContentDialog dialog, string name)
    {
        return (FrameworkElement)dialog.Template.FindName(name, dialog);
    }

    private static async Task<T> Within<T>(Task<T> task)
    {
        var winner = await Task.WhenAny(task, Task.Delay(WaitLimit));
        Assert.True(winner == task, "the dialog did not finish in time");
        return await task;
    }

    private static async Task Until(Func<bool> condition, string failure)
    {
        var deadline = DateTime.UtcNow + WaitLimit;
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, failure);
            await Task.Delay(PollMilliseconds);
        }
    }

    /// <summary>With no window, WPF ticks its animation clocks only while something listens for rendered frames.</summary>
    private sealed class DialogTestFrames : IDisposable
    {
        public DialogTestFrames()
        {
            CompositionTarget.Rendering += OnRendering;
        }

        public void Dispose()
        {
            CompositionTarget.Rendering -= OnRendering;
        }

        // Listening is all it takes; the frame itself needs no work.
        private static void OnRendering(object? sender, EventArgs e)
        {
        }
    }
}
