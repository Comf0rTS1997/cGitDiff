using System.Runtime.InteropServices;
using System.Text;

namespace cGitDiff.Tests.Support;

/// <summary>Creates and removes scratch folders, including read-only git object files.</summary>
public static class TempDirectory
{
    private const int DeleteAttempts = 8;
    private const int FirstRetryDelayMilliseconds = 50;
    private const int RetryDelayGrowth = 2;
    private const int MaxPathChars = 32767;

    public static string BasePath { get; } = ExpandShortNames(Path.Combine(Path.GetTempPath(), "cgitdiff-tests"));

    public static string Create(string prefix)
    {
        string path = Path.Combine(BasePath, $"{prefix}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    public static string ExpandShortNames(string path)
    {
        Directory.CreateDirectory(path);
        var buffer = new StringBuilder(MaxPathChars);
        uint length = GetLongPathName(path, buffer, (uint)buffer.Capacity);
        return length == 0 || length > MaxPathChars ? path : Path.TrimEndingDirectorySeparator(buffer.ToString());
    }

    /// <summary>Removes the folder, retrying with back-off; a folder that stays locked is logged, never thrown, because cleanup must not fail a test.</summary>
    public static void Delete(string path)
    {
        _ = TryDelete(path);
    }

    public static bool TryDelete(string path)
    {
        int delay = FirstRetryDelayMilliseconds;

        for (int attempt = 1; Directory.Exists(path); attempt++)
        {
            try
            {
                ClearReadOnly(path);
                Directory.Delete(path, true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (attempt == DeleteAttempts)
                {
                    Console.Error.WriteLine($"Could not delete the scratch folder {path} after {attempt} attempts, it stays behind: {exception.Message}");
                    return false;
                }

                Thread.Sleep(delay);
                delay *= RetryDelayGrowth;
            }
        }

        return true;
    }

    private static void ClearReadOnly(string path)
    {
        foreach (string entry in Directory.EnumerateFileSystemEntries(path, "*", SearchOption.AllDirectories))
        {
            FileAttributes attributes = File.GetAttributes(entry);

            if ((attributes & FileAttributes.ReadOnly) != 0)
            {
                File.SetAttributes(entry, attributes & ~FileAttributes.ReadOnly);
            }
        }
    }

    [DllImport("kernel32.dll", EntryPoint = "GetLongPathNameW", CharSet = CharSet.Unicode)]
    private static extern uint GetLongPathName(string shortPath, StringBuilder longPath, uint bufferSize);
}
