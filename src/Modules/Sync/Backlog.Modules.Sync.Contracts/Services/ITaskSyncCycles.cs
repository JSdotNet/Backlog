namespace Backlog.Modules.Sync.Contracts.Services;

/// <summary>
/// What a screen outside Sync may read of the task exchange's loop: that a cycle started or
/// ended, and what the last one applied. Sync declares it and answers it over the loop; the
/// desktop shell's windows reload the task list on it, and Home the Inbox too, so the shell sees
/// no sync adapter (local ADR 0085 §5). A head without task replication registers none.
/// </summary>
public interface ITaskSyncCycles
{
    /// <summary>
    /// Raised at both ends of a cycle, whether it succeeded or failed. A cycle that declines to
    /// start raises neither. Raised on a thread pool thread: a renderer has to marshal.
    /// </summary>
    event Action? Changed;

    /// <summary>True while a cycle is in flight.</summary>
    bool IsSyncing { get; }

    /// <summary>The last cycle that succeeded, or null before the first. Left alone by a
    /// failure.</summary>
    TaskSyncCycle? LastCycle { get; }

    /// <summary>True when the last cycle failed; cleared by the next success.</summary>
    bool LastFailed { get; }
}

/// <summary>One finished task sync cycle as a reader outside Sync sees it.</summary>
/// <param name="At">When the cycle finished; two raises of the same cycle carry the same value.</param>
/// <param name="Applied">How many pulled changes changed something on this device; its own
/// echo counts none.</param>
public sealed record TaskSyncCycle(DateTimeOffset At, int Applied);
