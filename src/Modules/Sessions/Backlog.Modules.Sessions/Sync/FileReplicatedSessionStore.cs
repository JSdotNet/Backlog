using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using System.Text.Json;

using Backlog.Modules.Sync.Contracts.DataTransferObjects;

namespace Backlog.Modules.Sessions.Sync;

/// <summary>
/// The records pulled from the owner's feed, this machine's own among them, as one
/// plaintext JSON file beside the session sync state; nothing in it is a secret
/// (local ADR 0087 §6).
/// <para>
/// Rewritten whole on every save, since it is a set keyed on machine, agent and session.
/// A file that cannot be read reads as empty; reading the feed again recovers it.
/// </para>
/// </summary>
public sealed class FileReplicatedSessionStore : IReplicatedSessionStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    /// <summary>Guards the read-modify-write in <see cref="Save"/>. One pull
    /// applies its pages in order on one thread, but a settings screen asking for
    /// a fresh cycle while the timer is mid-page is two — and a lost merge here
    /// would drop records the cursor has already passed.</summary>
    private readonly Lock _gate = new();

    private readonly string _path;
    private readonly TimeProvider _time;

    /// <summary>The clock is what the retention is measured against: a record is
    /// kept while its activity is inside <see cref="ReplicatedSessionLimits.History"/>
    /// of now, and a store with no notion of now could only keep by count.</summary>
    public FileReplicatedSessionStore(string path, TimeProvider time)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(time);

        _path = path;
        _time = time;

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        Current = Read();
    }

    public event Action? Changed;

    public ReplicatedSessions Current { get; private set; }

    public string StorePath => _path;

    public void Save(IReadOnlyList<SessionRecordEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        if (entries.Count == 0) return;

        lock (_gate)
        {
            var merged = Merge(Current, entries, _time.GetUtcNow());

            // Written before adopted, for the reason the two stores beside this
            // one use that order: a write that fails throws and leaves Current as
            // it was, so the process does not go on serving a list the next
            // launch will not find.
            Write(JsonSerializer.Serialize(merged, JsonOptions));

            Current = merged;
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// Written to a sibling and moved over the original, the way
    /// <c>DeviceIdentityStore</c> and <c>AgentSessionRecordStore</c> write, so the file
    /// is replaced whole or not at all. Writing in place truncates first, and a write
    /// cut short there leaves a file <see cref="Read"/> opens as empty — every record
    /// the cursor has already passed, gone. One fixed sibling name is enough: every
    /// write holds <see cref="_gate"/>, and a sibling a dead run left behind is
    /// overwritten. A failure still throws, after the sibling is cleared away.
    /// </summary>
    private void Write(string json)
    {
        var temporary = _path + ".tmp";

        try
        {
            File.WriteAllText(temporary, json);
            File.Move(temporary, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Discard(temporary);

            throw;
        }
    }

    private static void Discard(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Overwritten by the next save, which is the only thing that reads it.
        }
    }

    /// <summary>
    /// The held set with a page folded into it: newer readings replace older ones
    /// for the same session, and each environment's each agent is cut back to what
    /// <see cref="ReplicatedSessionLimits"/> retains — the newest
    /// <see cref="ReplicatedSessionLimits.PerEnvironmentPerAgent"/>, and everything
    /// active inside <see cref="ReplicatedSessionLimits.History"/> of <paramref name="now"/>.
    /// Newer is by <see cref="SessionRecordEntry.ServerTimestamp"/>, not
    /// <see cref="SessionRecord.LastActivityAt"/>: the store's stamp is the one clock both
    /// devices agree on.
    /// </summary>
    internal static ReplicatedSessions Merge(
        ReplicatedSessions current,
        IReadOnlyList<SessionRecordEntry> arriving,
        DateTimeOffset now)
    {
        var byIdentity = new Dictionary<(Guid Machine, string Agent, string Session), SessionRecordEntry>();

        foreach (var entry in current.Entries.Concat(arriving))
        {
            var key = Identity(entry);

            if (!byIdentity.TryGetValue(key, out var held) || entry.ServerTimestamp >= held.ServerTimestamp)
            {
                byIdentity[key] = entry;
            }
        }

        var kept = new List<SessionRecordEntry>();
        var dropped = 0;
        var horizon = now - ReplicatedSessionLimits.History;

        foreach (var group in byIdentity.Values.GroupBy(entry => (entry.MachineId, entry.Record.AgentKind)))
        {
            var ordered = group
                .OrderByDescending(entry => entry.Record.LastActivityAt)
                .ToList();

            // Ordered newest first, so everything inside the history is a prefix of
            // the list and the cap only ever cuts into what lies beyond it. The
            // retained set is therefore the longer of the two: the newest N, or the
            // history when more than N sessions fall inside it — which is the case a
            // count over the window must not be answered short for.
            var retained = Math.Max(
                ReplicatedSessionLimits.PerEnvironmentPerAgent,
                ordered.Count(entry => entry.Record.LastActivityAt >= horizon));

            kept.AddRange(ordered.Take(retained));
            dropped += Math.Max(0, ordered.Count - retained);
        }

        return new ReplicatedSessions(
            [.. kept.OrderByDescending(entry => entry.Record.LastActivityAt)],
            // Carried forward and added to rather than recomputed. What the cap
            // discarded on an earlier run is gone from this file, so the only
            // record of it having existed is this number.
            current.Dropped + dropped);
    }

    /// <summary>The three-part identity a session record has.
    /// <c>.devbook/domain/sessions/domain.session-log.md#session-identity</c> puts it at the agent plus
    /// the id that agent issued, because two agents may issue the same string; the
    /// machine leads it because two environments may too.</summary>
    private static (Guid, string, string) Identity(SessionRecordEntry entry) =>
        (entry.MachineId, entry.Record.AgentKind, entry.Record.SessionId);

    private ReplicatedSessions Read()
    {
        try
        {
            if (!File.Exists(_path)) return ReplicatedSessions.Empty;

            return JsonSerializer.Deserialize<ReplicatedSessions>(File.ReadAllText(_path), JsonOptions)
                ?? ReplicatedSessions.Empty;
        }
        catch (Exception ex) when (ex is IOException
            or UnauthorizedAccessException
            or JsonException
            or ArgumentException)
        {
            return ReplicatedSessions.Empty;
        }
    }
}
