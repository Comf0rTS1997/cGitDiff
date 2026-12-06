namespace cGitDiff.Tests.App;

/// <summary>Finds a file of the app's source tree from where the tests run, for tests that read XAML as text.</summary>
public static class AppSourceFiles
{
    private const string AppFolder = "cGitDiff";
    private const string SourceFolder = "src";

    public static string Find(params string[] relativePath)
    {
        var parts = new[] { SourceFolder, AppFolder }.Concat(relativePath).ToArray();
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            var candidate = Path.Combine(new[] { directory.FullName }.Concat(parts).ToArray());
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException($"Could not find {string.Join('/', parts)} above {AppContext.BaseDirectory}.");
    }
}
