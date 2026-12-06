using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using cGitDiff.Converters;
using cGitDiff.Menus;
using Wpf.Ui.Controls;
using Button = Wpf.Ui.Controls.Button;
using TextBlock = System.Windows.Controls.TextBlock;
using MenuItem = Wpf.Ui.Controls.MenuItem;
using TextBox = Wpf.Ui.Controls.TextBox;

namespace cGitDiff.Tests.App;

/// <summary>The shared styles and the implicit control styles resolve and apply: font, buttons, menus, list rows, segments, badges.</summary>
[Collection(WpfCollection.Name)]
public sealed class ComponentStyleTests : IDisposable
{
    private const string ChromeFont = "Segoe UI Variable Text, Segoe UI";
    private const int LongBranchNameLength = 120;

    private static readonly string[] SharedStyleKeys =
    [
        "ToolbarSeparatorStyle", "BtnSmallStyle", "BtnSmallSubtleStyle", "BtnSmallAccentStyle", "IbStyle", "IbSmStyle",
        "SegContainerStyle", "SegStyle", "SegRadioStyle", "PaneSplitterStyle", "PageHeaderStyle", "PageTitleStyle",
        "TableHeaderStyle", "TableHeaderTextStyle", "GroupHeaderStyle", "GroupHeaderTextStyle", "StatusBadgeStyle",
        "ListRowStyle", "KbdStyle", "EmptyStatePanelStyle", "EmptyStateTitleStyle", "EmptyStateTextStyle", "Dim3TextStyle",
        "FieldLabelStyle", "FieldErrorTextStyle", "MenuHeaderStyle", "PaneVSplitStyle", "PaneHSplitStyle", "ComboBoxSmallStyle", "ListRowPlainStyle", "PathIconStyle", "PathIconSmStyle", "StatusProgressStyle",
        "SecondaryTitleBarStyle", "DialogTitleBarStyle",
    ];

    private readonly WpfAppFixture wpf;

    public ComponentStyleTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public Task EverySharedStyleKey_ResolvesToAStyle_OrATemplate() => wpf.RunAsync(() =>
    {
        foreach (var key in SharedStyleKeys)
        {
            Assert.IsType<Style>(Application.Current.Resources[key]);
        }

        Assert.IsType<DataTemplate>(Application.Current.Resources["AvatarTemplate"]);
    });

    [Fact]
    public Task Windows_MenusAndTooltips_UseTheChromeFont() => wpf.RunAsync(() =>
    {
        var window = Applied(new FluentWindow());
        var menu = Applied(new ContextMenu());
        var tip = Applied(new ToolTip());

        Assert.True(window.FontFamily.Source == ChromeFont, $"window font {window.FontFamily.Source}");
        Assert.True(menu.FontFamily.Source == ChromeFont, $"menu font {menu.FontFamily.Source}");
        Assert.Equal(13, menu.FontSize);
        Assert.True(tip.FontFamily.Source == ChromeFont, $"tip font {tip.FontFamily.Source}");
        Assert.Equal(12, tip.FontSize);
    });

    [Fact]
    public Task AButton_PerAppearance_DrawsTheDemosFills() => wpf.RunAsync(() =>
    {
        var resources = Application.Current.Resources;
        var primary = Applied(new Button { Appearance = ControlAppearance.Primary, Content = "Commit" });
        var transparent = Applied(new Button { Appearance = ControlAppearance.Transparent, Content = "Fetch" });
        var secondary = Applied(new Button { Appearance = ControlAppearance.Secondary, Content = "Cancel" });
        var danger = Applied(new Button { Appearance = ControlAppearance.Danger, Content = "Discard" });

        Assert.Same(resources["AccentBrush"], primary.Background);
        Assert.Same(resources["OnAccentBrush"], primary.Foreground);
        Assert.Same(resources["HoverBrush"], transparent.MouseOverBackground);
        Assert.Same(resources["PressBrush"], transparent.PressedBackground);
        Assert.Equal(Brushes.Transparent.Color, Assert.IsType<SolidColorBrush>(transparent.BorderBrush).Color);
        Assert.Same(resources["CtrlBrush"], secondary.Background);
        Assert.Same(resources["CtrlHoverBrush"], secondary.MouseOverBackground);
        Assert.Same(resources["DangerFillBrush"], danger.Background);
        Assert.Same(resources["OnDangerFillBrush"], danger.Foreground);
    });

