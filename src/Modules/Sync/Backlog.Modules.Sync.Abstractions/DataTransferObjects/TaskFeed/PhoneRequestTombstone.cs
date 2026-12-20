namespace Backlog.Modules.Sync.Abstractions.DataTransferObjects.TaskFeed;

/// <summary>
/// How a request the phone wrote on the task feed — an impediment edit, an event attachment
/// request — is retired once a desktop has answered it (local ADR 0035 §8): the same document,
/// deleted. One rule for every request kind, published (local ADR 0085 §11) beside the kinds that use
/// it.
/// </summary>
public static class PhoneRequestTombstone
{
    /// <summary>The tombstone that retires <paramref name="change"/>: the same document,
    /// deleted at <paramref name="now"/> — or one tick after its own stamp, on a desktop whose
    /// clock is behind the phone's, so the replica takes it as the later write.</summary>
    public static TaskChange Of(TaskChange change, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(change);

        var stamp = now > change.UpdatedAt ? now : change.UpdatedAt.AddTicks(1);
        return change with { UpdatedAt = stamp, DeletedAt = stamp };
    }
}
