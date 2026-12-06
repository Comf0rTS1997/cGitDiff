using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using cGitDiff.RichText;
using cGitDiff.Shell;
using cGitDiff.Toasts;
using Wpf.Ui.Controls;

namespace cGitDiff.Tests.App;

/// <summary>The toast is the demo's neutral flyout: only its icon is coloured, and it may carry one action button.</summary>
[Collection(WpfCollection.Name)]
public sealed class ToastLookTests : IDisposable
{
    private readonly WpfAppFixture wpf;

    public ToastLookTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public Task AToast_IsTheFlyoutWithAColouredIconOnly_AndNoTitle() => wpf.RunAsync(() =>
    {
        var resources = Application.Current.Resources;
        var host = new SnackbarPresenter();
        var toast = Applied(new Snackbar(host) { Content = new ToastMessage(new RichTextLine("Committed 1a2b3c4"), null, null), Icon = new SymbolIcon(SymbolRegular.CheckmarkCircle24), IsCloseButtonEnabled = true });
        var card = (Border)toast.Template.FindName("CardBorder", toast);

        Assert.Same(resources["FlyoutBrush"], card.Background);
        Assert.Same(resources["StrokeBrush"], card.BorderBrush);
        Assert.Equal(new CornerRadius(8), card.CornerRadius);
        Assert.Equal(new Thickness(16, 10, 10, 10), card.Padding);
        Assert.Same(resources["ShadowEffect"], card.Effect);
        Assert.Equal(320, toast.MinWidth);
        Assert.Equal(640, toast.MaxWidth);
        Assert.Equal(13, toast.FontSize);
        Assert.Null(toast.Template.FindName("TitleContentPresenter", toast));
    });

    [Fact]
    public Task AToastWithAnAction_ShowsItsButton_AndOneWithoutDoesNot() => wpf.RunAsync(() =>
    {
        var plain = Rendered(new ToastMessage(new RichTextLine("Stashed 2 files"), null, null));
        var undo = Rendered(new ToastMessage(new RichTextLine("Merged feature into main"), "Undo", new RelayCommandStub()));

        Assert.Equal(Visibility.Collapsed, ButtonOf(plain).Visibility);
        Assert.Equal(Visibility.Visible, ButtonOf(undo).Visibility);
        Assert.Equal("Undo", ButtonOf(undo).Content);
        Assert.Equal(24, ButtonOf(undo).Height);
    });

    [Fact]
    public Task AToastMessage_DrawsItsBoldAndMonoRuns_AsRuns() => wpf.RunAsync(() =>
    {
        var message = new ToastMessage(RichTextLine.Of(RichTextRun.Plain("Committed "), RichTextRun.Mono("1a2b3c4"), RichTextRun.Plain(" on "), RichTextRun.Bold("main")), null, null);
        var host = Rendered(message);
        var text = All<System.Windows.Controls.TextBlock>(host).First();
        var runs = text.Inlines.OfType<System.Windows.Documents.Run>().ToList();

        Assert.Equal("Committed 1a2b3c4 on main", message.Text);
        Assert.Equal(["Committed ", "1a2b3c4", " on ", "main"], runs.Select(run => run.Text));
        Assert.Equal(FontWeights.SemiBold, runs[3].FontWeight);
        Assert.NotNull(runs[1].GetValue(System.Windows.Documents.TextElement.FontFamilyProperty));
        Assert.Equal(FontWeights.Normal, runs[0].FontWeight);
    });

    [Fact]
    public Task AToastRaisedFromAString_IsOnePlainRun() => wpf.RunAsync(() =>
    {
        var presenter = new SnackbarPresenter();
        var service = new ToastService(new FakeUiDispatcher());
        service.AttachHost(presenter);

        service.Show(ToastKind.Info, "Fetched origin");

        var message = Assert.IsType<ToastMessage>(Assert.IsType<Snackbar>(presenter.Content).Content);
        Assert.Equal("Fetched origin", message.Text);
        Assert.Single(message.Rich.Runs);
    });

    [Theory]
    [InlineData(ToastKind.Success, "OkBrush")]
    [InlineData(ToastKind.Error, "DangerBrush")]
    [InlineData(ToastKind.Warning, "WarnBrush")]
    [InlineData(ToastKind.Info, "AccentBrush")]
    public Task TheIconOfAToast_TakesTheColourOfItsKind(ToastKind kind, string brushKey) => wpf.RunAsync(() =>
    {
        var presenter = new SnackbarPresenter();
        var service = new ToastService(new FakeUiDispatcher());
        service.AttachHost(presenter);

        service.Show(kind, "text");

        var toast = Assert.IsType<Snackbar>(presenter.Content);
        var icon = Assert.IsType<SymbolIcon>(toast.Icon);
        Assert.Same(Application.Current.Resources[brushKey], icon.Foreground);
        Assert.Equal(ControlAppearance.Secondary, toast.Appearance);
    });

    [Fact]
    public Task AToastRaisedBeforeItsWindowAttached_ShowsOnceItDoes_WithItsAction() => wpf.RunAsync(() =>
    {
        var ran = false;
        var presenter = new SnackbarPresenter();
        var service = new ToastService(new FakeUiDispatcher());
        service.Show(ToastKind.Success, "Stashed", new ToastAction("Pop", () => ran = true));

        service.AttachHost(presenter);

        var toast = Assert.IsType<Snackbar>(presenter.Content);
        var message = Assert.IsType<ToastMessage>(toast.Content);
        Assert.Equal("Pop", message.ActionLabel);
        Assert.True(message.HasAction);
        message.ActionCommand!.Execute(null);
        Assert.True(ran);
    });

    private static Snackbar Applied(Snackbar toast)
    {
        toast.ApplyTemplate();
        toast.Measure(new Size(800, 200));
        return toast;
    }

    private static ContentPresenter Rendered(ToastMessage message)
    {
        var host = new ContentPresenter { Content = message };
        host.ApplyTemplate();
        host.Measure(new Size(800, 200));
        host.Arrange(new Rect(0, 0, 800, 200));
        host.UpdateLayout();
        return host;
    }

    private static Wpf.Ui.Controls.Button ButtonOf(ContentPresenter host)
    {
        return All<Wpf.Ui.Controls.Button>(host).Single();
    }

    private static List<T> All<T>(DependencyObject root)
        where T : DependencyObject
    {
        var found = new List<DependencyObject>();
        Collect(root, found);
        return found.OfType<T>().ToList();
    }

    private static void Collect(DependencyObject parent, List<DependencyObject> found)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            found.Add(child);
            Collect(child, found);
        }
    }

    private sealed class RelayCommandStub : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add
            {
            }

            remove
            {
            }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter)
        {
        }
    }
}