    [Fact]
    public Task AButton_ShowsAnIconAtSixteen_AndTheSmallIconButtonAtTwelve() => wpf.RunAsync(() =>
    {
        var normal = Applied(new Button { Icon = new SymbolIcon(SymbolRegular.Add24), Content = "New" });
        var small = Applied(new Button { Style = (Style)Application.Current.Resources["IbSmStyle"], Icon = new SymbolIcon(SymbolRegular.Add24) });
        var icon = Applied(new Button { Style = (Style)Application.Current.Resources["IbStyle"], Icon = new SymbolIcon(SymbolRegular.Add24) });

        Assert.Equal(16, IconSizeOf(normal));
        Assert.Equal(12, IconSizeOf(small));
        Assert.Equal(16, IconSizeOf(icon));
        Assert.Equal(22, small.Width);
        Assert.Equal(22, small.Height);
        Assert.Equal(28, icon.Width);
        Assert.Equal(ControlAppearance.Transparent, icon.Appearance);
    });

    [Theory]
    [InlineData("BtnSmallStyle")]
    [InlineData("BtnSmallSubtleStyle")]
    [InlineData("BtnSmallAccentStyle")]
    public Task TheSmallButtons_ShowTheirIconAtTwelve_LikeTheDemosIcSm(string key) => wpf.RunAsync(() =>
    {
        var small = Applied(new Button { Style = (Style)Application.Current.Resources[key], Icon = new SymbolIcon(SymbolRegular.Add24), Content = "Stage all" });

        Assert.Equal(12, IconSizeOf(small));
    });

    [Fact]
    public Task TheSmallButtons_Are24High_AndTheAccentOneIsPrimary() => wpf.RunAsync(() =>
    {
        var small = Applied(new Button { Style = (Style)Application.Current.Resources["BtnSmallStyle"], Content = "Retry" });
        var subtle = Applied(new Button { Style = (Style)Application.Current.Resources["BtnSmallSubtleStyle"], Content = "Retry" });
        var accent = Applied(new Button { Style = (Style)Application.Current.Resources["BtnSmallAccentStyle"], Content = "Retry" });

        Assert.Equal(24, small.Height);
        Assert.Equal(12, small.FontSize);
        Assert.Equal(ControlAppearance.Transparent, subtle.Appearance);
        Assert.Equal(ControlAppearance.Primary, accent.Appearance);
        Assert.Equal(24, accent.Height);
    });

    [Fact]
    public Task APickedSegment_IsARaisedCard_NotTheSolidAccent() => wpf.RunAsync(() =>
    {
        var resources = Application.Current.Resources;
        var off = Applied(new ToggleButton { Style = (Style)resources["SegStyle"], Content = "Graph", IsChecked = false });
        var on = Applied(new ToggleButton { Style = (Style)resources["SegStyle"], Content = "Global", IsChecked = true });
        var radio = Applied(new RadioButton { Style = (Style)resources["SegRadioStyle"], Content = "All", IsChecked = true });

        Assert.Equal(Brushes.Transparent.Color, Assert.IsType<SolidColorBrush>(RootOf(off).Background).Color);
        Assert.Null(RootOf(off).Effect);
        Assert.Same(resources["CardSolidBrush"], RootOf(on).Background);
        Assert.Same(resources["SegOnShadowEffect"], RootOf(on).Effect);
        Assert.Same(resources["T1Brush"], on.Foreground);
        Assert.Same(resources["CardSolidBrush"], RootOf(radio).Background);
        Assert.Equal(24, on.Height);
    });

    [Fact]
    public Task AToggleButton_WhenChecked_IsTheSelectedFill_NotTheAccent() => wpf.RunAsync(() =>
    {
        var toggle = Applied(new ToggleButton { Content = "-S", IsChecked = true });

        Assert.Same(Application.Current.Resources["SelBrush"], RootOf(toggle).Background);
    });

    [Theory]
    [InlineData("M", "StatusModifiedSoftBrush", "StatusModifiedBrush")]
    [InlineData("A", "OkSoftBrush", "OkBrush")]
    [InlineData("D", "DangerSoftBrush", "DangerBrush")]
    [InlineData("R", "StatusRenamedSoftBrush", "StatusRenamedBrush")]
    [InlineData("U", "DangerFillBrush", "OnDangerFillBrush")]
    public Task TheStatusBadge_UsesTheTileAndLetterColorOfItsLetter(string letter, string tile, string ink) => wpf.RunAsync(() =>
    {
        var resources = Application.Current.Resources;
        var badge = new Border { Style = (Style)resources["StatusBadgeStyle"], Tag = letter, Child = new TextBlock { Text = letter } };
        badge.Measure(new Size(100, 100));

        Assert.Same(resources[tile], badge.Background);
        Assert.Same(resources[ink], TextElement.GetForeground(badge));
        Assert.Equal(18, badge.Width);
        Assert.Equal(18, badge.Height);
    });

