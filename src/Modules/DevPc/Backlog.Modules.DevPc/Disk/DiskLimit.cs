using Backlog.Modules.DevPc.Abstractions;

namespace Backlog.Modules.DevPc.Disk;

/// <summary>When a drive counts as low.</summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#disk-space</remarks>
public static class DiskLimit
{
    /// <summary>Whether <paramref name="drive"/>'s free share is strictly below <paramref name="limitPercent"/>;
    /// a drive of no size never is.</summary>
    public static bool IsLow(DriveSpace drive, int limitPercent)
    {
        ArgumentNullException.ThrowIfNull(drive);

        // Whole numbers, so a share equal to the limit is never low through a rounding error.
        return drive.TotalBytes > 0 && drive.FreeBytes * 100L < limitPercent * drive.TotalBytes;
    }
}
