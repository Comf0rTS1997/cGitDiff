using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using cGitDiff.About;
using cGitDiff.Core.Git;
using cGitDiff.Dialogs;
using cGitDiff.Tests.App;
using Microsoft.Extensions.DependencyInjection;
using Wpf.Ui.Controls;

namespace cGitDiff.Tests.About;

/// <summary>About is the demo's in-window dialog: flat rows on the layer, and every license text stays one click away.</summary>
[Collection(WpfCollection.Name)]
public sealed class AboutLayoutTests : IDisposable
{
    private readonly WpfAppFixture wpf;

    public AboutLayoutTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public Task TheContent_HasNoCardExpanders_AndOneRowPerShippedPackage() => wpf.RunAsync(() =>
    {
        var content = Built();
        var catalog = new AboutNoticeCatalog();

        Assert.Empty(All<CardExpander>(content));
        var rows = All<Border>(content).Count(border => border.BorderThickness == new Thickness(0, 1, 0, 0) && border.Padding == new Thickness(2, 10, 2, 10));
        Assert.Equal(catalog.LoadShipped().Count, rows);
        Assert.Equal(632, content.ActualWidth);
    });

    [Fact]
    public Task TheLicensePills_AreGreenForMit_AndGreyForAnyOtherLicense() => wpf.RunAsync(() =>
    {
        var resources = Application.Current.Resources;
        var pills = All<Border>(Built()).Where(border => border.Tag is string).ToList();
        var other = new Border { Style = (Style)resources["AboutLicensePillStyle"], Tag = "BSD-3-Clause" };

        Assert.Same(resources["OkSoftBrush"], pills.First(pill => (string)pill.Tag == "MIT").Background);
        Assert.Same(resources["SelBrush"], other.Background);
        Assert.Equal(new CornerRadius(9), pills[0].CornerRadius);
        Assert.Equal(18, pills[0].Height);
    });

    [Fact]
    public Task TheContent_HasNoSectionForTheProgramsUsedFromTheSystem() => wpf.RunAsync(() =>
    {
        var texts = All<System.Windows.Controls.TextBlock>(Built()).Select(text => text.Text).ToList();

        Assert.DoesNotContain(texts, text => text.Contains("not shipped", StringComparison.Ordinal));
        Assert.DoesNotContain(texts, text => text is "Git for Windows" or "Git LFS");
        Assert.Contains(texts, text => text.StartsWith("Open-source software shipped with", StringComparison.Ordinal));
    });

    [Fact]
    public Task EveryLicenseText_OpensFromItsOwnDisclosure_InAccentTextAtTwelve() => wpf.RunAsync(() =>
    {
        var resources = Application.Current.Resources;
        var content = Built();
        var disclosures = All<Expander>(content).Where(expander => expander.Visibility == Visibility.Visible).ToList();
        var catalog = new AboutNoticeCatalog();

        Assert.Equal(catalog.LoadShipped().Count + 1, disclosures.Count);
        Assert.All(disclosures, expander => Assert.False(expander.IsExpanded));
        var toggle = All<System.Windows.Controls.Primitives.ToggleButton>(disclosures[0]).Single();
        Assert.Equal(12, toggle.FontSize);
        Assert.Same(resources["AccentTextBrush"], toggle.Foreground);
        var first = disclosures[0];
        first.IsExpanded = true;
        content.UpdateLayout();
        Assert.Contains(All<System.Windows.Controls.TextBox>(first), box => box.Text.Contains("Permission is hereby granted", StringComparison.Ordinal) && box.IsReadOnly);
    });

    [Fact]
    public Task TheAddress_IsDimText_ThatOpensTheLink() => wpf.RunAsync(() =>
    {
        var opened = new List<string>();
        var content = Built(opened);
        var link = AllHyperlinks(content).First();

        Assert.Same(Application.Current.Resources["T3Brush"], link.Foreground);
        link.RaiseEvent(new System.Windows.Navigation.RequestNavigateEventArgs(link.NavigateUri, null) { RoutedEvent = System.Windows.Documents.Hyperlink.RequestNavigateEvent, Source = link });

        Assert.Equal([link.NavigateUri.AbsoluteUri], opened);
    });

    [Fact]
    public Task AboutIsShownAsADialogWithCopyAndAnAccentClose_AndCopyKeepsItOpen() => wpf.RunAsync(async () =>
    {
        using var app = new AppTestComposition();
        var dialogs = new FakeDialogService();
        var launcher = app.Provider.GetRequiredService<AboutDialogLauncher>();

        await launcher.ShowAsync(dialogs);

        var request = Assert.Single(dialogs.Customs);
        Assert.Equal(string.Empty, request.Title);
        Assert.Equal(string.Empty, request.ConfirmText);
        Assert.Equal("Close", request.CancelText);
        Assert.Equal("Copy version info", request.SecondaryText);
        var viewModel = (AboutViewModel)((FrameworkElement)request.Content).DataContext;
        Assert.Equal(string.Empty, viewModel.CopyStatus);
        request.SecondaryAction!();
        Assert.NotEqual(string.Empty, viewModel.CopyStatus);
    });

    private static AboutDialogContent Built() => Built([]);

    private static AboutDialogContent Built(List<string> opened)
    {
        var viewModel = new AboutViewModel(new AboutNoticeCatalog(), new GitEnvironment(), new FakeClipboard(), new RecordingLauncher(opened));
        var content = new AboutDialogContent { DataContext = viewModel };
        content.Measure(new Size(700, 6000));
        content.Arrange(new Rect(0, 0, content.DesiredSize.Width, content.DesiredSize.Height));
        content.UpdateLayout();
        return content;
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

        for (var index = 0; index < (parent is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetChildrenCount(parent) : 0); index++)
        {
            Collect(VisualTreeHelper.GetChild(parent, index), found);
        }
    }

    private static IEnumerable<System.Windows.Documents.Hyperlink> AllHyperlinks(DependencyObject root)
    {
        return All<System.Windows.Controls.TextBlock>(root)
            .SelectMany(text => text.Inlines.OfType<System.Windows.Documents.Hyperlink>());
    }

    private sealed class RecordingLauncher : cGitDiff.Platform.IPlatformExternalLauncher
    {
        private readonly List<string> opened;

        public RecordingLauncher(List<string> opened)
        {
            this.opened = opened;
        }

        public void ShowInExplorer(string path)
        {
        }

        public void OpenFolder(string folder)
        {
        }

        public void OpenTerminal(string folder)
        {
        }

        public void OpenFile(string path)
        {
        }

        public bool TryOpenUri(Uri uri)
        {
            opened.Add(uri.AbsoluteUri);
            return true;
        }
    }
}
