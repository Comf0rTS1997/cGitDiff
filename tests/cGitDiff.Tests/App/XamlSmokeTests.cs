using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Shell;
using cGitDiff.Themes;
using Microsoft.Extensions.DependencyInjection;
using Wpf.Ui.Appearance;

namespace cGitDiff.Tests.App;

/// <summary>Builds every window, page and user control of the app from the real composition, lays it out unshown and fails on any binding or resource error.</summary>
[Collection(WpfCollection.Name)]
public sealed class XamlSmokeTests : IDisposable
{
    private const double LayoutWidth = 1280;
    private const double LayoutHeight = 800;
    private const string MissingProperty = "PropertyThatDoesNotExist";
    private const string DiffColorsUriFormat = "pack://application:,,,/cGitDiff;component/Resources/DiffColors.{0}.xaml";
    private const string DiffAddedLineKey = "DiffAddedLineBrush";
    private const string AppResourcesFile = "AppResources.xaml";

    private static readonly string[] RequiredTokens =
    [
        "DiffAddedLineBrush", "DiffRemovedLineBrush", "DiffAddedWordBrush", "DiffRemovedWordBrush", "DiffModifiedGutterBrush",
        "DiffHunkHeaderBrush", "DiffEmptyFillerBrush", "GraphLane0Brush", "GraphLane7Brush",
        "GlobalDefaultBranchBrush", "GlobalCurrentBranchBrush", "GlobalOtherBranchBrush", "GlobalStashBrush", "GlobalLostBrush",
        "GlobalUncommittedBrush", "GlobalSearchHitBrush", "GlobalBisectRangeBrush", "LfsLockMineBrush", "LfsLockOtherBrush",
    ];

    // Counted from the view files: the templates each declares itself, nested ones included.
    private static readonly (Type View, int AtLeast)[] KnownViewsWithTemplates =
    [
        (typeof(cGitDiff.History.HistoryPage), 4),
        (typeof(cGitDiff.Compare.CompareWindow), 2),
        (typeof(ShellStateBar), 2),
        (typeof(cGitDiff.Reflog.ReflogWindow), 1),
    ];

    private readonly WpfAppFixture wpf;

    public XamlSmokeTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public async Task Fixture_NeverCreatesTheRealApp()
    {
        // The real App queues its startup (single instance, shown window) for the first dispatcher pump.
        var application = await wpf.RunAsync(() => Application.Current);

        Assert.IsNotType<cGitDiff.App>(application);
    }

    [Fact]
    public Task TraceCollector_CatchesABrokenBinding() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        var text = new TextBlock { DataContext = new object() };
        text.SetBinding(TextBlock.TextProperty, new Binding(MissingProperty));

        await LayOutAsync(text);

