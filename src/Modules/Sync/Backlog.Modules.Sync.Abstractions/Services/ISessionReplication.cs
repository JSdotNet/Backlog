using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sync.Abstractions.Services;

/// <summary>
/// One of this machine's sessions as the session exchange pushes it: the record the wire
/// carries, and what the exchange reads beside it — the session's id and local title for the
/// activity log, and its activity time for the push watermark.
/// </summary>
/// <param name="SessionId">The id the agent issued, which the activity log names the session by.</param>
/// <param name="Title">The local session's title, which the activity log shows; the record carries
/// its own copy, cut to <see cref="SessionRecordLimits.TitleLength"/>.</param>
/// <param name="LastActivityAt">The local session's activity time, which the push watermark
/// advances to.</param>
/// <param name="Record">The record that goes out, built by the owner's mapping.</param>
public sealed record OutgoingSessionRecord(string SessionId, string Title, DateTimeOffset LastActivityAt, SessionRecord Record);

/// <summary>
/// The port the session exchange reads this machine's sessions from and hands the pulled
/// records to; the Sessions context answers it in its adapters.
/// <para>
/// Registered by the Sessions adapters' <c>AddSessionsSync</c> beside <c>AddSessionSyncClient</c>.
/// A head without the replicated-record store has the port unconstructable, and the loop reads
/// that as session sync not composed.
/// </para>
/// </summary>
/// <remarks>Decision: local ADR 0085 §11</remarks>
public interface ISessionReplication
{
    /// <summary>
    /// This machine's own sessions whose activity is later than <paramref name="watermark"/>, as
    /// records, oldest activity first. Empty when none moved.
    /// </summary>
    Task<IReadOnlyList<OutgoingSessionRecord>> ListChangedSinceAsync(DateTimeOffset watermark, CancellationToken cancellationToken = default);

    /// <summary>
    /// Keeps a pull's records — this machine's own among them — in one write. A write that fails
    /// throws, and the exchange leaves its cursor where it was so the next pull reads them again.
    /// </summary>
    void Keep(IReadOnlyList<SessionRecordEntry> entries);
}
