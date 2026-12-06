using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Extensions.DependencyInjection;
using Wpf.Ui.Controls;
using Wpf.Ui.Markup;

namespace cGitDiff.Tests.App;

/// <summary>The implicit overrides of the WPF-UI controls build from a cold dictionary whatever the order their styles are first used in, and each ends in WPF-UI's own style.</summary>
[Collection(WpfCollection.Name)]
public sealed partial class ControlStyleOverrideTests : IDisposable
{
    // Each overridden control with the key of the WPF-UI style under it; the title bar types have a type key only.
    private static readonly (Type Control, object WpfUiKey)[] Overrides =
    [
        (typeof(Window), "DefaultWindowStyle"), (typeof(FluentWindow), "DefaultFluentWindowStyle"),
        (typeof(System.Windows.Controls.ToolTip), "DefaultToolTipStyle"), (typeof(TitleBar), typeof(TitleBar)),
        (typeof(TitleBarButton), typeof(TitleBarButton)), (typeof(ContextMenu), "UiContextMenu"),
        (typeof(Wpf.Ui.Controls.Button), "DefaultUiButtonStyle"), (typeof(ToggleButton), "DefaultToggleButtonStyle"),
        (typeof(ListBoxItem), "DefaultListBoxItemStyle"), (typeof(Wpf.Ui.Controls.TextBox), "DefaultUiTextBoxStyle"),
        (typeof(System.Windows.Controls.TextBox), "DefaultTextBoxStyle"), (typeof(CheckBox), "DefaultCheckBoxStyle"),
        (typeof(RadioButton), "DefaultRadioButtonStyle"), (typeof(ListBox), "DefaultListBoxStyle"), (typeof(TreeView), "DefaultTreeViewStyle"),
        (typeof(System.Windows.Controls.ProgressBar), typeof(System.Windows.Controls.ProgressBar)),
        (typeof(System.Windows.Controls.TreeViewItem), "DefaultTreeViewItemStyle"), (typeof(Wpf.Ui.Controls.TreeViewItem), "DefaultUiTreeViewItemStyle"),
    ];

    private static readonly string[] StyleFiles = ["ControlStyles.xaml", "ComponentStyles.xaml"];
    private static readonly string[] SharedStyleKeys = ["BtnSmallStyle", "BtnSmallSubtleStyle", "BtnSmallAccentStyle", "IbStyle", "IbSmStyle", "ListRowStyle", "ComboBoxSmallStyle", "SecondaryTitleBarStyle", "DialogTitleBarStyle"];

    private readonly WpfAppFixture wpf;

