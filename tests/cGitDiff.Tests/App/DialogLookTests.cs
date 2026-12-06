using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using cGitDiff.Dialogs;
using Wpf.Ui.Controls;

namespace cGitDiff.Tests.App;

/// <summary>The dialog is the demo's .dlg: the body on the layer, a footer band with right-aligned buttons of their natural width, and the danger fill.</summary>
[Collection(WpfCollection.Name)]
public sealed class DialogLookTests : IDisposable
{
    private const int TopPrecision = 3;

    private readonly WpfAppFixture wpf;

    public DialogLookTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public Task TheFooter_IsABandUnderADivider_WithButtonsAtTheRightAtTheirNaturalWidth() => wpf.RunAsync(() =>
    {
        var resources = Application.Current.Resources;
        var dialog = Shown(Dialog("Delete branch", "Delete", "Cancel"));
        var footer = (Border)Part(dialog, "FooterBorder");
        var primary = (Wpf.Ui.Controls.Button)Part(dialog, "PrimaryButton");
        var close = (Wpf.Ui.Controls.Button)Part(dialog, "CloseButton");

        Assert.Same(resources["DialogFooterBrush"], footer.Background);
        Assert.Same(resources["DividerBrush"], footer.BorderBrush);
        Assert.Equal(new Thickness(0, 1, 0, 0), footer.BorderThickness);
        Assert.Equal(new Thickness(24), footer.Padding);
        Assert.Equal(120, primary.ActualWidth);
        Assert.Equal(120, close.ActualWidth);
        Assert.Equal(Visibility.Collapsed, Part(dialog, "SecondaryButton").Visibility);
        Assert.True(footer.ActualWidth - close.TranslatePoint(new Point(close.ActualWidth, 0), footer).X <= 24.5, "the buttons sit at the right edge of the footer");
        Assert.True(primary.TranslatePoint(new Point(0, 0), footer).X > footer.ActualWidth / 3, "the buttons do not stretch across the footer");
    });

    [Fact]
    public Task TheBody_IsTheLayerWithTheDemosOutline_AndTheTitleTheDisplayFont() => wpf.RunAsync(() =>
    {
        var resources = Application.Current.Resources;
        var dialog = Shown(Dialog("Delete branch", "Delete", "Cancel"));
        var body = (Border)Part(dialog, "DialogCard");
        var title = (ContentPresenter)Part(dialog, "TitlePresenter");

        Assert.Same(resources["LayerSolidBrush"], body.Background);
        Assert.Same(resources["StrokeBrush"], body.BorderBrush);
        Assert.Same(resources["ShadowDlgEffect"], body.Effect);
        Assert.Equal(new CornerRadius(8), body.CornerRadius);
        Assert.Equal(new Thickness(0, 0, 0, 12), title.Margin);
        Assert.Equal(20, System.Windows.Documents.TextElement.GetFontSize(title));
        Assert.Equal(FontWeights.SemiBold, System.Windows.Documents.TextElement.GetFontWeight(title));
        Assert.Same(resources["DisplayFontFamily"], System.Windows.Documents.TextElement.GetFontFamily(title));
    });

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public Task ADialogWithoutATitle_HasNoTitleBand_AndTheBodyStartsAtItsPadding(string? title) => wpf.RunAsync(() =>
    {
        var dialog = Shown(Dialog(title!, "Copy", "Close"));
        var body = (Border)Part(dialog, "DialogCard");
        var padding = (Thickness)Application.Current.Resources["DialogBodyPadding"];

        Assert.Equal(Visibility.Collapsed, Part(dialog, "TitlePresenter").Visibility);
        Assert.Equal(0, Part(dialog, "TitlePresenter").ActualHeight);
        var contentTop = ((FrameworkElement)dialog.Content).TranslatePoint(new Point(0, 0), body).Y;
        Assert.Equal(body.BorderThickness.Top + padding.Top, contentTop, TopPrecision);
    });

