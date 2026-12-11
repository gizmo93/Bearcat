using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Bearcat.Media.BluRay;

[SupportedOSPlatform("windows")]
internal static class WindowsSparseFile
{
    private const uint SetSparseFileSystemControlCode = 0x000900C4;

    public static void MarkAsSparse(SafeFileHandle fileHandle)
    {
        var succeeded = DeviceIoControl(
            fileHandle: fileHandle,
            controlCode: SetSparseFileSystemControlCode,
            inputBuffer: IntPtr.Zero,
            inputBufferSizeBytes: 0,
            outputBuffer: IntPtr.Zero,
            outputBufferSizeBytes: 0,
            returnedSizeBytes: out _,
            overlapped: IntPtr.Zero
        );

        if (!succeeded)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        SafeFileHandle fileHandle,
        uint controlCode,
        IntPtr inputBuffer,
        uint inputBufferSizeBytes,
        IntPtr outputBuffer,
        uint outputBufferSizeBytes,
        out uint returnedSizeBytes,
        IntPtr overlapped
    );
}
