using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.InteropServices;

using Microsoft.Win32.SafeHandles;

namespace Backlog.Modules.Brain.UnitTests.FileSystem;

/// <summary>
/// Marks a file or folder as OneDrive marks what it syncs: a reparse point that is no link. The
/// tag is a made-up one, since only a sync provider may set OneDrive's own. A marked folder still
/// lists and opens what it holds; a marked file exists but does not open.
/// </summary>
internal static class CloudReparsePoints
{
    private const uint FileTag = 0x00000042;

    // Windows lets a folder that holds something carry a tag only with this bit set.
    private const uint FolderTag = 0x10000000 | FileTag;

    private const uint GenericWrite = 0x40000000;
    private const uint OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000;
    private const uint OpenReparsePoint = 0x00200000;
    private const uint SetReparsePoint = 0x000900A4;

    // REPARSE_GUID_DATA_BUFFER before its data: the tag, the data's length, a reserved word, a GUID.
    private const int HeaderLength = 24;
    private const int DataLength = 4;

    /// <summary>Marks the existing folder at <paramref name="path"/>, or skips the test off Windows.</summary>
    public static void MarkFolderOrSkip(string path) => MarkOrSkip(path, FolderTag);

    /// <summary>Marks the existing file at <paramref name="path"/>, or skips the test off Windows.</summary>
    public static void MarkFileOrSkip(string path) => MarkOrSkip(path, FileTag);

    private static void MarkOrSkip(string path, uint tag)
    {
        if (!OperatingSystem.IsWindows()) Assert.Skip("A reparse point is a Windows file system feature.");

        var buffer = new byte[HeaderLength + DataLength];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, tag);
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(4), DataLength);
        Guid.NewGuid().TryWriteBytes(buffer.AsSpan(8));

        using var handle = CreateFileW(path, GenericWrite, 0, IntPtr.Zero, OpenExisting, BackupSemantics | OpenReparsePoint, IntPtr.Zero);
        if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastPInvokeError());

        if (!DeviceIoControl(handle, SetReparsePoint, buffer, (uint)buffer.Length, IntPtr.Zero, 0, out _, IntPtr.Zero))
            throw new Win32Exception(Marshal.GetLastPInvokeError());

        // A mark that did not take would leave the test proving nothing.
        Assert.True(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint));
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string path, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        SafeFileHandle device, uint code, byte[] input, uint inputLength, IntPtr output, uint outputLength, out uint returned, IntPtr overlapped);
}