    [Fact]
    public Task ACheckBox_HasNoMinimumWidth_SoTheOptionsFitOneRow() => wpf.RunAsync(() =>
    {
        var box = Applied(new CheckBox { Content = "Skip hooks" });

        Assert.Equal(0, box.MinWidth);
        Assert.Equal(74, (double)Application.Current.Resources["TextAreaMinHeight"]);
    });

    [Theory]
    [InlineData("squash")]
    [InlineData("reword")]
    [InlineData("fixup")]
    public Task ASmallComboBox_At92Pixels_ShowsTheRebaseActionWordsInFull(string word) => wpf.RunAsync(() =>
    {
        var box = new ComboBox
        {
            Style = (Style)Application.Current.Resources["ComboBoxSmallStyle"],
            Width = 92,
            Height = 28,
            ItemsSource = new[] { word },
            SelectedIndex = 0,
        };
        var host = new Border { Child = box };
        host.Measure(new Size(300, 100));
        host.Arrange(new Rect(0, 0, 300, 100));
        host.UpdateLayout();
        var text = new FormattedText(word, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(box.FontFamily, box.FontStyle, box.FontWeight, box.FontStretch), box.FontSize, Brushes.Black, 1.0);
        var shown = Descendants(box).OfType<ContentPresenter>().First(presenter => presenter.Content is string content && content == word);

        Assert.True(shown.ActualWidth >= text.Width, $"{word} needs {text.Width} but its box is {shown.ActualWidth} wide");
    });

    [Fact]
    public Task APathIcon_DrawsInsideItsSixteenBox_InTheTextColor_AndShrinksToTwelve() => wpf.RunAsync(() =>
    {
        var resources = Application.Current.Resources;
        var brush = new SolidColorBrush(Colors.Red);

        foreach (var key in new[] { "IconCommitGeometry", "IconPickGeometry", "IconBisectGeometry", "IconCrosshairGeometry" })
        {
            var geometry = Assert.IsAssignableFrom<Geometry>(resources[key]);
            var icon = new System.Windows.Shapes.Path { Style = (Style)resources["PathIconStyle"], Data = geometry };
            var host = new Border { Child = icon };
            System.Windows.Documents.TextElement.SetForeground(host, brush);
            host.Measure(new Size(40, 40));

            Assert.True(new Rect(0, 0, 16, 16).Contains(geometry.Bounds), key);
            Assert.Equal(16, icon.Width);
            Assert.Equal(1.25, icon.StrokeThickness);
            Assert.Same(brush, icon.Stroke);
        }

        var small = new System.Windows.Shapes.Path { Style = (Style)resources["PathIconSmStyle"], Data = (Geometry)resources["IconBisectGeometry"] };
        small.Measure(new Size(40, 40));

        Assert.Equal(12, small.DesiredSize.Width, 3);
    });

    [Fact]
    public Task APlainListRow_NeverShowsTheAccentBar_WhenSelected() => wpf.RunAsync(() =>
    {
        var plain = Applied(new ListBoxItem { Content = "row", IsSelected = true, Style = (Style)Application.Current.Resources["ListRowPlainStyle"] });
        var normal = Applied(new ListBoxItem { Content = "row", IsSelected = true });

        Assert.Equal(Visibility.Collapsed, BarOf(plain).Visibility);
        Assert.Equal(Visibility.Visible, BarOf(normal).Visibility);
        Assert.Same(Application.Current.Resources["SelBrush"], ((Border)plain.Template.FindName("Row", plain)).Background);
    });

    [Fact]
    public Task AProgressBar_IsTheDemosTrackAndFill_AndTheStatusOneIs110By3() => wpf.RunAsync(() =>
    {
        var resources = Application.Current.Resources;
        var bar = Applied(new System.Windows.Controls.ProgressBar { Value = 40 });
        var status = Applied(new System.Windows.Controls.ProgressBar { Style = (Style)resources["StatusProgressStyle"], Value = 40 });

        Assert.Same(resources["AccentBrush"], bar.Foreground);
        Assert.Same(resources["SelBrush"], bar.Background);
        Assert.Equal(new Thickness(0), bar.BorderThickness);
        Assert.Equal(110, status.Width);
        Assert.Equal(3, status.Height);
    });

