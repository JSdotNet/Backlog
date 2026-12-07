using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.SharedKernel.Mcp;

namespace Backlog.Modules.Work.Adapters.Mcp;

/// <summary>
/// Work's MCP tool groups — the backlog, the tracker operations and the planned work — with
/// the scope each tool requires and the notice each write raises. Work's inbound surface,
/// shipped from its adapters as its screens ship from its UI (local ADR 0074 §2); the channel
/// composes it into the catalog.
/// <para>
/// Nothing here registers a repository (see <c>RepositoryScope</c>), nothing deletes a
/// backlog entry, and every backlog write goes through the Tasks port's one text grammar
/// rather than setting a field.
/// </para>
/// </summary>
public static class WorkMcpTools
{
    /// <summary>The notice every backlog write raises.</summary>
    public const string TaskChanges =
        "ITaskChangeSignal, raised by the task repository on every write: the Tasks pane, the Roadmap band, the Goals view, and their pop-outs";

    /// <summary>The backlog and import-plan tools. Always listed: the backlog is not
    /// switchable.</summary>
    public static McpToolGroup Work { get; } = new(
        FeatureKey: null,
        typeof(WorkTools),
        [WorkTools.ListEntries, WorkTools.GetPlanItems]);

    /// <summary>
    /// The tracker operations — find, read, transition, mark blocked or unblock, comment,
    /// link, create, and set or list an entry's Devbook references — always listed, as
    /// <see cref="Work"/> is.
    /// <para>
    /// The split into two classes is about description rather than gating.
    /// <see cref="WorkTools"/> answers one question two ways and says so; these do different
    /// things, most of them writes. Folding them together would leave one class whose doc
    /// could not honestly describe it, and a model reads that doc to decide what it is
    /// looking at.
    /// </para>
    /// </summary>
    public static McpToolGroup Tracker { get; } = new(
        FeatureKey: null,
        typeof(TrackerTools),
        [
            TrackerTools.FindItem,
            TrackerTools.ReadItem,
            TrackerTools.Transition,
            TrackerTools.SetBlocked,
            TrackerTools.Comment,
            TrackerTools.LinkChange,
            TrackerTools.LinkSession,
            TrackerTools.CreateItem,
            TrackerTools.SetDevbookReferences,
            TrackerTools.ListDevbookReferences
        ]);

    /// <summary>The planned-work tool, and <c>get_roadmap</c>, the name it had before Tasks and
    /// Roadmap Planning merged into Work (local ADR 0073 §10), kept as its alias. Always
    /// listed: the roadmap is not switchable. Its own group because a group is a tool class,
    /// and this class holds the plan's port alone.</summary>
    public static McpToolGroup Roadmap { get; } = new(
        FeatureKey: null,
        typeof(RoadmapTools),
        [RoadmapTools.GetPlannedWork, RoadmapTools.GetRoadmap]);

    /// <summary>
    /// <c>start_session</c>, an entry's Start session action for the herdr mods (local ADR 0058
    /// §4), behind <c>session-requests</c> — the key that gates the action in the Tasks pane,
    /// named from Sessions' published surface, which these adapters see. Its scope is
    /// <c>herdr:mods</c>, its own.
    /// </summary>
    public static McpToolGroup EntrySessions { get; } = new(
        SessionFeatures.SessionRequests,
        typeof(EntrySessionTools),
        [EntrySessionTools.StartSession]);

    /// <summary>Work's groups, scopes and notices.</summary>
    public static McpToolSet Tools { get; } = new(
        [Work, Tracker, Roadmap, EntrySessions],
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [TrackerTools.FindItem] = McpScopes.WorkRead,
            [TrackerTools.ReadItem] = McpScopes.WorkRead,
            [TrackerTools.ListDevbookReferences] = McpScopes.WorkRead,
            [WorkTools.ListEntries] = McpScopes.WorkRead,
            [WorkTools.GetPlanItems] = McpScopes.WorkRead,
            [RoadmapTools.GetPlannedWork] = McpScopes.WorkRead,
            [RoadmapTools.GetRoadmap] = McpScopes.WorkRead,

            [TrackerTools.CreateItem] = McpScopes.WorkWrite,
            [TrackerTools.Comment] = McpScopes.WorkWrite,
            [TrackerTools.Transition] = McpScopes.WorkWrite,
            [TrackerTools.SetBlocked] = McpScopes.WorkWrite,
            [TrackerTools.SetDevbookReferences] = McpScopes.WorkWrite,

            // Linking a pull request or a session rides with the run tools: it is what a
            // delivery flow records as it runs.
            [TrackerTools.LinkChange] = McpScopes.RunsWrite,
            [TrackerTools.LinkSession] = McpScopes.RunsWrite,

            [EntrySessionTools.StartSession] = McpScopes.HerdrMods,
        },
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [TrackerTools.Transition] = TaskChanges,
            [TrackerTools.SetBlocked] = TaskChanges,
            [TrackerTools.Comment] = TaskChanges,
            [TrackerTools.LinkChange] = TaskChanges,
            [TrackerTools.LinkSession] = TaskChanges,
            [TrackerTools.CreateItem] = TaskChanges,
            [TrackerTools.SetDevbookReferences] = TaskChanges,
            [EntrySessionTools.StartSession] = SessionRequests.PolledNotice,
        });
}
