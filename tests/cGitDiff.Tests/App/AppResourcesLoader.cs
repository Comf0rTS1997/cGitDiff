using System.Windows;
using System.Windows.Markup;
using System.Xml.Linq;
using Wpf.Ui.Appearance;
using Wpf.Ui.Markup;

namespace cGitDiff.Tests.App;

/// <summary>Builds the application resources from the dictionaries App.xaml declares, so a test never keeps its own copy of that list.</summary>
public static class AppResourcesLoader
{
    private const string AppXamlUri = "pack://application:,,,/cGitDiff;component/App.xaml";
    private const string PresentationNamespace = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private const string ResourcesElement = "Application.Resources";
    private const string MergedElement = "ResourceDictionary.MergedDictionaries";
    private const string ThemesElement = "ThemesDictionary";
    private const string ControlsElement = "ControlsDictionary";
    private const string DictionaryElement = "ResourceDictionary";
    private const string ThemeAttribute = "Theme";
    private const string SourceAttribute = "Source";
    private const string AppXamlFile = "App.xaml";

    /// <summary>Merges the dictionaries App.xaml lists, one by one in its order, into resources the application already owns.</summary>
    public static void MergeInto(ResourceDictionary resources)
    {
        var baseUri = new Uri(AppXamlUri, UriKind.Absolute);

        foreach (var element in MergedDictionaries())
        {
            resources.MergedDictionaries.Add(element.Name.LocalName switch
            {
                ThemesElement => new ThemesDictionary { Theme = Enum.Parse<ApplicationTheme>((string)element.Attribute(ThemeAttribute)!) },
                ControlsElement => new ControlsDictionary(),
                DictionaryElement => new ResourceDictionary { Source = new Uri(baseUri, (string)element.Attribute(SourceAttribute)!) },
                _ => throw new InvalidOperationException($"App.xaml merges a {element.Name.LocalName}, which the test application does not know how to build."),
            });
        }
    }

    /// <summary>The whole tree read in one parse, where a lookup from one merged dictionary into a sibling only works if the style does not depend on it.</summary>
    public static ResourceDictionary Parse()
    {
        var resources = ResourcesRoot().Elements().Single();
        var context = new ParserContext { BaseUri = new Uri(AppXamlUri, UriKind.Absolute) };
        return (ResourceDictionary)XamlReader.Parse(resources.ToString(), context);
    }

    private static IEnumerable<XElement> MergedDictionaries()
    {
        return ResourcesRoot().Elements().Single().Element(XName.Get(MergedElement, PresentationNamespace))!.Elements();
    }

    private static XElement ResourcesRoot()
    {
        var document = XDocument.Load(AppSourceFiles.Find(AppXamlFile));
        return document.Root!.Element(XName.Get(ResourcesElement, PresentationNamespace))!;
    }
}
