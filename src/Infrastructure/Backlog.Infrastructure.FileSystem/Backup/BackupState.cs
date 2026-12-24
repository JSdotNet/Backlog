using System.Text.Json;
using Backlog.SharedKernel.Storage;

namespace Backlog.Infrastructure.FileSystem;

/// <summary>What the last backup attempt did, for the schedule to count from and the
/// settings screen to show.</summary>
/// <param name="AttemptedAt">When the last attempt ran, whether or not it got
/// anywhere; a slot between this and now is a backup that is owed.</param>
/// <param name="SucceededAt">When a backup last reached the repository, or null
/// while none has, so a failing machine still says when it last worked.</param>
/// <param name="Committed">Whether the last success wrote a commit, or found
/// the repository already holding these exact bytes.</param>
/// <param name="Error">Why the last attempt failed, or null when it did not.</param>
public sealed record BackupState(
    DateTimeOffset? AttemptedAt,
    DateTimeOffset? SucceededAt,
    bool Committed,
    string? Error)
{
    /// <summary>A machine that has never tried.</summary>
    public static BackupState None { get; } = new(null, null, false, null);

    /// <summary>
    /// How many days this machine has committed a copy on — the daily copies the
    /// repository's history keeps; only grows, and a second commit on a day does
    /// not add one. Counted here so the settings screen needs no network call;
    /// zero when the state file does not carry it.
    /// </summary>
    public int DailyCopies { get; init; }

    /// <summary>When this machine last committed a copy, or null while it never
    /// has. What <see cref="DailyCopies"/> compares a new commit's day with.</summary>
    public DateTimeOffset? LastCopyAt { get; init; }

    /// <summary>
    /// The size in bytes of the copy the last run uploaded, or null while no run
    /// has made one. What the Backup card's size warning reads: the copy leaves the
    /// change journal out (local ADR 0086 §11), so <c>backlog.db</c> on disk is not
    /// the file a backup sends. A state file written before the figure existed
    /// reads as null, and the card warns after the next backup.
    /// </summary>
    public long? LastCopyBytes { get; init; }
}

/// <summary>Where <see cref="BackupState"/> is kept between runs.</summary>
public interface IBackupStateStore
{
    BackupState Current { get; }

    string StorePath { get; }

    void Save(BackupState state);
}

/// <summary>
/// <see cref="BackupState"/> as one small JSON file beside the per-user
/// settings; a file that cannot be read reads as <see cref="BackupState.None"/>.
/// Not in <c>settings.json</c>: the worker writes this from a thread-pool thread,
/// and the settings store belongs to the single-threaded settings screen.
/// </summary>
public sealed class FileBackupStateStore : IBackupStateStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly JsonFileStore<BackupState> _file;

    public FileBackupStateStore(string path)
    {
        _file = new JsonFileStore<BackupState>(path, JsonOptions);

        Current = _file.Load() ?? BackupState.None;
    }

    public BackupState Current { get; private set; }

    public string StorePath => _file.Path;

    /// <summary>Adopts, then writes. The other order — the one the sync stores
    /// use — exists so a failed write leaves a watermark alone; here the value
    /// is a report rather than a position, and the screen should show what the
    /// run just did even when the disk would not take it.</summary>
    public void Save(BackupState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        Current = state;

        // A refused write: the next start will count from the run before this one
        // and may take one backup the schedule did not owe. That is the whole cost.
        _file.TrySave(state);
    }
}
