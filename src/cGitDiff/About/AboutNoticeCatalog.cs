using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace cGitDiff.About;

/// <summary>Reads the notices from the resources the ThirdPartyNotices build target embedded; a missing one is a broken build, so it throws.</summary>
public sealed class AboutNoticeCatalog : IAboutNoticeCatalog
{
    public const string ApplicationLicenseId = "MIT";

    private const string ResourcePrefix = "cGitDiff.Notices.";
    private const string ManifestResource = ResourcePrefix + "AboutNotices.json";
    private const string ApplicationResource = ResourcePrefix + "AboutNoticeApplication.txt";

    private static readonly JsonSerializerOptions ManifestOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly Assembly source;

    public AboutNoticeCatalog()
        : this(typeof(AboutNoticeCatalog).Assembly)
    {
    }

    /// <summary>Lets a test read the notices of another assembly.</summary>
    public AboutNoticeCatalog(Assembly source)
    {
        this.source = source;
    }

    public AboutNotice LoadApplication()
    {
        return new AboutNotice(AppIdentity.Name, string.Empty, string.Empty, string.Empty, string.Empty, ApplicationLicenseId, ReadResource(ApplicationResource).Trim());
    }

    public IReadOnlyList<AboutNotice> LoadShipped()
    {
        var entries = JsonSerializer.Deserialize<ManifestEntry[]>(ReadResource(ManifestResource), ManifestOptions)
            ?? throw new InvalidOperationException("The list of third-party notices is empty.");
        return entries.Select(ToNotice).ToList();
    }

    private AboutNotice ToNotice(ManifestEntry entry)
    {
        var text = ReadResource(ResourcePrefix + entry.File).Trim();
        if (text.Length == 0)
        {
            throw new InvalidOperationException($"The license text of {entry.Name} is empty.");
        }

        return new AboutNotice(entry.Name, entry.Package, entry.Version, entry.Use, entry.Url, entry.License, text);
    }

    private string ReadResource(string name)
    {
        using var stream = source.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"The resource {name} is missing from {source.GetName().Name}.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private sealed record ManifestEntry(string Name, string Package, string Version, string Use, string Url, string License, string File);
}
