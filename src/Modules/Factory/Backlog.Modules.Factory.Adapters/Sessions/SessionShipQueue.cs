using Backlog.Modules.Factory.Shipping;
using Backlog.Modules.Sessions.Abstractions;

namespace Backlog.Modules.Factory.Adapters.Sessions;

/// <summary>
/// Queues a ship request in Sessions' session request queue (local ADR 0038 §1 and §2 as
/// amended, ADR 0081 §6). The app makes one only for a run a session request started: an entry
/// request for the run's entry, dispatched — Started or Linked — whose clone folder the ship
/// session starts in. The click that queued the run covers the ship sessions after it.
/// </summary>
public sealed class SessionShipQueue(ISessionRequestStore? store, TimeProvider? clock = null) : IShipSessionQueue
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    /// <inheritdoc />
    public async Task<string?> QueueAsync(ShipRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (store is null) return "This host keeps no session queue, so Backlog cannot start a ship session.";

        var now = _clock.GetUtcNow();
        var started = (await store.ListAsync(cancellationToken: cancellationToken).ConfigureAwait(false))
            .Where(held => held.Kind == SessionRequestKind.Entry
                && held.EntryId == request.EntryId
                && held.StateAt(now) is SessionRequestState.Started or SessionRequestState.Linked
                && string.Equals(held.Repository, request.Repository, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(held => held.CreatedAt)
            .FirstOrDefault();

        if (started is null)
        {
            return $"No session request started the run behind {request.Repository}#{request.PullRequest}, so Backlog may not start a ship session for it.";
        }

        SessionRequest ship;
        try
        {
            ship = SessionRequests.ForShip(
                request.EntryId,
                new ShipRequestTarget(request.Block, request.PullRequest, request.Head),
                started.Repository,
                started.CloneFolder,
                now);
        }
        catch (ArgumentException refused)
        {
            return refused.Message;
        }

        await store.RequestAsync(ship, cancellationToken).ConfigureAwait(false);
        return null;
    }
}
