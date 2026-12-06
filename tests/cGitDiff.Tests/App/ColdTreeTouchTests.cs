using System.Windows;
using System.Windows.Threading;
using cGitDiff.Themes;

namespace cGitDiff.Tests.App;

/// <summary>Every entry of the merged app resources, and every template in them, resolves without the accent manager having run and in whatever way the tree was built.</summary>
[Collection(WpfCollection.Name)]
public sealed class ColdTreeTouchTests : IDisposable
{
    private const string WpfUiAssembly = "Wpf.Ui";

    private readonly WpfAppFixture wpf;

    public ColdTreeTouchTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public Task EveryEntry_OfATreeMergedInPlace_ResolvesFromTheRoot() => wpf.RunAsync(() =>
    {
        var tree = new ResourceDictionary();
        AppResourcesLoader.MergeInto(tree);

        Resolves(Touch(tree, key => tree[key]));
    });

    [Fact]
    public Task EveryEntry_OfATreeParsedInOneGo_ResolvesFromTheRoot() => wpf.RunAsync(() =>
    {
        var tree = AppResourcesLoader.Parse();

        Resolves(Touch(tree, key => tree[key]));
    });

    [Fact]
    public Task EveryEntry_OfTheTreeParsedInOneGo_ResolvesInItsOwnDictionary() => wpf.RunAsync(() =>
    {
        var tree = AppResourcesLoader.Parse();
        var failures = new List<string>();

        foreach (var dictionary in Flatten(tree))
        {
            failures.AddRange(Touch(dictionary, key => dictionary[key]));
        }

        Resolves(failures);
    });

    [Fact]
    public Task EveryEntry_OfFreshApplicationResources_ResolvesBeforeTheAccentManagerRan() => wpf.RunAsync(() =>
    {
        var started = Application.Current.Resources;
        var fresh = new ResourceDictionary();
        Application.Current.Resources = fresh;
        try
        {
            // Built in place, the way the application builds its own: an entry only sees the dictionaries merged before it, so the accent must come first.
            AppResourcesLoader.MergeInto(fresh);
            Resolves(Touch(fresh, key => Application.Current.FindResource(key)));
        }
        finally
        {
            Application.Current.Resources = started;
        }
    });

    [Theory]
    [InlineData(ThemePreference.Light)]
    [InlineData(ThemePreference.Dark)]
    public Task EveryEntry_OfTheApplicationResources_ResolvesInEachThemeOfTheStartedApp(ThemePreference preference) => wpf.RunAsync(() =>
    {
        using var folder = new SettingsHolder(TempDirectory.Create("touch"));
        var themes = new ThemeService(folder.Store, new FakeUiDispatcher());
        themes.SetPreference(preference);
        try
        {
            Resolves(Touch(Application.Current.Resources, key => Application.Current.FindResource(key)));
        }
        finally
        {
            themes.SetPreference(ThemePreference.Light);
        }
    });

    private static void Resolves(List<string> failures)
    {
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    private static List<string> Touch(ResourceDictionary tree, Func<object, object?> lookup)
    {
        var failures = new List<string>();

        // A template made outside any tree reports bindings that look for a parent; those reports belong to this test, not to whichever test runs next.
        using var trace = AppTraceCollector.Start();
        foreach (var dictionary in Flatten(tree))
        {
            var ownTemplates = dictionary.Source?.OriginalString.Contains(WpfUiAssembly, StringComparison.Ordinal) != true;
            foreach (var key in dictionary.Keys.Cast<object>().ToList())
            {
                try
                {
                    var value = lookup(key);
                    if (ownTemplates)
                    {
                        LoadContent(value);
                    }
                }
                catch (Exception exception)
                {
                    failures.Add($"{dictionary.Source} :: {key} :: {RootMessage(exception)}");
                }
            }
        }

        Dispatcher.CurrentDispatcher.Invoke(IdleMarker, DispatcherPriority.ContextIdle);
        return failures;
    }

    // Only its place behind everything already queued matters, so it does no work.
    private static void IdleMarker()
    {
    }

    private static void LoadContent(object? value)
    {
        switch (value)
        {
            case FrameworkTemplate template:
                _ = template.LoadContent();
                break;
            case Style style:
                foreach (var template in style.Setters.OfType<Setter>().Select(setter => setter.Value).OfType<FrameworkTemplate>())
                {
                    _ = template.LoadContent();
                }

                break;
        }
    }

    private static IEnumerable<ResourceDictionary> Flatten(ResourceDictionary dictionary)
    {
        yield return dictionary;

        foreach (var nested in dictionary.MergedDictionaries.SelectMany(Flatten))
        {
            yield return nested;
        }
    }

    private static string RootMessage(Exception exception)
    {
        var root = exception;
        while (root.InnerException is not null)
        {
            root = root.InnerException;
        }

        return root.Message;
    }
}