    [Fact]
    public Task ADialogWithATitle_KeepsTheTitleBandAboveTheBody() => wpf.RunAsync(() =>
    {
        var dialog = Shown(Dialog("Delete branch", "Delete", "Cancel"));
        var body = (Border)Part(dialog, "DialogCard");
        var title = Part(dialog, "TitlePresenter");
        var padding = (Thickness)Application.Current.Resources["DialogBodyPadding"];

        Assert.Equal(Visibility.Visible, title.Visibility);
        Assert.True(title.ActualHeight > 0, "the title takes its own row");
        var contentTop = ((FrameworkElement)dialog.Content).TranslatePoint(new Point(0, 0), body).Y;
        Assert.Equal(body.BorderThickness.Top + padding.Top + title.ActualHeight + title.Margin.Bottom, contentTop, TopPrecision);
    });

    [Fact]
    public Task ThePrimaryButtonOfADangerousDialog_DrawsTheDangerFill() => wpf.RunAsync(() =>
    {
        var dialog = Dialog("Discard changes", "Discard", "Cancel");
        dialog.PrimaryButtonAppearance = ControlAppearance.Danger;
        Shown(dialog);
        var fill = (Border)((Wpf.Ui.Controls.Button)Part(dialog, "PrimaryButton")).Template.FindName("Root", Part(dialog, "PrimaryButton"));

        Assert.Equal(((SolidColorBrush)Application.Current.Resources["DangerFillBrush"]).Color, ((SolidColorBrush)fill.Background).Color);
    });

    [Fact]
    public Task TheErrorDetails_AreAPlainFlistBlock_NotAnExpander() => wpf.RunAsync(() =>
    {
        var resources = Application.Current.Resources;
        var withDetails = Laid(new DialogMessageContent { DataContext = new DialogMessageViewModel("Push failed", [], "git push\nexit code 1", new FakeClipboard()) });
        var without = Laid(new DialogMessageContent { DataContext = new DialogMessageViewModel("Done", [], null, new FakeClipboard()) });

        Assert.Empty(All<Expander>(withDetails));
        var box = All<System.Windows.Controls.TextBox>(withDetails).Single();
        Assert.Equal("git push\nexit code 1", box.Text);
        Assert.True(box.IsReadOnly);
        Assert.Equal(12, box.FontSize);
        Assert.Same(resources["MonoFontFamily"], box.FontFamily);
        Assert.Equal(Visibility.Visible, ((FrameworkElement)box.Parent).Visibility);
        Assert.DoesNotContain(All<System.Windows.Controls.TextBox>(without), hidden => hidden.IsVisible);
    });

    [Theory]
    [InlineData("PrimaryButton", ContentDialogButton.Primary)]
    [InlineData("CloseButton", ContentDialogButton.Close)]
    public Task AFooterButton_RaisesTheButtonClickOfItsKind(string name, ContentDialogButton expected) => wpf.RunAsync(() =>
    {
        var dialog = Shown(Dialog("Delete branch", "Delete", "Cancel"));
        ContentDialogButton? clicked = null;
        dialog.ButtonClicked += (_, args) => clicked = args.Button;
        var button = (Wpf.Ui.Controls.Button)Part(dialog, name);

        button.Command.Execute(button.CommandParameter);

        Assert.Equal(expected, clicked);
    });

    private static FrameworkElement Laid(FrameworkElement element)
    {
        element.Measure(new Size(540, 800));
        element.Arrange(new Rect(0, 0, 540, 800));
        element.UpdateLayout();
        return element;
    }

    private static List<T> All<T>(DependencyObject root)
        where T : DependencyObject
    {
        var found = new List<T>();
        Collect(root, found);
        return found;
    }

    private static void Collect<T>(DependencyObject parent, List<T> found)
        where T : DependencyObject
    {
        if (parent is T match)
        {
            found.Add(match);
        }

        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            Collect(VisualTreeHelper.GetChild(parent, index), found);
        }
    }

    private static ContentDialog Dialog(string title, string primary, string close)
    {
        return new ContentDialog(new ContentDialogHost())
        {
            Title = title,
            Content = new System.Windows.Controls.TextBlock { Text = "This cannot be undone." },
            PrimaryButtonText = primary,
            CloseButtonText = close,
        };
    }

    private static ContentDialog Shown(ContentDialog dialog)
    {
        dialog.ApplyTemplate();
        dialog.Measure(new Size(900, 700));
        dialog.Arrange(new Rect(0, 0, 900, 700));
        dialog.UpdateLayout();
        return dialog;
    }

    private static FrameworkElement Part(ContentDialog dialog, string name)
    {
        return (FrameworkElement)dialog.Template.FindName(name, dialog);
    }
}