    [Fact]
    public Task TheFindBar_IsAFloatingFlyout_WithTheDemosMatchColour() => wpf.RunAsync(() =>
    {
        var resources = Application.Current.Resources;
        var style = (Style)resources["SearchPanelStyle"];
        var template = (ControlTemplate)style.Setters.OfType<Setter>().Single(setter => setter.Property == Control.TemplateProperty).Value;
        var surface = (Border)template.LoadContent();
        var marker = style.Setters.OfType<Setter>().Single(setter => setter.Property == ICSharpCode.AvalonEdit.Search.SearchPanel.MarkerBrushProperty);

        Assert.Same(resources["FlyoutBrush"], surface.Background);
        Assert.Same(resources["StrokeBrush"], surface.BorderBrush);
        Assert.Equal(new CornerRadius(8), surface.CornerRadius);
        Assert.Same(resources["ShadowEffect"], surface.Effect);
        Assert.Equal("SearchPanelMarkerBrush", ((DynamicResourceExtension)marker.Value).ResourceKey);
        Assert.Equal(((SolidColorBrush)resources["LineselBrush"]).Color, ((SolidColorBrush)resources["SearchPanelMarkerBrush"]).Color);
    });

    [Fact]
    public Task AKeycap_IsTheDemosKbd_WithATwoPixelBottomEdge() => wpf.RunAsync(() =>
    {
        var resources = Application.Current.Resources;
        var text = new TextBlock { Text = "Ctrl" };
        var keycap = new Border { Style = (Style)resources["KbdStyle"], Child = text };
        keycap.Measure(new Size(100, 100));

        Assert.Same(resources["CardBrush"], keycap.Background);
        Assert.Same(resources["DividerBrush"], keycap.BorderBrush);
        Assert.Equal(new Thickness(1, 1, 1, 2), keycap.BorderThickness);
        Assert.Equal(new Thickness(4, 0, 4, 0), keycap.Padding);
        Assert.Equal(new CornerRadius(4), keycap.CornerRadius);
        Assert.Equal(11, text.FontSize);
        Assert.Same(resources["T2Brush"], text.Foreground);
    });

    [Fact]
    public Task ThePaneSplitters_OverlapTheirNeighbours_ByTheDemosMargins() => wpf.RunAsync(() =>
    {
        var resources = Application.Current.Resources;
        var vertical = new System.Windows.Controls.GridSplitter { Style = (Style)resources["PaneVSplitStyle"] };
        var horizontal = new System.Windows.Controls.GridSplitter { Style = (Style)resources["PaneHSplitStyle"] };

        Assert.Equal(new Thickness(-2, 0, -3, 0), vertical.Margin);
        Assert.Equal(5, vertical.Width);
        Assert.Equal(new Thickness(0, -3, 0, -2), horizontal.Margin);
        Assert.Equal(5, horizontal.Height);
    });

    [Fact]
    public Task ASmallComboBox_KeepsRoomForTheArrowAndTheText() => wpf.RunAsync(() =>
    {
        var box = Applied(new ComboBox { Style = (Style)Application.Current.Resources["ComboBoxSmallStyle"], Height = 28 });

        Assert.Equal(new Thickness(8, 0, 0, 0), box.Padding);
        Assert.Equal(24, box.MinHeight);
        Assert.Equal(VerticalAlignment.Center, box.VerticalContentAlignment);
    });

    [Fact]
    public Task EverySecondaryTitleBar_GetsItsOwnLogo_AndTheButtonsOfItsKind() => wpf.RunAsync(() =>
    {
        var resources = Application.Current.Resources;
        var first = new Wpf.Ui.Controls.TitleBar { Style = (Style)resources["SecondaryTitleBarStyle"] };
        var second = new Wpf.Ui.Controls.TitleBar { Style = (Style)resources["SecondaryTitleBarStyle"] };
        var dialog = new Wpf.Ui.Controls.TitleBar { Style = (Style)resources["DialogTitleBarStyle"] };

        Assert.NotNull(first.Icon);
        Assert.NotSame(first.Icon, second.Icon);
        Assert.False(first.ShowMinimize);
        Assert.True(first.ShowMaximize);
        Assert.NotNull(dialog.Icon);
        Assert.False(dialog.ShowMaximize);
        Assert.False(dialog.CanMaximize);
        Assert.Equal(new Thickness(12, 0, 0, 0), first.Padding);
    });

