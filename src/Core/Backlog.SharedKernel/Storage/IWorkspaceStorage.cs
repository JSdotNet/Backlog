namespace Backlog.SharedKernel.Storage;

/// <summary>A folder change resolved, and for a move copied, but not yet committed: what
/// <see cref="IWorkspaceStorage.CommitRoot"/> takes. Prepared off the window's thread, committed on it.</summary>
public interface IPreparedWorkspaceRoot
{
    /// <summary>The folder the workspace is in now.</summary>
    string Source { get; }

    /// <summary>The folder it changes to, or null when the path was refused.</summary>
    string? Target { get; }
}

/// <summary>What a folder change did.</summary>
/// <param name="Moved">Whether the workspace now sits in another folder.</param>
/// <param name="CopiedData">Whether the data was copied there.</param>
/// <param name="Error">Why it did not change, or null when it did.</param>
public sealed record WorkspaceRootChange(bool Moved, bool CopiedData, string? Error);

/// <summary>
/// The workspace settings file as the Storage settings page reads and writes it (local ADR 0086,
/// local ADR 0085 §5 and §9): the folder the backlog lives in, the repository it backs up to and
/// when, where Devbook snapshots go, and how long the change history is kept. The settings file is
/// shared by every context and owned by none, so <c>Backlog.Infrastructure.FileSystem</c>'s workspace
/// settings store answers it, and the composition root registers it.
/// </summary>
public interface IWorkspaceStorage
{
    /// <summary>The folder the backlog lives in when none was chosen.</summary>
    string DefaultRootDirectory { get; }

    /// <summary>The folder the backlog lives in.</summary>
    string RootDirectory { get; }

    /// <summary>Whether that is the default folder.</summary>
    bool IsDefaultRoot { get; }

    /// <summary>The database file in it.</summary>
    string DatabasePath { get; }

    /// <summary>The Inbox's folder in it.</summary>
    string InboxDirectory { get; }

    /// <summary>The sync product that copies the folder between machines, or null for none.</summary>
    string? SyncedRootProvider { get; }

    /// <summary>Resolves a switch to <paramref name="path"/>, which uses the data already there.</summary>
    IPreparedWorkspaceRoot PrepareUseRoot(string? path);

    /// <summary>Resolves a move to <paramref name="path"/>, copying the data there.</summary>
    IPreparedWorkspaceRoot PrepareMoveRoot(string? path);

    /// <summary>Commits a prepared change; raises the workspace's root change.</summary>
    WorkspaceRootChange CommitRoot(IPreparedWorkspaceRoot prepared);

    /// <summary>The repository backups go to, <c>owner/name</c>, or null for none.</summary>
    string? BackupRepositoryName { get; }

    /// <summary>The same repository as its field is written — <c>alias = owner/name</c> when its
    /// alias is not its name — or null for none.</summary>
    string? BackupRepositoryLine { get; }

    /// <summary>Names the backup repository. Null when it was saved, else why not.</summary>
    string? TrySetBackupRepository(string? repository);

    /// <summary>Forgets the backup repository. Null when it was saved, else why not.</summary>
    string? ClearBackupRepository();

    /// <summary>When the backlog is backed up.</summary>
    BackupSchedule BackupSchedule { get; }

    /// <summary>Changes when the backlog is backed up. Null when it was saved, else why not.</summary>
    string? SetBackupSchedule(BackupSchedule schedule);

    /// <summary>Where Devbook snapshots go when none was chosen.</summary>
    string DefaultDevbookCacheDirectory { get; }

    /// <summary>Where Devbook snapshots go.</summary>
    string DevbookCacheDirectory { get; }

    /// <summary>Whether that is the default folder.</summary>
    bool IsDefaultDevbookCacheDirectory { get; }

    /// <summary>Changes where Devbook snapshots go; blank is the default. Null when saved, else why not.</summary>
    string? SetDevbookCacheDirectory(string? path);

    /// <summary>How many days the change history is kept.</summary>
    int ChangeHistoryDays { get; }

    /// <summary>The day counts the page offers.</summary>
    IReadOnlyList<int> OfferedChangeHistoryDays { get; }

    /// <summary>Changes how many days the change history is kept. Null when saved, else why not.</summary>
    string? SetChangeHistoryDays(int days);
}
