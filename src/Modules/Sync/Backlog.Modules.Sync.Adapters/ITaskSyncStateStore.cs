namespace Backlog.Modules.Sync.Adapters;

/// <summary>
/// How far this device has got in each direction.
/// <para>
/// <paramref name="PushWatermark"/> is the highest <c>UpdatedAt</c> this device has had
/// accepted. Advanced to what was accepted and never to "now", which would step over a task
/// saved while a batch was in flight.
/// </para>
/// <para>
/// <paramref name="PullCursor"/> is the service's own cursor, opaque here; null means
/// "from the beginning", sent when freshly paired and after the cursor expired.
/// </para>
/// <para>
/// <paramref name="OwnerId"/> and <paramref name="DeviceId"/> say whose progress this is; the
/// exchange starts from nothing when they differ from the stored credential, and null counts
/// as differing.
/// </para>
/// </summary>
/// <remarks>Rule: .devbook/domain/sync/domain.invariants.md#invariant-a-cursor-carries-its-owner</remarks>
public sealed record TaskSyncState(
    DateTimeOffset PushWatermark,
    string? PullCursor,
    Guid? OwnerId = null,
    Guid? DeviceId = null)
{
    /// <summary>
    /// Per whole document that rides the task feed but is not a row in the task
    /// store — the roadmap plan and the planning pace (local ADR 0018) — the stamp of
    /// the copy this device last had accepted, keyed by the document's kind token.
    /// <para>
    /// Its own marks because neither document is selected by <c>ListChangedSinceAsync</c>: each
    /// is sent when its stamp is later than its mark. Null reads as nothing sent yet. Reset with
    /// the rest of the state when the identity changes.
    /// </para>
    /// </summary>
    public IReadOnlyDictionary<string, DateTimeOffset>? DocumentWatermarks { get; init; }

    /// <summary>The mark for one document's kind token, or null when this device
    /// has never had a copy of it accepted.</summary>
    public DateTimeOffset? DocumentWatermark(string kind) =>
        DocumentWatermarks is { } marks && marks.TryGetValue(kind, out var mark) ? mark : null;

    /// <summary>This state with <paramref name="kind"/>'s mark moved to
    /// <paramref name="mark"/>, every other mark kept.</summary>
    public TaskSyncState WithDocumentWatermark(string kind, DateTimeOffset mark)
    {
        var marks = DocumentWatermarks is { } held
            ? new Dictionary<string, DateTimeOffset>(held, StringComparer.Ordinal)
            : new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);

        marks[kind] = mark;

        return this with { DocumentWatermarks = marks };
    }

    /// <summary>
    /// The kind tokens this device has read the whole feed again for, once, after it
    /// learned to take them (local ADR 0032). Null means no replay yet.
    /// <para>
    /// A build that skipped a kind moved its cursor past every document of it, so the loop
    /// forgets the cursor once per token missing here; a replayed page writes nothing else.
    /// </para>
    /// </summary>
    public IReadOnlyList<string>? FeedReplays { get; init; }

    /// <summary>Whether this device has replayed the feed for <paramref name="kind"/>.</summary>
    public bool HasReplayedFeedFor(string kind) =>
        FeedReplays is { } replays && replays.Contains(kind, StringComparer.Ordinal);

    /// <summary>This state with <paramref name="kind"/>'s replay recorded, every other
    /// one kept.</summary>
    public TaskSyncState WithFeedReplay(string kind) =>
        HasReplayedFeedFor(kind) ? this : this with { FeedReplays = [.. FeedReplays ?? [], kind] };
}

/// <summary>
/// Where this device keeps its replication progress between runs.
/// <para>
/// The same shape as <see cref="IDeviceCredentialStore"/>: read once on construction, replaced
/// whole by <see cref="Save"/>, <see cref="Changed"/> for derived values, and a
/// <see cref="StorePath"/> a settings screen can show.
/// </para>
/// <para>
/// No <c>Clear</c>: forgetting the cursor is <c>Save(state with { PullCursor = null })</c>, and
/// forgetting the watermark, <c>Save(state with { PushWatermark = DateTimeOffset.MinValue })</c>,
/// re-pushes every task, which costs only bandwidth.
/// </para>
/// </summary>
/// <remarks>Rule: .devbook/domain/sync/domain.md#change-precedence</remarks>
public interface ITaskSyncStateStore
{
    /// <summary>Where this device has got to, or a state that has got nowhere —
    /// which is also what a store answers when the file it reads turns out to be
    /// unreadable. Starting over is the only recovery from a progress marker
    /// that cannot be read, and starting over is safe: pushing from the
    /// beginning re-sends documents the replica already has, and a whole-document
    /// upsert has nothing to do differently the second time.</summary>
    TaskSyncState Current { get; }

    /// <summary>Records the state, replacing what was there, and raises
    /// <see cref="Changed"/>. A store that cannot record it throws and leaves
    /// <see cref="Current"/> alone — the same contract
    /// <see cref="IDeviceCredentialStore.SaveAsync"/> keeps, and for a related
    /// reason: a watermark that moved in memory but not on disk would skip
    /// everything between the two on the next run.</summary>
    void Save(TaskSyncState state);

    /// <summary>Where the progress is kept, for a settings screen to show.</summary>
    string StorePath { get; }

    /// <summary>Raised after <see cref="Save"/>.</summary>
    event Action? Changed;
}
