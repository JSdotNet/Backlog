using Backlog.Modules.Devbook.Contracts.Database;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Plans;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.FileSystem;

/// <summary>
/// Answers Work's <see cref="IRoadmapItemRollup"/> from the backlog (the <c>ListTasks</c> handler)
/// and the devbook chapters (the devbook database, else <c>_meta/graph.json</c>);
/// <see cref="RoadmapItemRollupBuilder"/> owns the arithmetic (local ADR 0085 §8). Linked
/// sessions are read only to date an entry with no <c>started:</c> or <c>completed:</c>;
/// the Brain (local ADR 0092 §13) once per gathering, a host with none leaving
/// <c>#brain:</c> refs unresolved.
/// </summary>
public sealed class RoadmapItemRollupService : IRoadmapItemRollup
{
    private readonly Func<IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>> _entries;
    private readonly Func<string> _rootDirectory;
    private readonly IAgentSessionSource? _sessions;
    private readonly TimeProvider _time;
    private readonly IRoadmapBrainNotes? _brainNotes;

    /// <param name="entries">The backlog port, read for entries linked or tagged.</param>
    /// <param name="rootDirectory">Where the storage root is right now — read per
    /// call rather than pinned, so pointing the app at another folder takes effect
    /// without a restart, the same as the plan repository.</param>
    /// <param name="sessions">Where the sessions linked to an entry are read from, or
    /// null in a host that has none — entries are then dated by Tasks alone.</param>
    /// <param name="time">The clock the session horizon is measured from.</param>
    /// <param name="brainNotes">This device's Brain notes, or null in a host that has
    /// no Brain.</param>
    public RoadmapItemRollupService(
        IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>> entries,
        Func<string> rootDirectory,
        IAgentSessionSource? sessions = null,
        TimeProvider? time = null,
        IRoadmapBrainNotes? brainNotes = null)
        : this(Pinned(entries), rootDirectory, sessions, time, brainNotes)
    {
    }