        Assert.Contains(trace.Messages, message => message.Contains(MissingProperty, StringComparison.Ordinal));
    });

    [Theory]
    [InlineData(ThemePreference.Light)]
    [InlineData(ThemePreference.Dark)]
    public Task EveryView_ConstructsAndLaysOutCleanly_InTheTheme(ThemePreference preference) => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        app.Provider.GetRequiredService<IThemeService>().SetPreference(preference);
        var expected = preference == ThemePreference.Dark ? ApplicationTheme.Dark : ApplicationTheme.Light;
        Assert.Equal(expected, ApplicationThemeManager.GetAppTheme());

        using var scope = app.Provider.CreateScope();
        var failures = new List<string>();
        var loaded = new List<string>();
        foreach (var type in ViewTypes())
        {
            await TryBuildAsync(scope.ServiceProvider, type, trace, failures, loaded);
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
        Assert.Empty(trace.Messages);
        Assert.Empty(Application.Current.Windows);
        Assert.All(KnownViewsWithTemplates, known => Assert.True(
            loaded.Count(name => name.StartsWith(known.View.Name + " >", StringComparison.Ordinal)) >= known.AtLeast,
            $"The scan found fewer than {known.AtLeast} templates in {known.View.Name}."));
    });

    [Theory]
    [InlineData(ThemePreference.Light, "#1F2EA043")]
    [InlineData(ThemePreference.Dark, "#2B2EA043")]
    public Task ThemeService_SwapsTheDiffColorsWithTheTheme(ThemePreference preference, string expectedAddedLine) => wpf.RunAsync(() =>
    {
        using var app = new AppTestComposition();
        app.Provider.GetRequiredService<IThemeService>().SetPreference(preference);

        var brush = Assert.IsType<SolidColorBrush>(Application.Current.Resources[DiffAddedLineKey]);

        Assert.Equal((Color)ColorConverter.ConvertFromString(expectedAddedLine), brush.Color);
    });

    [Theory]
    [InlineData(ThemePreference.Light)]
    [InlineData(ThemePreference.Dark)]
    public Task EveryDataTemplate_OfEveryAppDictionary_LoadsItsContent_InTheTheme(ThemePreference preference) => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var folder = new SettingsHolder(TempDirectory.Create("templates"));
        new ThemeService(folder.Store, new FakeUiDispatcher()).SetPreference(preference);
        var templates = AppDictionaries().SelectMany(DataTemplatesOf).ToList();
        var failures = new List<string>();

        foreach (var (name, template) in templates)
        {
            try
            {
                await LayOutAsync(ListBoxHostOf(template));
            }
            catch (Exception exception) when (exception is not Xunit.Sdk.XunitException)
            {
                // The template is named in the report; one that cannot load under the app resources fails the whole run.
                failures.Add($"{name}: {exception.GetType().Name}: {exception.Message}");
            }
        }

        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        Assert.NotEmpty(templates);
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task DiffColors_DeclareTheSameTokensInEveryThemeAndEveryRequiredToken() => wpf.RunAsync(() =>
    {
        var light = LoadKeys("Light");
        var dark = LoadKeys("Dark");
        var highContrast = LoadKeys("HighContrast");

        Assert.Equal(light.Order(), dark.Order());
        Assert.Equal(light.Order(), highContrast.Order());
        Assert.All(RequiredTokens, token => Assert.Contains(token, light));
    });

    [Fact]
    public void TheSmokeRun_CoversTheKnownViews()
    {
        var covered = ViewTypes().ToList();

        Assert.Contains(typeof(ShellWindow), covered);
        Assert.Contains(typeof(ShellCommandBar), covered);
        Assert.Contains(typeof(ShellStateBar), covered);
        Assert.Contains(typeof(ShellStatusBar), covered);
        Assert.Contains(typeof(ShellGitLog), covered);
        Assert.Contains(typeof(cGitDiff.Diff.DiffView), covered);
        Assert.Contains(typeof(cGitDiff.Branch.BranchPickerButton), covered);
        Assert.Contains(typeof(cGitDiff.Worktree.WorktreePickerButton), covered);
        Assert.Contains(typeof(cGitDiff.Stash.StashPickerButton), covered);
        Assert.Contains(typeof(cGitDiff.Dialogs.DialogMessageContent), covered);
        Assert.Contains(typeof(cGitDiff.Settings.SettingsDialogContent), covered);
        Assert.Contains(typeof(cGitDiff.About.AboutDialogContent), covered);
        Assert.Contains(typeof(cGitDiff.Welcome.WelcomePage), covered);
        Assert.Contains(typeof(cGitDiff.Changes.ChangesPage), covered);
        Assert.Contains(typeof(cGitDiff.History.HistoryPage), covered);
    }

    [Fact]
    public Task ShellWindow_BindsEveryPaletteGestureAndTheMenuButton() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        using var scope = app.Provider.CreateScope();
        var window = scope.ServiceProvider.GetRequiredService<ShellWindow>();
        try
        {
            await LayOutAsync(TemplateRoot(window));

            var gestures = window.InputBindings.OfType<KeyBinding>().Select(binding => (binding.Key, binding.Modifiers)).ToList();
            Assert.Contains((Key.D1, ModifierKeys.Control), gestures);
            Assert.Contains((Key.R, ModifierKeys.Alt), gestures);
            Assert.Contains((Key.OemComma, ModifierKeys.Control), gestures);
            Assert.NotNull(Assert.IsType<ShellCommandBar>(window.FindName("CommandBar")).MenuAnchor);
            Assert.Equal(AppIdentity.Name, window.Title);
        }
        finally
        {
            window.Close();
        }

        Assert.Empty(trace.Messages);
    });

    /// <summary>The dictionaries AppResources.xaml merges, found where the application holds them so a template resolves keys the way it does at run time.</summary>
    private static IEnumerable<ResourceDictionary> AppDictionaries()
    {
        var app = Application.Current.Resources.MergedDictionaries
            .Single(dictionary => dictionary.Source?.OriginalString.EndsWith(AppResourcesFile, StringComparison.Ordinal) == true);
        return Flatten(app);
    }

    private static IEnumerable<ResourceDictionary> Flatten(ResourceDictionary dictionary)
    {
        yield return dictionary;
        foreach (var merged in dictionary.MergedDictionaries.SelectMany(Flatten))
        {
            yield return merged;
        }
    }

    /// <summary>Puts a template's content in a list box item, so a binding to a list ancestor resolves as it does in the app; the host is never shown.</summary>
    private static ListBox ListBoxHostOf(DataTemplate template)
    {
        return ListBoxHostOf(LoadContentOf(template));
    }

    private static ListBox ListBoxHostOf(DependencyObject content)
    {
        var host = new ListBox();
        host.Items.Add(new ListBoxItem { Content = content });
        return host;
    }

    private static DependencyObject LoadContentOf(DataTemplate template)
    {
        return template.LoadContent() ?? throw new InvalidOperationException("The template has no content.");
    }

    private static IEnumerable<(string Name, DataTemplate Template)> DataTemplatesOf(ResourceDictionary dictionary)
    {
        foreach (System.Collections.DictionaryEntry entry in dictionary)
        {
            if (entry.Value is DataTemplate template)
            {
                yield return ($"{dictionary.Source?.OriginalString}: {entry.Key}", template);
            }
        }
    }

    private static IEnumerable<Type> ViewTypes()
    {
        return typeof(AppComposition).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && !type.IsGenericTypeDefinition)
            .Where(type => typeof(Window).IsAssignableFrom(type) || typeof(Page).IsAssignableFrom(type) || typeof(UserControl).IsAssignableFrom(type))
            .OrderBy(type => type.FullName, StringComparer.Ordinal);
    }

    private static async Task TryBuildAsync(IServiceProvider services, Type type, AppTraceCollector trace, List<string> failures, List<string> loadedTemplates)
    {
        try
        {
            var view = ActivatorUtilities.CreateInstance(services, type);
            if (view is Window window)
            {
                await LayOutAsync(TemplateRoot(window));
                await LoadInlineTemplatesAsync(type, window, trace, failures, loadedTemplates);
                window.Close();
                return;
            }

            await LayOutAsync((UIElement)view);
            await LoadInlineTemplatesAsync(type, (UIElement)view, trace, failures, loadedTemplates);
        }
        catch (Exception exception) when (exception is not Xunit.Sdk.XunitException)
        {
            // The view is named in the report; a view that cannot be built from DI or XAML fails the whole run.
            failures.Add($"{type.FullName}: {exception.GetType().Name}: {exception.Message}");
        }
    }

    /// <summary>Loads the templates declared inside a view file, and those nested in them, in a list box so ancestor bindings resolve as in the app.</summary>
    private static async Task LoadInlineTemplatesAsync(Type view, DependencyObject root, AppTraceCollector trace, List<string> failures, List<string> loadedTemplates)
    {
        var scan = new XamlSmokeInlineTemplates(Flatten(Application.Current.Resources).SelectMany(DataTemplatesOf).Select(entry => entry.Template));
        scan.Scan(view.Name, root);

        // Scanning a loaded template can add the templates nested in it, so the list is read by index.
        for (var index = 0; index < scan.Found.Count; index++)
        {
            var (name, template) = scan.Found[index];
            var messagesBefore = trace.Messages.Count;
            try
            {
                var content = LoadContentOf(template);
                scan.Scan(name, content);
                await LayOutInViewAsync(root, ListBoxHostOf(content));
                loadedTemplates.Add(name);
            }
            catch (Exception exception) when (exception is not Xunit.Sdk.XunitException)
            {
                failures.Add($"{name}: {exception.GetType().Name}: {exception.Message}");
            }

            failures.AddRange(trace.Messages.Skip(messagesBefore).Select(message => $"{name}: {message}"));
        }
    }

    /// <summary>Hosts the content in the view itself, so a binding to the view or window as an ancestor resolves as in the app; the list box starts a fresh data context.</summary>
    private static async Task LayOutInViewAsync(DependencyObject view, ListBox host)
    {
        host.DataContext = null;
        switch (view)
        {
            case ContentControl owner:
                owner.Content = host;
                break;
            case Page page:
                page.Content = host;
                break;
            default:
                throw new NotSupportedException($"{view.GetType().Name} cannot host a template.");
        }

        await LayOutAsync(view is Window window ? TemplateRoot(window) : (UIElement)view);
    }

    private static HashSet<string> LoadKeys(string theme)
    {
        var dictionary = new ResourceDictionary { Source = new Uri(string.Format(DiffColorsUriFormat, theme), UriKind.Absolute) };
        var keys = dictionary.Keys.Cast<object>().Select(key => key.ToString()!).ToHashSet(StringComparer.Ordinal);
        Assert.All(dictionary.Values.Cast<object>(), value => Assert.IsType<SolidColorBrush>(value));
        return keys;
    }

    /// <summary>An unshown window stays Collapsed and refuses layout, so its template root is laid out instead.</summary>
    private static FrameworkElement TemplateRoot(Window window)
    {
        Assert.True(window.ApplyTemplate() || VisualTreeHelper.GetChildrenCount(window) > 0, $"{window.GetType().Name} has no template.");
        return Assert.IsAssignableFrom<FrameworkElement>(VisualTreeHelper.GetChild(window, 0));
    }

    private static async Task LayOutAsync(UIElement element)
    {
        element.Measure(new Size(LayoutWidth, LayoutHeight));
        element.Arrange(new Rect(0, 0, LayoutWidth, LayoutHeight));
        element.UpdateLayout();

        // Bindings and template work deferred by layout run before the trace is read.
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
    }
}