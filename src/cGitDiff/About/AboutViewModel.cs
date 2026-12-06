using System.Reflection;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Git;
using cGitDiff.Platform;

namespace cGitDiff.About;

/// <summary>The About dialog: the app, its license, and the software it ships with their full licenses.</summary>
public sealed partial class AboutViewModel : ObservableObject
{
    private const string Description = "Native Git for Windows — diffs, history graph, blame, worktrees.";
    private const string Windows11Name = "Windows 11";
    private const string Windows10Name = "Windows 10";
    private const int Windows11Build = 22000;
    private const string NotFoundText = "not found";
    private const string CopyrightMarker = "Copyright";
    private const string VersionCopiedText = "Version information copied.";
    private const char BuildMetadataSeparator = '+';

    private readonly IPlatformClipboardService clipboard;
    private readonly IPlatformExternalLauncher launcher;

    public AboutViewModel(IAboutNoticeCatalog catalog, GitEnvironment git, IPlatformClipboardService clipboard, IPlatformExternalLauncher launcher)
    {
        this.clipboard = clipboard;
        this.launcher = launcher;
        ApplicationLicense = catalog.LoadApplication();
        Shipped = catalog.LoadShipped();
        GitSummary = $"Git {git.GitVersion?.ToString() ?? NotFoundText}, Git LFS {git.LfsVersion ?? NotFoundText}";
    }

    /// <summary>What the dialog says after Copy version info: empty until the text was copied.</summary>
    [ObservableProperty]
    private string copyStatus = string.Empty;

    public string Name => AppIdentity.Name;

    public string Summary => Description;

    public string Version => ReadVersion();

    /// <summary>The one-line version the About window shows under the name.</summary>
    public string VersionLine => $"Version {Version} · .NET {Environment.Version.Major} · {(OperatingSystem.IsWindowsVersionAtLeast(10, 0, Windows11Build) ? Windows11Name : Windows10Name)}";

    public string RuntimeText => $"{RuntimeInformation.FrameworkDescription} · {RuntimeInformation.OSDescription}";

    public AboutNotice ApplicationLicense { get; }

    /// <summary>The copyright line of the application license, which the license text itself holds.</summary>
    public string ApplicationCopyright => ApplicationLicense.Text
        .Split('\n')
        .Select(line => line.Trim())
        .FirstOrDefault(line => line.StartsWith(CopyrightMarker, StringComparison.Ordinal)) ?? string.Empty;

    public IReadOnlyList<AboutNotice> Shipped { get; }

    public string GitSummary { get; }

    /// <summary>The text that Copy version info puts on the clipboard.</summary>
    public string VersionInfo => $"{Name} {Version} · {RuntimeText} · {GitSummary}";

    [RelayCommand]
    private void CopyVersionInfo()
    {
        clipboard.SetText(VersionInfo);
        CopyStatus = VersionCopiedText;
    }

    [RelayCommand]
    private void OpenLink(string? url)
    {
        if (url is not null && Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            launcher.TryOpenUri(uri);
        }
    }

    private static string ReadVersion()
    {
        var informational = typeof(AboutViewModel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        return informational?.Split(BuildMetadataSeparator)[0] ?? typeof(AboutViewModel).Assembly.GetName().Version?.ToString() ?? string.Empty;
    }
}
