using Backlog.Modules.DevPc.Abstractions;

namespace Backlog.Modules.DevPc.Adapters.Disk;

/// <summary>Reads a drive's space from Windows through <see cref="DriveInfo"/>.</summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#disk-space</remarks>
public sealed class DriveSpaceReader : IDriveSpaceReader
{
    public static DriveSpaceReader Instance { get; } = new();

    private DriveSpaceReader()
    {
    }

    public DriveSpace? Read(string drive)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(drive);

        var name = DiskLimits.DriveOf(drive);
        try
        {
            var info = new DriveInfo(name);
            return info.IsReady ? new DriveSpace(name, info.AvailableFreeSpace, info.TotalSize) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // A drive that is not there is skipped, as a missing D: is on a PC with one drive.
            return null;
        }
    }
}
