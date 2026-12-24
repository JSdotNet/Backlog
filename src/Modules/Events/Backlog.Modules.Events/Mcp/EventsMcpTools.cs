using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Events.Contracts;
using Backlog.SharedKernel.Mcp;

namespace Backlog.Modules.Events.Mcp;

/// <summary>
/// Events' MCP tool group, with its scope and notice. Events' inbound surface, shipped from
/// its adapters (local ADR 0085 §8); the channel composes it into the catalog.
/// </summary>
public static class EventsMcpTools
{
    /// <summary>The notice an event write raises.</summary>
    public const string EventsPaneChanged =
        "EventsDesktopState.Changed, held on IKnowledgeEventChangeNotice: the Events pane, in the main window and popped out";

    /// <summary>
    /// <c>add_knowledge_event</c>, behind <c>events</c> — the one key Events owns, which
    /// withdraws the whole area (local ADR 0101 §6). Off, the tool is absent from
    /// <c>tools/list</c> and a call to it is an unknown tool, as ADR 0093 §7 has every group;
    /// there is no refusal of its own.
    /// </summary>
    public static McpToolGroup Events { get; } = new(
        EventsFeatures.Events,
        typeof(AddKnowledgeEventForAgent.Tool),
        [AddKnowledgeEventForAgent.Tool.Name]);

    /// <summary>Events' group, scope and notice.</summary>
    public static McpToolSet Tools { get; } = new(
        [Events],
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [AddKnowledgeEventForAgent.Tool.Name] = McpScopes.WorkWrite,
        },
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [AddKnowledgeEventForAgent.Tool.Name] = EventsPaneChanged,
        });
}
