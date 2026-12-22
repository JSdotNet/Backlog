using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;

namespace Backlog.Modules.Sessions.Sync;

/// <summary>
/// What this device has been told about other environments' sessions, and how
/// much of it there was.
/// </summary>
/// <param name="Entries">The records kept, newest activity first.</param>
/// <param name="Dropped">How many distinct sessions the cap has discarded over
/// this store's life. Kept so the surface can still say the list is partial:
/// <c>AgentSessionCatalog.Discovered</c> means "how many existed, before the cap",
/// and a store that only counted what it had left would report a truncated list
/// as the whole history — which is the one thing a capped list must not do.</param>
public sealed record ReplicatedSessions(IReadOnlyList<SessionRecordEntry> Entries, int Dropped)
{
    public static ReplicatedSessions Empty { get; } = new([], 0);
}

/// <summary>
/// Where the records pulled from the owner's feed are kept.
/// <para>
/// Persisted, because a pull's cursor moves past the records once they are kept and
/// the feed never sends them again. Answers without a network call, so an offline
/// device shows the last thing it was told.
/// </para>
/// </summary>
public interface IReplicatedSessionStore
{
    /// <summary>What is held now, or <see cref="ReplicatedSessions.Empty"/> when
    /// nothing is, including when what is on disk cannot be read: a fresh pull
    /// recovers that, throwing would not.</summary>
    ReplicatedSessions Current { get; }

    /// <summary>
    /// Takes a pull's worth of records, replacing any it already holds for the
    /// same session, and raises <see cref="Changed"/>. Replacing, because a session
    /// that moves is pushed again as a later record (local ADR 0087 §6).
    /// Keyed on the machine id, the agent and the session id together.
    /// </summary>
    /// <remarks>Term: .devbook/domain/sessions/domain.session-log.md#session-identity</remarks>
    void Save(IReadOnlyList<SessionRecordEntry> entries);

    /// <summary>Where the records are kept, for a settings screen to show.</summary>
    string StorePath { get; }

    /// <summary>Raised after <see cref="Save"/>, so a surface holding a rendered
    /// list can redraw when a cycle brings something new. It arrives on whatever
    /// thread ran the cycle, which is a thread-pool thread: a renderer subscribing
    /// to it has to marshal.</summary>
    event Action? Changed;
}

/// <summary>How much of another environment's history this device keeps.</summary>
public static class ReplicatedSessionLimits
{
    /// <summary>
    /// The most recent this many sessions per environment per agent:
    /// <see cref="AgentSessionLimits.PerAgent"/> applied one level down, so a chatty
    /// machine cannot crowd out a quiet one. It also bounds the file written on every pull.
    /// </summary>
    /// <remarks>Term: .devbook/domain/sessions/domain.md#session-limit</remarks>
    public const int PerEnvironmentPerAgent = AgentSessionLimits.PerAgent;

    /// <summary>
    /// How far back a record is kept whatever the count: every session active
    /// inside this much of now stays, even when more than
    /// <see cref="PerEnvironmentPerAgent"/> of them fall inside it.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-a-reading-since-a-horizon-is-never-capped-by-the-session-limit</remarks>
    public static readonly TimeSpan History = AgentSessionLimits.History;
}
