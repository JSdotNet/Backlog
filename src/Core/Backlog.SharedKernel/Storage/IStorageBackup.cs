namespace Backlog.SharedKernel.Storage;

/// <summary>What the last backup did, as the Storage settings page shows it.</summary>
/// <param name="SucceededAt">When a backup last reached the repository, or null while none has.</param>
/// <param name="Committed">Whether the last success wrote a commit, or found the repository already
/// holding these exact bytes.</param>
/// <param name="Error">Why the last attempt failed, or null when it did not.</param>
/// <param name="DailyCopies">How many days this machine has committed a copy on.</param>
/// <param name="UploadBytes">The size of the last upload as sent, encoding included, or null while
/// no run has made one.</param>
/// <param name="UploadNearLimit">Whether that upload is near the repository's file limit.</param>
public sealed record StorageBackupStatus(
    DateTimeOffset? SucceededAt,
    bool Committed,
    string? Error,
    int DailyCopies,
    long? UploadBytes,
    bool UploadNearLimit);

/// <summary>
/// The backup of the database to the repository the workspace names (local ADR 0086 §14), as the
/// Storage settings page reads and starts it. When it runs is a workspace setting
/// (<see cref="IWorkspaceStorage.BackupSchedule"/>). <c>Backlog.Infrastructure.FileSystem</c>'s backup
/// worker answers it (local ADR 0085 §5).
/// </summary>
public interface IStorageBackup
{
    /// <summary>The path in the repository each backup replaces, the same in every host, so the
    /// Backup card can name it in a host that backs nothing up.</summary>
    const string RepositoryPath = "backlog/backlog.db";

    /// <summary>The file what the last backup did is kept in.</summary>
    string StorePath { get; }

    /// <summary>The largest file the repository takes, in bytes.</summary>
    long UploadLimitBytes { get; }

    /// <summary>Whether a backup is under way.</summary>
    bool IsRunning { get; }

    /// <summary>When the next scheduled backup is due, in local time, or null while none is.</summary>
    DateTimeOffset? NextDue { get; }

    /// <summary>What the last backup did.</summary>
    StorageBackupStatus Last { get; }

    /// <summary>Raised whenever any of the above changes.</summary>
    event Action? Changed;

    /// <summary>Starts a backup now, unless one is under way.</summary>
    void RequestBackup();
}
