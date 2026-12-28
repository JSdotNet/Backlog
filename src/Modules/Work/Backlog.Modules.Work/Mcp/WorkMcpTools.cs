using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Contracts;
using Backlog.SharedKernel.Mcp;
using Backlog.Modules.Work.Plans;
using Backlog.Modules.Work.Tasks;

namespace Backlog.Modules.Work.Mcp;

/// <summary>
/// Work's MCP tool groups — the backlog, the tracker operations and the planned work — with the
/// scope each tool requires and the notice each write raises. Every backlog write goes through
/// the entry text grammar of SaveTaskFromText rather than setting a field.
/// </summary>
/// <remarks>Decision: local ADR 0085 §8
/// Rule: .devbook/domain/work/requirements.task.md#requirement-no-agent-tool-deletes-a-backlog-entry</remarks>
public static class WorkMcpTools
{
    /// <summary>The notice every backlog write raises.</summary>
    public const string TaskChanges =
        "ITaskChangeNotice and IRoadmapWorkChanges, raised by the Work module once a task write commits: the Tasks pane, the Roadmap band, the Goals view, and their pop-outs";

    /// <summary>The backlog and import-plan tools. Always listed: the backlog is not
    /// switchable. One group per use case, because a group is a tool class and each
    /// tool sits in its use case's file (local ADR 0085 §6).</summary>
    public static IReadOnlyList<McpToolGroup> Work { get; } =
    [
        Group(typeof(ListEntries.Tool), ListEntries.Tool.Name),
        Group(typeof(GetPlanItems.Tool), GetPlanItems.Tool.Name),
    ];

    /// <summary>
    /// The tracker operations — find, read, transition, mark blocked or unblock, comment, link,
    /// create, import a plan, and set or list an entry's Devbook references — always listed, as <see cref="Work"/> is.
    /// </summary>
    public static IReadOnlyList<McpToolGroup> Tracker { get; } =
    [
        Group(typeof(FindItem.Tool), FindItem.Tool.Name),
        Group(typeof(ReadItem.Tool), ReadItem.Tool.Name),
        Group(typeof(TransitionItem.Tool), TransitionItem.Tool.Name),
        Group(typeof(SetItemBlocked.Tool), SetItemBlocked.Tool.Name),
        Group(typeof(CommentOnItem.Tool), CommentOnItem.Tool.Name),
        Group(typeof(LinkChange.Tool), LinkChange.Tool.Name),
        Group(typeof(LinkSession.Tool), LinkSession.Tool.Name),
        Group(typeof(CreateItem.Tool), CreateItem.Tool.Name),
        Group(typeof(ImportPlanForAgent.Tool), ImportPlanForAgent.Tool.Name),
        Group(typeof(SetItemDevbookReferences.Tool), SetItemDevbookReferences.Tool.Name),
        Group(typeof(ListItemDevbookReferences.Tool), ListItemDevbookReferences.Tool.Name),
    ];

    /// <summary>The names of the <see cref="Tracker"/> tools, in its order.</summary>
    public static IReadOnlyList<string> TrackerToolNames { get; } = [.. Tracker.SelectMany(group => group.ToolNames)];

    /// <summary>The planned-work tool, and <c>get_roadmap</c>, the name it had before Tasks and
    /// Roadmap Planning merged into Work (local ADR 0085 §4), kept as its alias. Always
    /// listed: the roadmap is not switchable. One group per use case, as <see cref="Work"/>'s.</summary>
    public static IReadOnlyList<McpToolGroup> Roadmap { get; } =
    [
        Group(typeof(GetPlannedWork.Tool), GetPlannedWork.Tool.Name),
        Group(typeof(GetRoadmap.Tool), GetRoadmap.Tool.Name),
    ];

    /// <summary>
    /// <c>start_session</c>, an entry's Start session action for the herdr mods (local ADR 0093
    /// §11), behind <c>session-requests</c> — the key that gates the action in the Tasks pane,
    /// named from Sessions' published surface, which these adapters see. Its scope is
    /// <c>herdr:mods</c>, its own.
    /// </summary>
    public static McpToolGroup EntrySessions { get; } = new(
        SessionFeatures.SessionRequests,
        typeof(StartEntrySession.Tool),
        [StartEntrySession.Tool.Name]);

    /// <summary>Work's groups, scopes and notices.</summary>
    public static McpToolSet Tools { get; } = new(
        [.. Work, .. Tracker, .. Roadmap, EntrySessions],
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [FindItem.Tool.Name] = McpScopes.WorkRead,
            [ReadItem.Tool.Name] = McpScopes.WorkRead,
            [ListItemDevbookReferences.Tool.Name] = McpScopes.WorkRead,
            [ListEntries.Tool.Name] = McpScopes.WorkRead,
            [GetPlanItems.Tool.Name] = McpScopes.WorkRead,
            [GetPlannedWork.Tool.Name] = McpScopes.WorkRead,
            [GetRoadmap.Tool.Name] = McpScopes.WorkRead,

            [CreateItem.Tool.Name] = McpScopes.WorkWrite,
            // Not work:admin, though it is a bulk change (local ADR 0093 §11).
            [ImportPlanForAgent.Tool.Name] = McpScopes.WorkWrite,
            [CommentOnItem.Tool.Name] = McpScopes.WorkWrite,
            [TransitionItem.Tool.Name] = McpScopes.WorkWrite,
            [SetItemBlocked.Tool.Name] = McpScopes.WorkWrite,
            [SetItemDevbookReferences.Tool.Name] = McpScopes.WorkWrite,

            // Linking a pull request or a session rides with the run tools: it is what a
            // delivery flow records as it runs.
            [LinkChange.Tool.Name] = McpScopes.RunsWrite,
            [LinkSession.Tool.Name] = McpScopes.RunsWrite,

            [StartEntrySession.Tool.Name] = McpScopes.HerdrMods,
        },
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [TransitionItem.Tool.Name] = TaskChanges,
            [SetItemBlocked.Tool.Name] = TaskChanges,
            [CommentOnItem.Tool.Name] = TaskChanges,
            [LinkChange.Tool.Name] = TaskChanges,
            [LinkSession.Tool.Name] = TaskChanges,
            [CreateItem.Tool.Name] = TaskChanges,
            [ImportPlanForAgent.Tool.Name] = TaskChanges,
            [SetItemDevbookReferences.Tool.Name] = TaskChanges,
            [StartEntrySession.Tool.Name] = SessionRequests.PolledNotice,
        });

    private static McpToolGroup Group(Type tool, string name) => new(FeatureKey: null, tool, [name]);
}
