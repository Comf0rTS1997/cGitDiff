using System.Xml;
using System.Xml.Linq;

namespace cGitDiff.Tests.Perf;

/// <summary>AC4 by source scan: every list and picker row control in the app markup virtualizes, or sits in a box with a height limit.</summary>
public sealed class PerfAuditVirtualizationTests
{
    private const string ListTag = "ListBox";
    private const string ListViewTag = "ListView";
    private const string ItemsPanelSuffix = ".ItemsPanel";
    private const string VirtualizingAttribute = "VirtualizingPanel.IsVirtualizing";
    private const string CanContentScrollAttribute = "ScrollViewer.CanContentScroll";
    private const string VirtualizingPanelTag = "VirtualizingStackPanel";
    private static readonly string[] UnboundedParents = ["StackPanel", "ScrollViewer"];
    private static readonly string[] HeightLimits = ["MaxHeight", "Height"];

    [Fact]
    public void Every_list_control_in_the_app_markup_virtualizes_and_has_a_bounded_height()
    {
        List<string> problems = [];
        int lists = 0;

        foreach (string file in Directory.EnumerateFiles(FindAppFolder(), "*.xaml", SearchOption.AllDirectories).Where(file => !IsBuildOutput(file)))
        {
            XDocument document = XDocument.Load(file, LoadOptions.SetLineInfo);

            foreach (XElement list in document.Descendants().Where(IsList))
            {
                lists++;
                problems.AddRange(Check(file, list));
            }
        }

        Assert.True(lists > 0, "No list controls were found, so the scan looked in the wrong place.");
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    private static IEnumerable<string> Check(string file, XElement list)
    {
        string where = $"{Path.GetFileName(file)}:{((IXmlLineInfo)list).LineNumber}";

        if (string.Equals((string?)list.Attribute(VirtualizingAttribute), "False", StringComparison.OrdinalIgnoreCase))
        {
            yield return $"{where} turns virtualization off.";
        }

        if (string.Equals((string?)list.Attribute(CanContentScrollAttribute), "False", StringComparison.OrdinalIgnoreCase))
        {
            yield return $"{where} turns off content scrolling, which turns virtualization off.";
        }

        XElement? panel = list.Elements().FirstOrDefault(child => child.Name.LocalName.EndsWith(ItemsPanelSuffix, StringComparison.Ordinal))?.Descendants().FirstOrDefault(element => element.Name.LocalName.EndsWith("Panel", StringComparison.Ordinal));

        if (panel is not null && panel.Name.LocalName != VirtualizingPanelTag)
        {
            yield return $"{where} replaces the items panel with {panel.Name.LocalName}, which does not virtualize.";
        }

        bool inUnboundedParent = list.Ancestors().Any(ancestor => UnboundedParents.Contains(ancestor.Name.LocalName));
        // A container between the list and the unbounded parent bounds it too, such as a Border of fixed height.
        bool limited = list.AncestorsAndSelf().TakeWhile(element => !UnboundedParents.Contains(element.Name.LocalName)).Any(element => HeightLimits.Any(limit => element.Attribute(limit) is not null));

        if (inUnboundedParent && !limited)
        {
            yield return $"{where} sits in a StackPanel or ScrollViewer without a height limit, so it would build every row.";
        }
    }

    private static bool IsList(XElement element)
    {
        return element.Name.LocalName is ListTag or ListViewTag;
    }

    private static bool IsBuildOutput(string file)
    {
        string[] parts = file.Split(Path.DirectorySeparatorChar);
        return parts.Contains("obj") || parts.Contains("bin");
    }

    private static string FindAppFolder()
    {
        string? folder = AppContext.BaseDirectory;

        while (folder is not null)
        {
            string candidate = Path.Combine(folder, "src", "cGitDiff");

            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            folder = Path.GetDirectoryName(folder);
        }

        throw new DirectoryNotFoundException("The app source folder was not found above the test output.");
    }
}
