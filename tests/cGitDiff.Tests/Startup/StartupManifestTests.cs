using System.Xml.Linq;

namespace cGitDiff.Tests.Startup;

public sealed class StartupManifestTests
{
    private const string SettingsNamespace = "http://schemas.microsoft.com/SMI/2016/WindowsSettings";
    private const string SolutionFile = "cGitDiff.slnx";

    [Fact]
    public void Long_path_awareness_uses_the_namespace_windows_reads()
    {
        XElement longPath = SettingsOf("longPathAware");

        Assert.Equal(XNamespace.Get(SettingsNamespace), longPath.Name.Namespace);
        Assert.Equal("true", longPath.Value);
    }

    [Fact]
    public void Dpi_awareness_uses_the_same_namespace()
    {
        XElement dpi = SettingsOf("dpiAwareness");

        Assert.Equal(XNamespace.Get(SettingsNamespace), dpi.Name.Namespace);
        Assert.Equal("PerMonitorV2", dpi.Value);
    }

    [Fact]
    public void The_manifest_is_found_from_the_test_output_folder()
    {
        Assert.True(File.Exists(ManifestPath()));
    }

    private static XElement SettingsOf(string localName)
    {
        XDocument manifest = XDocument.Load(ManifestPath());
        return manifest.Descendants().Single(element => element.Name.LocalName == localName);
    }

    private static string ManifestPath()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);

        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, SolutionFile)))
        {
            folder = folder.Parent;
        }

        if (folder is null)
        {
            throw new InvalidOperationException($"{SolutionFile} was not found above {AppContext.BaseDirectory}.");
        }

        return Path.Combine(folder.FullName, "src", "cGitDiff", "app.manifest");
    }
}
