using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace cGitDiff.Tests.App;

/// <summary>A dictionary reaches a style or template with StaticResource only when its own tree defines it; any other key goes through ThemeSharedStyle or DynamicResource.</summary>
public sealed partial class ControlStyleDictionaryRuleTests
{
    private const string PresentationNamespace = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private const string XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";
    private const string SourceAttribute = "Source";
    private const string StyleElement = "Style";
    private const string DictionaryElement = "ResourceDictionary";
    private const string TypeKeyPrefix = "{x:Type ";

    private static readonly string[] WpfUiControls =
    [
        "{x:Type ui:Button}", "{x:Type ToggleButton}", "{x:Type ui:TextBox}", "{x:Type TextBox}", "{x:Type ListBoxItem}", "{x:Type CheckBox}",
        "{x:Type RadioButton}", "{x:Type ListBox}", "{x:Type TreeViewItem}",
    ];

    // An explicit style of a WPF-UI control that sits on nothing and brings no template of its own; none is, so the scanner stands at zero.
    private static readonly string[] KnownBareStyles = [];

    // An icon element a dictionary sets as a style setter value; none does, so the scanner stands at zero.
    private static readonly string[] KnownIconSetters = [];

    // A dictionary allowed to reach a key of another dictionary with StaticResource; none is, so the scanner stands at zero.
    private static readonly string[] KnownViolations = [];

    [Fact]
    public void AnExplicitStyleOfAWpfUiControl_SitsOnTheOverrideOrBringsItsOwnTemplate()
    {
        var violations = new List<string>();

        foreach (var file in DictionaryFiles())
        {
            foreach (var style in XDocument.Load(file).Descendants(XName.Get(StyleElement, PresentationNamespace)))
            {
                var target = style.Attribute("TargetType")?.Value;
                if (target is null || !WpfUiControls.Contains(target) || style.Attribute(XName.Get("Key", XamlNamespace)) is null || style.Attribute("BasedOn") is not null)
                {
                    continue;
                }

                if (!style.Descendants(XName.Get("Setter", PresentationNamespace)).Any(setter => setter.Attribute("Property")?.Value == "Template"))
                {
                    violations.Add($"{Path.GetRelativePath(AppSourceRoot(), file).Replace(Path.DirectorySeparatorChar, '/')}: {style.Attribute(XName.Get("Key", XamlNamespace))!.Value}");
                }
            }
        }

        var fresh = violations.Except(KnownBareStyles).ToList();
        var stale = KnownBareStyles.Except(violations).ToList();

        Assert.True(fresh.Count == 0, "A style without BasedOn drops WPF-UI's template; add BasedOn=\"{themes:ThemeSharedStyle {x:Type ui:Button}}\" (or the control's own type):" + Environment.NewLine + string.Join(Environment.NewLine, fresh));
        Assert.True(stale.Count == 0, "These are fixed, so delete them from KnownBareStyles:" + Environment.NewLine + string.Join(Environment.NewLine, stale));
    }

    [Fact]
    public void NoDictionary_SetsAnIconElement_AsAStyleSetterValue()
    {
        var violations = new List<string>();

        foreach (var file in DictionaryFiles())
        {
            var text = File.ReadAllText(file);
            foreach (Match match in IconSetterPattern().Matches(text))
            {
                var value = match.Groups["value"].Success ? match.Groups["value"].Value : match.Groups["element"].Value;
                violations.Add($"{Path.GetRelativePath(AppSourceRoot(), file).Replace(Path.DirectorySeparatorChar, '/')}: {value}");
            }
        }

        var fresh = violations.Distinct().Except(KnownIconSetters).ToList();
        var stale = KnownIconSetters.Except(violations).ToList();

        Assert.True(fresh.Count == 0, "An icon element made while a dictionary parses needs WPF-UI's resources, which are not loaded yet; give each button its own icon instead:" + Environment.NewLine + string.Join(Environment.NewLine, fresh));
        Assert.True(stale.Count == 0, "These are fixed, so delete them from KnownIconSetters:" + Environment.NewLine + string.Join(Environment.NewLine, stale));
    }

    [Fact]
    public void EveryStaticResourceOfADictionary_IsDefinedInTheTreeOfThatDictionary()
    {
        var violations = new List<string>();

        foreach (var file in DictionaryFiles())
        {
            var defined = DefinedKeys(file, []);
            var text = File.ReadAllText(file);
            foreach (Match match in StaticReferencePattern().Matches(text))
            {
                var key = match.Groups["key"].Value.Trim();
                if (!defined.Contains(Normalize(key)))
                {
                    violations.Add($"{Path.GetRelativePath(AppSourceRoot(), file).Replace(Path.DirectorySeparatorChar, '/')}: {{StaticResource {key}}}");
                }
            }
        }

        var fresh = violations.Distinct().Except(KnownViolations).ToList();
        var stale = KnownViolations.Except(violations).ToList();

        Assert.True(fresh.Count == 0, "Reach a key of another dictionary with {themes:ThemeSharedStyle Key} or {DynamicResource Key}:" + Environment.NewLine + string.Join(Environment.NewLine, fresh));
        Assert.True(stale.Count == 0, "These are fixed, so delete them from KnownViolations:" + Environment.NewLine + string.Join(Environment.NewLine, stale));
    }

    private static string AppSourceRoot() => Path.GetDirectoryName(AppSourceFiles.Find("App.xaml"))!;

    private static IEnumerable<string> DictionaryFiles()
    {
        return Directory.EnumerateFiles(AppSourceRoot(), "*.xaml", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(file => XDocument.Load(file).Root!.Name == XName.Get(DictionaryElement, PresentationNamespace));
    }

    private static HashSet<string> DefinedKeys(string file, HashSet<string> visited)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        if (!visited.Add(file))
        {
            return keys;
        }

        var root = XDocument.Load(file).Root!;
        foreach (var element in root.DescendantsAndSelf())
        {
            if (element.Attribute(XName.Get("Key", XamlNamespace)) is { } key)
            {
                keys.Add(Normalize(key.Value));
            }
            else if (element.Name.LocalName == StyleElement && element.Attribute("TargetType") is { } target)
            {
                keys.Add(Normalize(target.Value));
            }

            if (element.Name.LocalName == DictionaryElement && element.Attribute(SourceAttribute) is { } source)
            {
                var merged = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, source.Value));
                if (File.Exists(merged))
                {
                    keys.UnionWith(DefinedKeys(merged, visited));
                }
            }
        }

        return keys;
    }

    private static string Normalize(string key) => key.StartsWith(TypeKeyPrefix, StringComparison.Ordinal) ? key : key.Trim();

    [GeneratedRegex(@"<Setter\s[^>]*Value=""(?<value>\{ui:(?:SymbolIcon|FontIcon|ImageIcon)[^}]*\})""|<Setter\.Value>\s*(?<element><ui:(?:SymbolIcon|FontIcon|ImageIcon))")]
    private static partial Regex IconSetterPattern();

    [GeneratedRegex(@"\{StaticResource (?<key>\{x:Type [^}]+\}|[^{}\s]+)\}")]
    private static partial Regex StaticReferencePattern();
}