    [Fact]
    public Task TheTitleBars_HaveAnEighteenPixelLogoTenPixelsFromTheTitle_AndCaptionButtonsAsHighAsTheBar() => wpf.RunAsync(() =>
    {
        var resources = Application.Current.Resources;
        var main = Applied(new Wpf.Ui.Controls.TitleBar { Style = (Style)resources[typeof(Wpf.Ui.Controls.TitleBar)], Title = "cGitDiff", Icon = (Wpf.Ui.Controls.IconElement)resources["TitleBarLogoIcon"] });
        var secondary = Applied(new Wpf.Ui.Controls.TitleBar { Title = "Compare", Style = (Style)resources["SecondaryTitleBarStyle"] });
        var bare = Applied(new Wpf.Ui.Controls.TitleBar { Style = (Style)resources[typeof(Wpf.Ui.Controls.TitleBar)], Title = "No logo" });

        Assert.Equal(40, main.Height);
        Assert.Equal(32, secondary.Height);
        foreach (var bar in new[] { main, secondary })
        {
            var icon = (FrameworkElement)bar.Template.FindName("PART_Icon", bar);
            var close = (FrameworkElement)bar.Template.FindName("PART_CloseButton", bar);

            Assert.Equal(18, icon.Height);
            Assert.Equal(new Thickness(0, 0, 10, 0), icon.Margin);
            Assert.Equal(46, close.Width);
            Assert.Equal(bar.Height, close.Height);
        }

        Assert.Equal(Visibility.Collapsed, ((FrameworkElement)bare.Template.FindName("PART_Icon", bare)).Visibility);
        Assert.Equal(new Thickness(0), ((FrameworkElement)bare.Template.FindName("PART_Icon", bare)).Margin);
    });

    [Fact]
    public Task AListAndATree_DrawTheirTextInTheThemesInk_AndATreeRowIsThirtyHigh() => wpf.RunAsync(() =>
    {
        var resources = Application.Current.Resources;
        var list = Applied(new ListBox());
        var tree = Applied(new TreeView());
        var row = Applied(new System.Windows.Controls.TreeViewItem { Header = "Changes" });

        Assert.Same(resources["T1Brush"], list.Foreground);
        Assert.Same(resources["T1Brush"], tree.Foreground);
        Assert.Equal(new Thickness(4, 6, 4, 6), row.Padding);
        Assert.Equal(13, row.FontSize);
        Assert.Equal(new CornerRadius(4), row.GetValue(Border.CornerRadiusProperty));
    });

    [Fact]
    public Task AListRow_IsThirtyHigh_ShowsTheAccentBarOnlyWhenSelected() => wpf.RunAsync(() =>
    {
        var resources = Application.Current.Resources;
        var idle = Applied(new ListBoxItem { Content = "row" });
        var picked = Applied(new ListBoxItem { Content = "row", IsSelected = true });

        Assert.Equal(30, idle.MinHeight);
        Assert.Equal(Visibility.Collapsed, BarOf(idle).Visibility);
        Assert.Equal(Visibility.Visible, BarOf(picked).Visibility);
        Assert.Same(resources["AccentBrush"], BarOf(picked).Background);
        Assert.Same(resources["SelBrush"], ((Border)picked.Template.FindName("Row", picked)).Background);
        Assert.Equal(3, BarOf(picked).Width);
    });

    [Fact]
    public Task AMenu_IsTheDemosFlyout_WithItsItems() => wpf.RunAsync(() =>
    {
        var resources = Application.Current.Resources;
        var menu = MenuBuilder.BuildContextMenu(
        [
            new MenuItemModel { Header = "Checkout", Icon = SymbolRegular.Add24, ShortcutText = "Ctrl+K" },
            new MenuItemModel { Header = "Light", IsChecked = true, RadioGroup = "Theme" },
            MenuItemModel.Separator(),
            new MenuItemModel { Header = "Delete", IsDanger = true },
        ]);
        Applied(menu);
        var surface = (Border)menu.Template.FindName("Surface", menu);
        var checkout = (MenuItem)menu.Items[0];
        var light = (MenuItem)menu.Items[1];
        Applied(checkout);
        Applied(light);

        Assert.Same(resources["FlyoutBrush"], surface.Background);
        Assert.Same(resources["StrokeBrush"], surface.BorderBrush);
        Assert.Same(resources["ShadowEffect"], surface.Effect);
        Assert.Equal(220, menu.MinWidth);
        Assert.Equal(new CornerRadius(8), surface.CornerRadius);
        Assert.Equal(Visibility.Collapsed, ((FrameworkElement)checkout.Template.FindName("CheckIcon", checkout)).Visibility);
        Assert.Equal(Visibility.Visible, ((FrameworkElement)light.Template.FindName("CheckIcon", light)).Visibility);
        Assert.Equal(Visibility.Collapsed, ((FrameworkElement)light.Template.FindName("IconHost", light)).Visibility);
        Assert.Equal("Ctrl+K", ((TextBlock)checkout.Template.FindName("Shortcut", checkout)).Text);
        Assert.Equal(32, ((Border)checkout.Template.FindName("Row", checkout)).Height);
    });

