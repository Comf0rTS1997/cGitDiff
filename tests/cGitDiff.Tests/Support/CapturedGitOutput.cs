namespace cGitDiff.Tests.Support;

/// <summary>Reads stdout captured from real git runs, stored under Support/CapturedGitOutput.</summary>
public static class CapturedGitOutput
{
    public static byte[] ReadBytes(string fileName)
    {
        return File.ReadAllBytes(PathOf(fileName));
    }

    private static string PathOf(string fileName)
    {
        return Path.Combine(AppContext.BaseDirectory, "Support", "CapturedGitOutput", fileName);
    }
}
