using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Shell;

/// <summary>The bare input of the palette, the pickers and the git log puts its caret where its placeholder text starts.</summary>
[Collection(WpfCollection.Name)]
public sealed class ShellBareInputTests
{
    private const double InputWidth = 300;
    private const double InputHeight = 40;
    private const double Tolerance = 0.5;

    private readonly WpfAppFixture wpf;

    public ShellBareInputTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    private static T Resource<T>(string key)
    {
        return (T)Application.Current.Resources[key];
    }

    private static async Task<Wpf.Ui.Controls.TextBox> LaidOutAsync(Thickness padding)
    {
        var box = new Wpf.Ui.Controls.TextBox
        {
            Style = Resource<Style>("ShellBareInputStyle"),
            Padding = padding,
            Width = InputWidth,
            Height = InputHeight,
            PlaceholderText = "Filter stashes",
        };
        box.Measure(new Size(InputWidth, InputHeight));
        box.Arrange(new Rect(0, 0, InputWidth, InputHeight));
        box.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        return box;
    }

    [Theory]
    [InlineData("PickerQueryPadding")]
    [InlineData("PaletteQueryPadding")]
    [InlineData("ThicknessNone")]
    public Task TheCaret_StartsWhereThePlaceholderTextStarts_OncePastThePadding(string paddingKey) => wpf.RunAsync(async () =>
    {
        var padding = Resource<Thickness>(paddingKey);
        var box = await LaidOutAsync(padding);
        var placeholder = (TextBlock)box.Template.FindName("Placeholder", box);
        var placeholderText = placeholder.TranslatePoint(new Point(placeholder.Padding.Left, 0), box).X;

        var caret = box.GetRectFromCharacterIndex(0).X;

        Assert.Equal(placeholderText, caret, Tolerance);
        Assert.Equal(padding.Left + Resource<Thickness>("ShellBareInputTextInset").Left, caret, Tolerance);
    });

    [Fact]
    public Task ThePickerQuery_StartsAtTheRowIcons_AndThePaletteQuery_AtTheRowText() => wpf.RunAsync(async () =>
    {
        var picker = await LaidOutAsync(Resource<Thickness>("PickerQueryPadding"));
        var palette = await LaidOutAsync(Resource<Thickness>("PaletteQueryPadding"));
        var pickerRowIcon = Resource<Thickness>("ThicknessSm").Left + Resource<Thickness>("PickerRowPadding").Left;
        var paletteRowText = Resource<Thickness>("PaletteListPadding").Left + Resource<Thickness>("ThicknessHorizontalLg").Left;

        Assert.Equal(pickerRowIcon, picker.GetRectFromCharacterIndex(0).X, Tolerance);
        Assert.Equal(paletteRowText, palette.GetRectFromCharacterIndex(0).X, Tolerance);
    });
}
