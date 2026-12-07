using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Sessions.Abstractions;

namespace Backlog.Modules.Factory.Adapters.Sessions;

/// <summary>
/// Queues the session that resumes a parked run (local ADR 0081 §6, ADR 0038 §1 and §2 as amended
/// 2026-12-04): an entry request for the run's pinned entry, so the dispatcher briefs it with the
/// entry request's own fixed brief and no entry text. Made only when a session request for that
/// entry started a session before — the click that queued the run covers its resume. The request
/// joins the queue like a clicked one: a paused queue holds it, the person orders and cancels it,
/// and an open request for the same entry is answered rather than doubled.
/// </summary>
/// <param name="requests">Sessions' request queue, or null on a host without one.</param>
/// <param name="clock">The clock the request is dated by.</param>
public sealed class SessionRequestResumer(Func<ISessionRequestStore?> requests, TimeProvider? clock = null) : IRunResumer
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    /// <inheritdoc />
    public async Task<ResumeOutcome> QueueResumeAsync(string repository, Guid entryId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repository);

        if (requests() is not { } queue) return ResumeOutcome.Refused("This host has no session request queue: continue the entry from the app.");

        var started = (await queue.ListAsync(cancellationToken: cancellationToken).ConfigureAwait(false))
            .Where(request => request.Kind == SessionRequestKind.Entry
                && request.EntryId == entryId
                && string.Equals(request.Repository, repository, StringComparison.OrdinalIgnoreCase)
                && request.State is SessionRequestState.Started or SessionRequestState.Linked)
            .OrderByDescending(request => request.CreatedAt)
            .FirstOrDefault();

        if (started is null)
        {
            return ResumeOutcome.Refused("No session request started this run, so only the person's click can resume it.");
        }

        var candidate = SessionRequests.ForEntry(entryId, started.Repository, started.CloneFolder, _clock.GetUtcNow());
        var answered = await queue.RequestAsync(candidate, cancellationToken).ConfigureAwait(false);

        // The queue answers an open request for the entry instead of storing a second. One still
        // waiting for a dispatcher resumes the run as well as a new one; one whose session started
        // and has not linked is that session, which may be the run's own — ask again later.
        return answered.Id == candidate.Id || answered.StateAt(_clock.GetUtcNow()) is SessionRequestState.Requested or SessionRequestState.Claimed
            ? ResumeOutcome.Done
            : ResumeOutcome.Later("A session for this entry is still starting; the resume is asked for again once it links.");
    }
}
