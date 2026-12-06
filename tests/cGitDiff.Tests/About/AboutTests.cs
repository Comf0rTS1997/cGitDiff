using cGitDiff.About;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Shell;

namespace cGitDiff.Tests.About;

public sealed class AboutNoticeCatalogTests
{
    private static readonly string[] ShippedNames =
    [
        "WPF UI",
        "Fluent System Icons",
        "AvalonEdit",
        "CommunityToolkit.Mvvm",
        "Microsoft.Extensions.DependencyInjection",
        ".NET and WPF",
    ];

    private readonly AboutNoticeCatalog catalog = new();

    [Fact]
    public void EveryShippedPackage_HasVersionUseUrlLicenseAndANonEmptyEmbeddedText()
    {
        var shipped = catalog.LoadShipped();

        Assert.All(shipped, notice =>
        {
            Assert.False(string.IsNullOrWhiteSpace(notice.Version), notice.Name);
            Assert.False(string.IsNullOrWhiteSpace(notice.Use), notice.Name);
            Assert.True(Uri.TryCreate(notice.Url, UriKind.Absolute, out _), notice.Name);
            Assert.False(string.IsNullOrWhiteSpace(notice.License), notice.Name);
            Assert.True(notice.HasText, notice.Name);
        });
    }

    [Fact]
    public void ThePackagesTheDesignNames_AreAllListed()
    {
        var names = catalog.LoadShipped().Select(notice => notice.Name).ToList();

        Assert.All(ShippedNames, name => Assert.Contains(name, names));
    }

    [Fact]
    public void TheTextsComeFromThePackages_NotFromTheSource()
    {
        var shipped = catalog.LoadShipped();

        Assert.Contains("Leszek Pomianowski", shipped.Single(notice => notice.Name == "WPF UI").Text);
        Assert.Contains("fluentui-system-icons", shipped.Single(notice => notice.Name == "Fluent System Icons").Url);
        Assert.Contains("Microsoft Corporation", shipped.Single(notice => notice.Name == "Fluent System Icons").Text);
        Assert.Contains("AlphaSierraPapa", shipped.Single(notice => notice.Name == "AvalonEdit").Text);
        Assert.Contains(".NET Foundation", shipped.Single(notice => notice.Name == "CommunityToolkit.Mvvm").Text);
    }

    [Fact]
    public void EveryMitText_CarriesTheCopyrightLineAndThePermissionText()
    {
        var mit = catalog.LoadShipped().Where(notice => notice.License == "MIT").ToList();

        Assert.NotEmpty(mit);
        Assert.All(mit, notice =>
        {
            Assert.Contains("Copyright", notice.Text);
            Assert.Contains("Permission is hereby granted", notice.Text);
            Assert.Contains("THE SOFTWARE IS PROVIDED \"AS IS\"", notice.Text);
        });
    }

    [Fact]
    public void TheApplicationLicense_IsTheRepositoryLicense()
    {
        var application = catalog.LoadApplication();

        Assert.Equal("MIT", application.License);
        Assert.Contains("Copyright (c) 2026 comf0rts", application.Text);
    }

    [Fact]
    public void ThirdPartyNoticesTxt_SitsNextToTheExe_AndNamesEveryPackage()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.txt");

        Assert.True(File.Exists(path), path);
        var text = File.ReadAllText(path);
        Assert.All(catalog.LoadShipped(), notice => Assert.Contains(notice.Name, text));
    }

    [Fact]
    public void ALicenseFileNextToTheExe_IsTheApplicationLicense()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "LICENSE");

        Assert.True(File.Exists(path), path);
        Assert.Contains("comf0rts", File.ReadAllText(path));
    }

    [Fact]
    public void AMissingResource_IsABrokenBuild_AndThrows()
    {
        var catalogOfAnotherAssembly = new AboutNoticeCatalog(typeof(string).Assembly);

        Assert.Throws<InvalidOperationException>(() => catalogOfAnotherAssembly.LoadShipped());
    }
}

public sealed class AboutViewModelTests
{
    private readonly FakeClipboard clipboard = new();
    private readonly FakeLauncher launcher = new();
    private readonly GitEnvironment git = new();
    private readonly AboutViewModel viewModel;

    public AboutViewModelTests()
    {
        viewModel = new AboutViewModel(new AboutNoticeCatalog(), git, clipboard, launcher);
    }

    [Fact]
    public void TheHero_NamesTheAppItsVersionAndTheRuntime()
    {
        Assert.Equal("cGitDiff", viewModel.Name);
        Assert.False(string.IsNullOrWhiteSpace(viewModel.Version));
        Assert.Contains(".NET", viewModel.RuntimeText);
    }

    [Fact]
    public void TheVersionLine_IsTheDemosOneLine()
    {
        Assert.Matches(@"^Version \S+ · \.NET \d+ · Windows 1[01]$", viewModel.VersionLine);
        Assert.Equal("Native Git for Windows — diffs, history graph, blame, worktrees.", viewModel.Summary);
    }

    [Fact]
    public void TheCopyrightLine_IsReadFromTheLicenseText()
    {
        Assert.Equal("Copyright (c) 2026 comf0rts", viewModel.ApplicationCopyright);
    }

    [Fact]
    public void CopyVersionInfo_PutsTheAppRuntimeAndGitVersionsOnTheClipboard_AndSaysSo()
    {
        Assert.Equal(string.Empty, viewModel.CopyStatus);
        viewModel.CopyVersionInfoCommand.Execute(null);

        var copied = Assert.Single(clipboard.Copied);
        Assert.StartsWith("cGitDiff ", copied);
        Assert.Contains("Git ", copied);
        Assert.Equal("Version information copied.", viewModel.CopyStatus);
    }

    [Fact]
    public void LinksOpenInTheBrowser_AndOnlyRealOnes()
    {
        viewModel.OpenLinkCommand.Execute("https://github.com/lepoco/wpfui");
        viewModel.OpenLinkCommand.Execute("not a link");
        viewModel.OpenLinkCommand.Execute(null);

        Assert.Equal(["https://github.com/lepoco/wpfui"], launcher.Opened);
    }

    private sealed class FakeLauncher : cGitDiff.Platform.IPlatformExternalLauncher
    {
        public List<string> Opened { get; } = [];

        public void ShowInExplorer(string path)
        {
        }

        public void OpenFolder(string folder)
        {
        }

        public void OpenTerminal(string folder)
        {
        }

        public void OpenFile(string path)
        {
        }

        public bool TryOpenUri(Uri uri)
        {
            Opened.Add(uri.AbsoluteUri);
            return true;
        }
    }
}
