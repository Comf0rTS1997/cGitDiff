using System.Collections;
using System.Windows;
using System.Windows.Controls;

namespace cGitDiff.Tests.App;

/// <summary>Finds the DataTemplates a view file declares itself: item and content templates, resources and style setters, down its logical tree.</summary>
internal sealed class XamlSmokeInlineTemplates
{
    private const string ChosenTemplatePropertyName = "Template";

    private readonly HashSet<object> visited = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<object> known;
    private readonly List<(string Name, DataTemplate Template)> found = [];

    /// <summary>The templates in <paramref name="known"/> are not reported, as the app-wide run loads them already.</summary>
    public XamlSmokeInlineTemplates(IEnumerable<DataTemplate> known)
    {
        this.known = new HashSet<object>(known, ReferenceEqualityComparer.Instance);
    }

    /// <summary>The templates found so far; scanning a loaded template adds the templates nested in it.</summary>
    public IReadOnlyList<(string Name, DataTemplate Template)> Found => found;

    public void Scan(string scope, DependencyObject root)
    {
        var pending = new Stack<DependencyObject>();
        pending.Push(root);
        while (pending.TryPop(out var node))
        {
            if (!visited.Add(node))
            {
                continue;
            }

            var nestedView = IsNestedView(node, root);
            ScanNode(scope, node, nestedView);
            if (nestedView)
            {
                continue;
            }

            foreach (var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
            {
                pending.Push(child);
            }
        }
    }

    private static ResourceDictionary? ResourcesOf(DependencyObject node)
    {
        return node switch
        {
            FrameworkElement element => element.Resources,
            FrameworkContentElement content => content.Resources,
            _ => null,
        };
    }

    private static string Describe(DependencyObject node)
    {
        var name = (node as FrameworkElement)?.Name ?? (node as FrameworkContentElement)?.Name;
        return string.IsNullOrEmpty(name) ? node.GetType().Name : $"{node.GetType().Name} {name}";
    }

    private static IEnumerable<SetterBase> SettersOf(Style style)
    {
        foreach (var setter in style.Setters)
        {
            yield return setter;
        }

        foreach (var trigger in style.Triggers)
        {
            SetterBaseCollection? setters = trigger switch
            {
                Trigger plain => plain.Setters,
                DataTrigger data => data.Setters,
                MultiTrigger multi => multi.Setters,
                MultiDataTrigger multiData => multiData.Setters,
                _ => null,
            };
            if (setters is null)
            {
                continue;
            }

            foreach (var setter in setters)
            {
                yield return setter;
            }
        }
    }

    // A view inside another view is loaded on its own, where its templates see the ancestors they bind to.
    private static bool IsNestedView(DependencyObject node, DependencyObject root)
    {
        return !ReferenceEquals(node, root)
            && node is UserControl or Page or Window
            && node.GetType().Assembly == typeof(AppComposition).Assembly;
    }

    private void ScanNode(string scope, DependencyObject node, bool localValuesOnly)
    {
        var owner = $"{scope} > {Describe(node)}";
        var values = node.GetLocalValueEnumerator();
        while (values.MoveNext())
        {
            // The internal Template of a content presenter holds the template it chose itself, not one the view declares.
            if (values.Current.Property.Name != ChosenTemplatePropertyName)
            {
                AddValue(values.Current.Value, $"{owner}.{values.Current.Property.Name}");
            }
        }

        if (!localValuesOnly && ResourcesOf(node) is { } resources)
        {
            AddResources(resources, $"{owner}.Resources");
        }
    }

    private void AddValue(object? value, string name)
    {
        switch (value)
        {
            case HierarchicalDataTemplate hierarchical:
                AddTemplate(hierarchical, name);
                AddValue(hierarchical.ItemTemplate, $"{name}.ItemTemplate");
                break;
            case DataTemplate template:
                AddTemplate(template, name);
                break;
            case Style style:
                AddStyle(style, name);
                break;
        }
    }

    private void AddTemplate(DataTemplate template, string name)
    {
        if (known.Add(template))
        {
            found.Add((name, template));
        }
    }

    private void AddResources(ResourceDictionary dictionary, string name)
    {
        if (!visited.Add(dictionary))
        {
            return;
        }

        foreach (DictionaryEntry entry in dictionary)
        {
            AddValue(entry.Value, $"{name}[{entry.Key}]");
        }

        foreach (var merged in dictionary.MergedDictionaries)
        {
            AddResources(merged, name);
        }
    }

    private void AddStyle(Style style, string name)
    {
        if (!visited.Add(style))
        {
            return;
        }

        foreach (var setter in SettersOf(style).OfType<Setter>())
        {
            AddValue(setter.Value, $"{name}.{setter.Property.Name}");
        }

        AddResources(style.Resources, $"{name}.Resources");
        if (style.BasedOn is { } baseStyle)
        {
            AddStyle(baseStyle, name);
        }
    }
}