    /// <param name="entries">The backlog port, resolved per call: the backlog's plan
    /// import reaches the roadmap importer, which gathers through this, so a host that
    /// took the backlog in the constructor would build a loop its scope cannot finish.</param>
    /// <param name="rootDirectory">Where the storage root is right now.</param>
    /// <param name="sessions">Where the sessions linked to an entry are read from, or
    /// null in a host that has none.</param>
    /// <param name="time">The clock the session horizon is measured from.</param>
    /// <param name="brainNotes">This device's Brain notes, or null in a host that has
    /// no Brain.</param>
    public RoadmapItemRollupService(
        Func<IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>> entries,
        Func<string> rootDirectory,
        IAgentSessionSource? sessions = null,
        TimeProvider? time = null,
        IRoadmapBrainNotes? brainNotes = null)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(rootDirectory);
        _entries = entries;
        _rootDirectory = rootDirectory;
        _sessions = sessions;
        _time = time ?? TimeProvider.System;
        _brainNotes = brainNotes;
    }

    private static Func<IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>> Pinned(IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return () => entries;
    }

    public async Task<RoadmapItemRollupDto> GatherAsync(RoadmapItemDto item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        var backlog = await _entries().Handle(new ListTasks.Query(), cancellationToken).ConfigureAwait(false);
        var knowledge = ReadGraphNodes();
        var sessions = await ReadSessionsAsync(
            backlog.Where(entry => RoadmapItemRollupBuilder.Gathers(item, entry)),
            cancellationToken).ConfigureAwait(false);
        var brain = await ReadBrainAsync(cancellationToken).ConfigureAwait(false);

        return RoadmapItemRollupBuilder.Build(item, backlog, knowledge, sessions, brain);
    }

    /// <summary>
    /// Every item of the plan, off one read of the backlog and one of the knowledge
    /// graph — the two reads this method exists to make once instead of per item.
    /// The arithmetic and the joining still belong to
    /// <see cref="RoadmapItemRollupBuilder"/>; all this adds is that both sources are
    /// read before any item is answered.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, RoadmapItemRollupDto>> GatherPlanAsync(
        RoadmapPlanDto plan,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var backlog = await _entries().Handle(new ListTasks.Query(), cancellationToken).ConfigureAwait(false);
        var knowledge = ReadGraphNodes();
        var sessions = await ReadSessionsAsync(
            backlog.Where(entry => plan.Items.Any(item => RoadmapItemRollupBuilder.Gathers(item, entry))),
            cancellationToken).ConfigureAwait(false);
        var brain = await ReadBrainAsync(cancellationToken).ConfigureAwait(false);

        return RoadmapItemRollupBuilder.BuildPlan(plan, backlog, knowledge, sessions, brain);
    }

    /// <summary>The owner's Brain notes, or null where this host has no Brain port or
    /// the port has no Brain to read — which the builder reads as no Brain.</summary>
    private async Task<IReadOnlyList<RoadmapBrainNote>?> ReadBrainAsync(CancellationToken cancellationToken) =>
        _brainNotes is null ? null : await _brainNotes.ReadAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// The sessions linked to the <paramref name="gathered"/> entries that need one to
    /// be dated, by id — or <see langword="null"/> when none does, so a plan whose work
    /// is dated by Tasks never pays for a session read.
    /// <para>
    /// A horizon reading, not the capped newest-per-agent list, which would lose an older
    /// entry's sessions; it reaches back to the oldest entry needing a date. At the
    /// timestamps depth, since a date needs only start and last activity.
    /// </para>
    /// </summary>
    private async Task<IReadOnlyDictionary<string, RoadmapSessionActivity>?> ReadSessionsAsync(
        IEnumerable<TaskView> gathered,
        CancellationToken cancellationToken)
    {
        if (_sessions is null) return null;

        var needy = gathered.Where(RoadmapItemRollupBuilder.NeedsSessionDates).ToList();
        if (needy.Count == 0) return null;

        var wanted = new HashSet<string>(needy.SelectMany(RoadmapItemRollupBuilder.SessionIds), StringComparer.OrdinalIgnoreCase);

        var horizon = _time.GetUtcNow() - AgentSessionLimits.History;
        foreach (var entry in needy)
        {
            if (entry.CreatedAt is { } created && created < horizon) horizon = created;
        }

        var catalog = await _sessions.GetSessionsAsync(AgentSessionQuery.Since(horizon).TimestampsOnly(), cancellationToken).ConfigureAwait(false);

        var found = new Dictionary<string, RoadmapSessionActivity>(StringComparer.OrdinalIgnoreCase);
        foreach (var session in catalog.Sessions)
        {
            if (!wanted.Contains(session.Id)) continue;

            // One session can arrive twice — recorded here and replicated from another
            // machine. Merged to the widest stretch either copy saw.
            var activity = new RoadmapSessionActivity(session.StartedAt, session.LastActivityAt);
            found[session.Id] = found.TryGetValue(session.Id, out var seen) ? Widest(seen, activity) : activity;
        }

        return found;
    }

    private static RoadmapSessionActivity Widest(RoadmapSessionActivity one, RoadmapSessionActivity other) =>
        new(
            one.EarliestAt < other.EarliestAt ? one.EarliestAt : other.EarliestAt,
            one.LastActivityAt > other.LastActivityAt ? one.LastActivityAt : other.LastActivityAt);

    private IReadOnlyList<KnowledgeGraphNode> ReadGraphNodes() => ReadDatabaseNodes() ?? ReadGraphJsonNodes();

    /// <summary>
    /// The nodes out of the generated devbook database, or
    /// <see langword="null"/> when there is none to read.
    /// <para>Every node is returned, not just the ones with effort or a roadmap tag: a
    /// roadmap item also gathers chapters it references directly by
    /// <c>&lt;path&gt;#&lt;slug&gt;</c> (local ADR 0089 §1).</para>
    /// </summary>
    private IReadOnlyList<KnowledgeGraphNode>? ReadDatabaseNodes()
    {
        using var database = DevbookDatabase.TryOpen(DevbookDatabaseLocation.ForRepositoryRoot(_rootDirectory()));
        if (database is null) return null;

        var roadmap = database.Attributes(RoadmapAttribute);

        return database.Nodes()
            .Select(node => new KnowledgeGraphNode(
                node.Id,
                string.IsNullOrWhiteSpace(node.Label) ? node.Id : node.Label,
                node.Effort is { } effort && effort >= 0 ? effort : null,
                roadmap.Contains(node.Id) ? roadmap[node.Id].ToList() : []))
            .ToList();
    }

    private IReadOnlyList<KnowledgeGraphNode> ReadGraphJsonNodes()
    {
        // Beside the folders it indexes: .devbook/_meta in the devbook layout.
        var root = _rootDirectory();
        var path = Path.Combine(DevbookLayout.MetaDirectoryFor(root, DevbookLayout.UsesDevbookLayout(root)), "graph.json");
        if (!File.Exists(path)) return [];

        try
        {
            return KnowledgeGraph.Parse(File.ReadAllText(path));
        }
        catch (IOException)
        {
            // A graph the OS is holding open, or one that has just been swapped out
            // from under the read, is not a reason to fail a rollup: it is read again
            // next time the band gathers.
            return [];
        }
    }

    /// <summary>The list-valued <c>meta</c> field a chapter names its roadmap items
    /// in, as the writer files it in <c>node_attribute</c>.</summary>
    private const string RoadmapAttribute = "roadmap";
}
