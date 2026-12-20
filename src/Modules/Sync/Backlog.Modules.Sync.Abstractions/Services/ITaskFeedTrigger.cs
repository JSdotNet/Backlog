namespace Backlog.Modules.Sync.Abstractions.Services;

/// <summary>
/// What an owner may ask of the task exchange's loop (local ADR 0085 §11, decision Q6): Sync
/// declares it and answers it over the loop, and an owner that must wait for a pull — Work's
/// roadmap, before its first read (local ADR 0018, Consequences) — answers its own port over it,
/// so neither side sees the other. A head without task replication registers none.
/// </summary>
public interface ITaskFeedTrigger
{
    /// <summary>
    /// Waits for this device to have pulled once, for at most <paramref name="timeout"/>.
    /// Returns at once when the loop is not running — sync off, or this device not paired — or
    /// once its first cycle has finished, whether it succeeded or failed. Never throws for a
    /// timeout: the caller reads what it holds either way.
    /// </summary>
    Task CatchUpAsync(TimeSpan timeout, CancellationToken cancellationToken = default);
}
