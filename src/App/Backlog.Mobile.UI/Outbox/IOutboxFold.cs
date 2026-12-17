namespace Backlog.Mobile.UI.Outbox;

/// <summary>
/// Folds entries waiting in the outbox into one it has set aside, so a change
/// queued behind an entry the service refused travels with it instead of reaching
/// the service on its own, about something the service never received. The outbox asks
/// under its write lock and applies the first answer. A fold changes nothing itself until
/// <see cref="Removed"/> says the set-aside entry is gone.
/// </summary>
public interface IOutboxFold
{
    /// <summary>What <paramref name="setAside"/> becomes with the entries in
    /// <paramref name="waiting"/> that belong to it — oldest first, the set-aside
    /// entry among them — or null when none does.</summary>
    OutboxFold? Fold(OutboxEntry setAside, IReadOnlyList<OutboxEntry> waiting);

    /// <summary>The outbox took <paramref name="setAside"/> off the device on this
    /// fold's answer of no payload: what the entry held outside the outbox — a talk
    /// note's files — can go now, and not before.</summary>
    void Removed(OutboxEntry setAside)
    {
    }
}

/// <summary>A fold's answer: the set-aside entry's new payload, or null when the
/// set-aside entry itself leaves the outbox unsent, and the ids of the waiting
/// entries it took in, which leave the outbox unsent.</summary>
public sealed record OutboxFold(string? PayloadJson, IReadOnlyList<Guid> Absorbed);