    [Fact]
    public Task AMenu_GrowsToFitALongBranchName_InsteadOfClippingIt() => wpf.RunAsync(() =>
    {
        var header = $"Merge feature/{new string('x', LongBranchNameLength)} into main…";
        var menu = MenuBuilder.BuildContextMenu([new MenuItemModel { Header = header, Icon = SymbolRegular.BranchFork24 }]);
        Applied(menu);
        menu.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        menu.Arrange(new Rect(menu.DesiredSize));
        var item = (MenuItem)menu.Items[0];
        var headerHost = (ContentPresenter)item.Template.FindName("HeaderHost", item);
        var fullText = new TextBlock { Text = header, FontFamily = item.FontFamily, FontSize = item.FontSize };
        fullText.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        Assert.True(double.IsPositiveInfinity(menu.MaxWidth), $"menu max width {menu.MaxWidth}");
        Assert.True(headerHost.ActualWidth >= fullText.DesiredSize.Width, $"header {headerHost.ActualWidth} < text {fullText.DesiredSize.Width}");
    });

    [Fact]
    public Task AField_IsThirtyTwoHigh_WithTheDemosPadding() => wpf.RunAsync(() =>
    {
        var single = Applied(new TextBox());
        var multi = Applied(new TextBox { AcceptsReturn = true });

        Assert.Equal(32, single.MinHeight);
        Assert.Equal(new Thickness(10, 0, 10, 0), single.Padding);
        Assert.Equal(new Thickness(10, 6, 10, 6), multi.Padding);
    });

    [Fact]
    public Task TheAvatarTemplate_ShowsTheInitialsOnThePaletteColorOfTheName() => wpf.RunAsync(() =>
    {
        var resources = Application.Current.Resources;
        var host = new ContentControl { Content = "Ada Lovelace", ContentTemplate = (DataTemplate)resources["AvatarTemplate"] };
        host.ApplyTemplate();
        host.Measure(new Size(100, 100));
        host.Arrange(new Rect(0, 0, 100, 100));
        host.UpdateLayout();
        var border = (Border)VisualTreeHelper.GetChild(VisualTreeHelper.GetChild(host, 0), 0);
        var letters = (TextBlock)border.Child;

        Assert.Equal("AL", letters.Text);
        Assert.Equal(20, border.Width);
        Assert.Equal(20, border.Height);
        Assert.Same(resources[$"AvatarPalette{ConverterAvatarName.PaletteIndex("Ada Lovelace")}Brush"], border.Background);
    });

    [Theory]
    [InlineData("Ada Lovelace", "AL")]
    [InlineData("john.smith.jr", "JS")]
    [InlineData("  x ", "X")]
    [InlineData("ada", "A")]
    [InlineData("", "")]
    public void TheAvatarInitials_AreTheFirstLettersOfTheFirstTwoWords(string name, string expected)
    {
        Assert.Equal(expected, ConverterAvatarName.Initials(name));
    }

    [Theory]
    [InlineData("A", 5)]
    [InlineData("Ab", 1)]
    [InlineData("", 0)]
    public void TheAvatarColor_IsTheDemosHashModuloSix(string name, int expected)
    {
        Assert.Equal(expected, ConverterAvatarName.PaletteIndex(name));
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            yield return child;

            foreach (var nested in Descendants(child))
            {
                yield return nested;
            }
        }
    }

    private static T Applied<T>(T control)
        where T : Control
    {
        control.BeginInit();
        control.EndInit();
        control.ApplyTemplate();
        control.Measure(new Size(400, 200));
        return control;
    }

    private static Border RootOf(Control control)
    {
        return (Border)control.Template.FindName("Root", control);
    }

    private static Border BarOf(Control control)
    {
        return (Border)control.Template.FindName("Bar", control);
    }

    private static double IconSizeOf(Button button)
    {
        var host = (ContentPresenter)button.Template.FindName("IconHost", button);
        return TextElement.GetFontSize(host);
    }
}
