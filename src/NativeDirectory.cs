using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace NtfsHardLink;

internal static class NativeDirectory
{
    // Fixed prefix of FILE_ID_EXTD_DIR_INFO. FileName follows the 128-bit FileId.
    [StructLayout(LayoutKind.Explicit, Size = 88)]
    internal struct Entry
    {
        [FieldOffset(0)] public int NextEntryOffset;
        [FieldOffset(40)] public long EndOfFile;
        [FieldOffset(48)] public long AllocationSize;
        [FieldOffset(56)] public FileAttributes Attributes;
        [FieldOffset(72)] public ulong FileIdLow;
        [FieldOffset(80)] public ulong FileIdHigh;
    }

    private const int FileIdExtdDirectoryInfo = 19;
    private const int ErrorNoMoreFiles = 18;
    private const uint FileListDirectory = 1;
    private const uint FileFlagBackupSemantics = 0x02000000;

    public static IEnumerable<Entry> Files(DirectoryInfo directory, byte[] buffer)
    {
        using var handle = CreateFileW(directory.FullName, FileListDirectory,
            FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open,
            FileFlagBackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid)
            throw Failure(directory, Marshal.GetLastWin32Error());

        while (GetFileInformationByHandleEx(handle, FileIdExtdDirectoryInfo, buffer, buffer.Length))
        {
            int offset = 0;
            while (true)
            {
                var entry = MemoryMarshal.Read<Entry>(buffer.AsSpan(offset));
                if ((entry.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == 0)
                    yield return entry;

                int step = entry.NextEntryOffset;
                if (step == 0)
                    break; // Last record in this batch. Continue with the same handle.
                if (step < 88 || step > buffer.Length - offset - 88)
                    throw new InvalidDataException($"Invalid directory record in {directory.FullName}");
                offset += step;
            }
        }

        int error = Marshal.GetLastWin32Error();
        if (error != ErrorNoMoreFiles)
            throw Failure(directory, error);
    }

    private static IOException Failure(DirectoryInfo directory, int error) =>
        new($"Cannot enumerate {directory.FullName}. {new Win32Exception(error).Message} ({error})");

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share,
        IntPtr security, FileMode mode, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandleEx(
        SafeFileHandle handle, int infoClass, [Out] byte[] buffer, int size);
}
