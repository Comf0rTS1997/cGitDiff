using System.ComponentModel;
using System.Runtime.InteropServices;

namespace cGitDiff.Core.Git;

/// <summary>Looks into a process pipe for bytes nobody has read yet, without reading or waiting.</summary>
internal static partial class GitPipePeek
{
    private const int BrokenPipeErrorCode = 109;

    /// <summary>True when the stream holds unread bytes; a pipe that was cancelled mid-read still holds what the cancelled read did not take.</summary>
    public static bool HasBufferedBytes(Stream stream)
    {
        return stream switch
        {
            FileStream file => PipeHasBytes(file),
            { CanSeek: true } => stream.Position < stream.Length,
            _ => false,
        };
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PeekNamedPipe(SafeHandle pipe, IntPtr buffer, uint bufferSize, IntPtr bytesRead, out uint bytesAvailable, IntPtr bytesLeftInMessage);

    private static bool PipeHasBytes(FileStream pipe)
    {
        if (PeekNamedPipe(pipe.SafeFileHandle, IntPtr.Zero, 0, IntPtr.Zero, out uint available, IntPtr.Zero))
        {
            return available > 0;
        }

        int error = Marshal.GetLastPInvokeError();

        // A pipe whose writers are all gone has nothing left to read.
        return error == BrokenPipeErrorCode ? false : throw new Win32Exception(error);
    }
}
