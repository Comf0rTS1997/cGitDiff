using System.Windows;
using System.Windows.Markup;

namespace cGitDiff.Themes;

/// <summary>WPF-UI's own style of a control read from its dictionary, so an override never looks it up through the resources it is part of.</summary>
[MarkupExtensionReturnType(typeof(Style))]
public sealed class ThemeWpfUiStyleExtension : MarkupExtension
{
    private const string DictionaryUriFormat = "pack://application:,,,/Wpf.Ui;component/Controls/{0}.xaml";

    private readonly string dictionaryPath;
    private readonly object resourceKey;

    public ThemeWpfUiStyleExtension(string dictionaryPath, object resourceKey)
    {
        this.dictionaryPath = dictionaryPath;
        this.resourceKey = resourceKey;
    }

    // A private copy of the dictionary, because a lookup through the app's resources can fail while an override is being built.
    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var dictionary = new ResourceDictionary { Source = new Uri(string.Format(DictionaryUriFormat, dictionaryPath), UriKind.Absolute) };
        return dictionary[resourceKey] as Style ?? throw new InvalidOperationException($"WPF-UI has no style {resourceKey} in {dictionaryPath}.");
    }
}
