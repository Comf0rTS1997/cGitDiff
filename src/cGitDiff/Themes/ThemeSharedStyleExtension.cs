using System.Windows;
using System.Windows.Markup;

namespace cGitDiff.Themes;

/// <summary>A style or template of the shared dictionaries, for a BasedOn or another StaticResource a lookup through the app's resources cannot always resolve.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class ThemeSharedStyleExtension : MarkupExtension
{
    private const string SharedDictionaryUri = "pack://application:,,,/cGitDiff;component/Resources/ComponentStyles.xaml";

    [ThreadStatic]
    private static ResourceDictionary? sharedDictionary;

    private readonly object resourceKey;

    public ThemeSharedStyleExtension(object resourceKey)
    {
        this.resourceKey = resourceKey;
    }

    // One private copy per UI thread; its styles only read tokens through DynamicResource, so a theme change still reaches them.
    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        sharedDictionary ??= new ResourceDictionary { Source = new Uri(SharedDictionaryUri, UriKind.Absolute) };
        return sharedDictionary[resourceKey] ?? throw new InvalidOperationException($"The shared dictionaries have no {resourceKey}.");
    }
}
