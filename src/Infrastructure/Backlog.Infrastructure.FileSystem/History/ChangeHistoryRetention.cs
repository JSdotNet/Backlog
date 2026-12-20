namespace Backlog.Infrastructure.FileSystem;

/// <summary>
/// The numbers that keep the change journal bounded (local ADR 0086 §11): the periods
/// the person may keep it for. The backup's size limit is <see cref="BackupUploadLimit"/>'s:
/// the backup leaves the journal out, so its retention does not move that figure.
/// </summary>
public static class ChangeHistoryRetention
{
    /// <summary>The periods offered, in days.</summary>
    public static IReadOnlyList<int> Offered { get; } = [30, 90, 365];

    /// <summary>The period kept until somebody chooses another.</summary>
    public const int DefaultDays = 90;

    /// <summary>A stored period, or <see cref="DefaultDays"/> when it is absent or
    /// not one of <see cref="Offered"/>.</summary>
    public static int Normalize(int? days) =>
        days is { } value && Offered.Contains(value) ? value : DefaultDays;
}
