using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using cGitDiff.Blame;
using cGitDiff.Conflict;
using cGitDiff.Core.Diff;
using cGitDiff.Diff;
using cGitDiff.Tests.App;
using cGitDiff.Themes;
using ICSharpCode.AvalonEdit;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Themes;

[Collection(WpfCollection.Name)]
public sealed class ThemeCodeFontTests : IDisposable
{
    private const string OtherFamily = "Consolas";
    private const double OtherSize = 17;

    private readonly WpfAppFixture wpf;
    private readonly SettingsHolder settings = new(TempDirectory.Create("code-font"));

    public ThemeCodeFontTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        // The shared application keeps the resources, so a later test must not inherit this one's font.
        wpf.RunAsync(() =>
        {
            Application.Current.Resources.Remove(ThemeCodeFont.FamilyKey);
            Application.Current.Resources.Remove(ThemeCodeFont.SizeKey);
        }).GetAwaiter().GetResult();
        settings.Dispose();
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    private static FontFamily CurrentFamily => (FontFamily)Application.Current.Resources[ThemeCodeFont.FamilyKey];

    private static double CurrentSize => (double)Application.Current.Resources[ThemeCodeFont.SizeKey];

    [Fact]
    public Task TheSavedFontAndSize_BecomeTheCodeFontResources() => wpf.RunAsync(() =>
    {
        var defaultSize = CurrentSize;
        settings.Store.Update<DiffSettings>(current => current with { CodeFontFamily = OtherFamily, CodeFontSize = OtherSize });
        using var font = new ThemeCodeFont(settings.Store, new FakeUiDispatcher());

        font.Start();

        Assert.Equal(OtherFamily, CurrentFamily.Source);
        Assert.Equal(OtherSize, CurrentSize);
        Assert.NotEqual(defaultSize, CurrentSize);
    });

    [Fact]
    public Task AChangeInSettings_ReachesTheResourcesAtOnce_AndNoFamilyGoesBackToTheDefault() => wpf.RunAsync(() =>
    {
        var defaultFamily = CurrentFamily;
        using var font = new ThemeCodeFont(settings.Store, new FakeUiDispatcher());
        font.Start();

        settings.Store.Update<DiffSettings>(current => current with { CodeFontFamily = OtherFamily, CodeFontSize = OtherSize });
        Assert.Equal(OtherFamily, CurrentFamily.Source);
        Assert.Equal(OtherSize, CurrentSize);

        settings.Store.Update<DiffSettings>(current => current with { CodeFontFamily = null, CodeFontSize = DiffSettings.DefaultCodeFontSize });
        Assert.Same(defaultFamily, CurrentFamily);
        Assert.Equal(DiffSettings.DefaultCodeFontSize, CurrentSize);
    });

    // A pane on code rows wraps the saved family to the row height, so its own FontFamily has no source name.
    private static FontFamily SavedFamilyOf(TextEditor editor)
    {
        return ThemeCodeRows.SourceFamilyOf(editor) ?? editor.FontFamily;
    }

    [Fact]
    public Task BlameAndTheConflictEditor_FollowTheSettingsLikeTheDiff() => wpf.RunAsync(() =>
    {
        using var app = new AppTestComposition();
        using var scope = app.Provider.CreateScope();
        using var font = new ThemeCodeFont(settings.Store, new FakeUiDispatcher());
        font.Start();
        var blame = ActivatorUtilities.CreateInstance<BlamePage>(scope.ServiceProvider);
        var blameEditor = Assert.IsType<TextEditor>(blame.FindName("Editor"));
        var conflict = new ConflictTextPane();
        var diff = new DiffTextPane(DiffGutterKind.Inline, new DiffWordDiffCache());

        // An application resource change only reaches elements that sit in a window, as they do in the app.
        var panel = new StackPanel();
        panel.Children.Add(blame);
        panel.Children.Add(conflict);
        panel.Children.Add(diff);
        var window = new Window { Content = panel };
        try
        {
            settings.Store.Update<DiffSettings>(current => current with { CodeFontFamily = OtherFamily, CodeFontSize = OtherSize });

            foreach (var editor in new TextEditor[] { blameEditor, conflict, diff })
            {
                Assert.Equal(OtherFamily, SavedFamilyOf(editor).Source);
                Assert.Equal(OtherSize, editor.FontSize);
            }
        }
        finally
        {
            window.Close();
        }
    });
}
