using System.Windows;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Changes;

/// <summary>The Changes dictionary must build whatever the dictionaries around it, so it creates no WPF-UI element while it loads.</summary>
[Collection(WpfCollection.Name)]
public sealed class ChangesResourcesLoadTests : IDisposable
{
    private static readonly Uri ChangesResourcesUri = new("pack://application:,,,/cGitDiff;component/Changes/ChangesResources.xaml", UriKind.Absolute);

    private readonly WpfAppFixture wpf;

    public ChangesResourcesLoadTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public Task The_dictionary_builds_on_the_app_resources() => wpf.RunAsync(() =>
    {
        Exception? failure = Record.Exception(() => BuildEveryEntry(new ResourceDictionary { Source = ChangesResourcesUri }));

        Assert.Null(failure);
    });

    [Fact]
    public Task The_dictionary_builds_on_its_own_before_any_other_dictionary_is_there() => wpf.RunAsync(() =>
    {
        Application application = Application.Current;
        ResourceDictionary warm = application.Resources;
        application.Resources = new ResourceDictionary();

        try
        {
            Exception? failure = Record.Exception(() => BuildEveryEntry(new ResourceDictionary { Source = ChangesResourcesUri }));

            Assert.Null(failure);
        }
        finally
        {
            application.Resources = warm;
        }
    });

    [Fact]
    public Task The_dictionary_builds_in_the_whole_app_tree_parsed_in_one_go() => wpf.RunAsync(() =>
    {
        Exception? failure = Record.Exception(() => BuildEveryEntry(AppResourcesLoader.Parse()));

        Assert.Null(failure);
    });

    private static void BuildEveryEntry(ResourceDictionary dictionary)
    {
        foreach (object key in dictionary.Keys.Cast<object>().ToList())
        {
            _ = dictionary[key];
        }

        foreach (ResourceDictionary merged in dictionary.MergedDictionaries)
        {
            BuildEveryEntry(merged);
        }
    }
}