    public ControlStyleOverrideTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Theory]
    [InlineData("ControlStyles.xaml")]
    [InlineData("ComponentStyles.xaml")]
    public void NoImplicitStyle_IsBasedOnTheKeyItDefines(string file)
    {
        var text = File.ReadAllText(AppSourceFiles.Find("Resources", file));
        var selfBased = SelfBasedPattern().Matches(text).Select(match => match.Value).ToList();

        Assert.True(selfBased.Count == 0, $"{file} bases an implicit style on its own key, which a lookup cannot always resolve: {string.Join("; ", selfBased)}");
    }

    [Fact]
    public Task EveryStyleFile_IsPartOfTheAppResources() => wpf.RunAsync(() =>
    {
        var merged = Flatten(Application.Current.Resources).Select(dictionary => dictionary.Source?.OriginalString ?? string.Empty).ToList();

        Assert.All(StyleFiles, file => Assert.Contains(merged, source => source.EndsWith(file, StringComparison.Ordinal)));
    });

    [Fact]
    public Task EveryOverride_BuildsFromAColdTreeParsedInOneGo_AndEndsInWpfUisStyle() => wpf.RunAsync(() =>
    {
        var wpfUi = new ControlsDictionary();

        foreach (var (control, wpfUiKey) in Overrides)
        {
            var chain = ChainOf(Assert.IsType<Style>(AppResourcesLoader.Parse()[control]));
            var expected = Assert.IsType<Style>(wpfUi[wpfUiKey]);

            Assert.True(chain.Count >= 2, $"{control.Name} has no WPF-UI style under its override");
            Assert.Contains(chain.Skip(1), style => style.TargetType == expected.TargetType && style.Setters.Count == expected.Setters.Count);
        }
    });

    [Fact]
    public Task EverySharedButtonAndRowStyle_BuildsFromAColdTreeParsedInOneGo() => wpf.RunAsync(() =>
    {
        foreach (var key in SharedStyleKeys)
        {
            var chain = ChainOf(Assert.IsType<Style>(AppResourcesLoader.Parse()[key]));

            Assert.True(chain.Count >= 2, $"{key} should sit on a style of its control");
        }
    });

    [Fact]
    public Task EveryWindowOfTheApp_ConstructsFromAColdTree_WithoutAResourceError() => wpf.RunAsync(() =>
    {
        var application = Application.Current;
        var warm = application.Resources;
        var cold = new ResourceDictionary();
        AppResourcesLoader.MergeInto(cold);
        application.Resources = cold;
        try
        {
            using var app = new AppTestComposition();
            using var scope = app.Provider.CreateScope();
            var windows = typeof(AppIdentity).Assembly.GetTypes().Where(type => typeof(Window).IsAssignableFrom(type) && !type.IsAbstract).ToList();
            var built = windows.Select(type => scope.ServiceProvider.GetService(type)).OfType<Window>().ToList();

            Assert.Contains(built, window => window is cGitDiff.Shell.ShellWindow);
            Assert.True(built.Count >= 4, "the app should register its shell and secondary windows");
            built.ForEach(window => window.Close());
        }
        finally
        {
            application.Resources = warm;
        }
    });

    [Fact]
    public Task AFeatureStyle_BasedOnASharedKey_ResolvesFromADictionaryThatKnowsNothingOfTheApp() => wpf.RunAsync(() =>
    {
        const string xaml = """
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                                xmlns:themes="clr-namespace:cGitDiff.Themes;assembly=cGitDiff">
                <Style x:Key="Row" TargetType="{x:Type ListBoxItem}" BasedOn="{themes:ThemeSharedStyle {x:Type ListBoxItem}}" />
                <Style x:Key="Header" TargetType="{x:Type TextBlock}" BasedOn="{themes:ThemeSharedStyle TableHeaderTextStyle}" />
                <Style x:Key="Small" TargetType="{x:Type wpfui:Button}" BasedOn="{themes:ThemeSharedStyle BtnSmallStyle}" xmlns:wpfui="http://schemas.lepo.co/wpfui/2022/xaml" />
            </ResourceDictionary>
            """;
        var dictionary = (ResourceDictionary)System.Windows.Markup.XamlReader.Parse(xaml);

        Assert.True(ChainOf(Assert.IsType<Style>(dictionary["Row"])).Count >= 3);
        Assert.True(ChainOf(Assert.IsType<Style>(dictionary["Header"])).Count >= 2);
        Assert.True(ChainOf(Assert.IsType<Style>(dictionary["Small"])).Count >= 4);
    });

    private static List<Style> ChainOf(Style style)
    {
        var chain = new List<Style>();
        for (var next = style; next is not null; next = next.BasedOn)
        {
            chain.Add(next);
        }

        return chain;
    }

    private static IEnumerable<ResourceDictionary> Flatten(ResourceDictionary dictionary)
    {
        yield return dictionary;

        foreach (var merged in dictionary.MergedDictionaries.SelectMany(Flatten))
        {
            yield return merged;
        }
    }

    [GeneratedRegex(@"<Style TargetType=""\{x:Type (?<type>[\w:]+)\}"" BasedOn=""\{StaticResource \{x:Type \k<type>\}\}""")]
    private static partial Regex SelfBasedPattern();
}
