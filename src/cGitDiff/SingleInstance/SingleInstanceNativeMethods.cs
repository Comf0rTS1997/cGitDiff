using System.Runtime.InteropServices;

namespace cGitDiff.SingleInstance;

internal static partial class SingleInstanceNativeMethods
{
    public const int AllowAnyProcess = -1;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AllowSetForegroundWindow(int processId);
}
