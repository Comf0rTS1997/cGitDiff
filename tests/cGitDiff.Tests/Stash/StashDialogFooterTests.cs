using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using cGitDiff.Dialogs;
using cGitDiff.Tests.App;
using Wpf.Ui.Controls;

namespace cGitDiff.Tests.Pickers;

/// <summary>The Show changes dialog ends in Pop, Apply and an accent Close, as the demo does.</summary>
[Collection(WpfCollection.Name)]
public sealed class StashDialogFooterTests
{
    private readonly WpfAppFixture wpf;

    public StashDialogFooterTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    [Fact]
    public Task TheFooter_HasPopThenApplyThenAnAccentClose() => wpf.RunAsync(() =>
    {
        var dialog = new ContentDialog(new ContentDialogHost())
        {
            Title = "stash@{0}",
            Content = new System.Windows.Controls.TextBlock { Text = "body" },
            PrimaryButtonText = "Pop",
            CloseButtonText = "Close",
        };
        DialogService.AddSecondaryButton(dialog, new CustomDialogRequest("stash@{0}", dialog.Content, "Pop", "Close") { SecondaryText = "Apply", SecondaryConfirms = true });

        dialog.ApplyTemplate();
        dialog.Measure(new Size(1200, 700));
        dialog.Arrange(new Rect(0, 0, 1200, 700));
        dialog.UpdateLayout();
        var pop = (Wpf.Ui.Controls.Button)Part(dialog, "PrimaryButton");
        var apply = (Wpf.Ui.Controls.Button)Part(dialog, "SecondaryButton");
        var close = (Wpf.Ui.Controls.Button)Part(dialog, "CloseButton");
        var footer = (FrameworkElement)Part(dialog, "FooterBorder");

        Assert.Equal(Visibility.Visible, apply.Visibility);
        Assert.Equal(["Pop", "Apply", "Close"], new[] { pop, apply, close }.OrderBy(button => button.TranslatePoint(new Point(0, 0), footer).X).Select(button => (string)button.Content));
        Assert.Equal(ControlAppearance.Secondary, pop.Appearance);
        Assert.Equal(ControlAppearance.Secondary, apply.Appearance);
        Assert.Equal(ControlAppearance.Primary, close.Appearance);
        Assert.Equal(ContentDialogButton.Close, dialog.DefaultButton);
        Assert.Equal(((SolidColorBrush)Application.Current.Resources["AccentBrush"]).Color, ((SolidColorBrush)((Border)close.Template.FindName("Root", close)).Background).Color);
        return Task.CompletedTask;
    });

    private static FrameworkElement Part(ContentDialog dialog, string name)
    {
        return (FrameworkElement)dialog.Template.FindName(name, dialog);
    }
}
