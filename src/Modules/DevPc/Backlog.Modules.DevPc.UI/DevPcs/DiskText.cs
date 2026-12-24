using System.Globalization;
using Backlog.Modules.DevPc.Contracts;

namespace Backlog.Modules.DevPc.UI.DevPcs;

/// <summary>
/// How the disk space screens write sizes and shares, in decimal gigabytes as the design's Disk
/// artboards do. One culture for every PC, so "1,000 GB" reads the same in each.
/// </summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#disk-space</remarks>
internal static class DiskText
{
    private const double Gigabyte = 1_000_000_000d;
    private const double Megabyte = 1_000_000d;

    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    /// <summary>A worktree's size or the space freed: "12.1 GB", or "450 MB" under a gigabyte.</summary>
    public static string Size(long bytes) => bytes < Gigabyte
        ? string.Create(Culture, $"{bytes / Megabyte:N0} MB")
        : string.Create(Culture, $"{bytes / Gigabyte:N1} GB");

    /// <summary>A drive's free space or size: "60 GB", "89.4 GB", "1,000 GB".</summary>
    public static string DriveSize(long bytes) => string.Create(Culture, $"{bytes / Gigabyte:#,##0.#} GB");

    /// <summary>"D: 60 GB free of 500 GB".</summary>
    public static string DriveLine(DriveSpace space) =>
        $"{space.Name} {DriveSize(space.FreeBytes)} free of {DriveSize(space.TotalBytes)}";

    /// <summary>The free share in whole percent, "12%"; with one decimal when rounding would lift a low
    /// drive to its limit, so "15%" never stands beside "below your limit of 15%".</summary>
    public static string Percent(DriveSpace space, int limitPercent)
    {
        var share = space.FreePercent;
        var rounded = Math.Round(share, MidpointRounding.AwayFromZero);

        return share < limitPercent && rounded >= limitPercent
            ? string.Create(Culture, $"{Math.Floor(share * 10) / 10:0.0}%")
            : string.Create(Culture, $"{rounded:0}%");
    }

    /// <summary>"Drive D: is running out of space", or "Drives C: and D: are …" for more than one.</summary>
    public static string LowHeading(IReadOnlyList<DriveReading> low) => low.Count == 1
        ? $"Drive {low[0].Name} is running out of space"
        : $"Drives {Joined(low.Select(drive => drive.Name))} are running out of space";

    /// <summary>"C:", "C: and D:", "B:, C: and D:".</summary>
    public static string Joined(IEnumerable<string> parts)
    {
        var list = parts.ToList();
        return list.Count <= 1
            ? string.Concat(list)
            : $"{string.Join(", ", list.Take(list.Count - 1))} and {list[^1]}";
    }

    /// <summary>"1 worktree", "4 worktrees".</summary>
    public static string Worktrees(int count) => count == 1 ? "1 worktree" : $"{count} worktrees";

    /// <summary>"1 container", "4 containers".</summary>
    public static string Containers(int count) => count == 1 ? "1 container" : $"{count} containers";

    /// <summary>How long before <paramref name="now"/> something was, in local calendar days: "today", "yesterday",
    /// "9 days ago"; "never ran" when it never was.</summary>
    public static string Ago(DateTimeOffset? at, DateTimeOffset now) => at is not { } moment
        ? "never ran"
        : (now.ToLocalTime().Date - moment.ToLocalTime().Date).Days switch
        {
            <= 0 => "today",
            1 => "yesterday",
            var days => string.Create(Culture, $"{days:N0} days ago")
        };

    /// <summary>The drive letter alone, lower case, for a test id: "d" for <c>D:</c>.</summary>
    public static string Slug(string drive) => drive.TrimEnd(':').ToLowerInvariant();
}
