using System.Text.Json.Nodes;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Factory.Contracts;
using Backlog.SharedKernel.Handlers;
using Backlog.SharedKernel.Mcp;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Factory.Mcp;

/// <summary>
/// The Factory's MCP tool group (local ADR 0094 §23 and §25): five of the six
/// <c>delivery.sequencer@1</c> operations, behind the <c>factory</c> flag and under the
/// <c>factory:sequence</c> scope only the Backlog delivery grant holds, each its use case's
/// <c>Tool</c>. The sixth, <c>start_run</c>, stays the delivery surface's tool under
/// <c>runs:write</c>, with its optional <c>configuration</c> and <c>entryId</c>.
/// </summary>
public static class FactoryMcpTools
{
    /// <summary>What a sequencer write names as its notice: none is raised. The sequencer's own
    /// place in a run is read by no page; the run itself shows in the Sessions pane, whose list is
    /// read on request, and in the Factory map's figures, read when the map opens its
    /// repository.</summary>
    public const string SequencedRunNotice =
        "None raised: a sequenced run shows in the Sessions pane (its list is read on request) and in the Factory map's figures (read when the map opens its repository)";

    /// <summary>The names, as the catalog lists them: the five operations, and the gates held for
    /// a project manager (local ADR 0094 §17).</summary>
    internal static IReadOnlyList<string> All { get; } =
        [GetConfiguration.Tool.Name, NextStep.Tool.Name, CompleteStep.Tool.Name, WaitGate.Tool.Name, DecideGate.Tool.Name, ListHeldGates.Tool.Name];

    /// <summary>The sequencer tools, behind <c>factory</c>, one group per tool. Their arguments are
    /// read against the tool's own schema before the SDK binds them, as the surface's are: a flow
    /// loses its place when a call fails to bind.</summary>
    public static IReadOnlyList<McpToolGroup> Sequencer { get; } =
    [
        Group(typeof(GetConfiguration.Tool), GetConfiguration.Tool.Name),
        Group(typeof(NextStep.Tool), NextStep.Tool.Name),
        Group(typeof(CompleteStep.Tool), CompleteStep.Tool.Name),
        Group(typeof(WaitGate.Tool), WaitGate.Tool.Name),
        Group(typeof(DecideGate.Tool), DecideGate.Tool.Name),
        Group(typeof(ListHeldGates.Tool), ListHeldGates.Tool.Name),
    ];

    /// <summary>Each tool's handler, under the interface its <c>Tool</c> takes, inside the
    /// module's <c>AddHandlers</c> so a call runs through the pipeline (local ADR 0085 §12).</summary>
    internal static void AddToolHandlers(IServiceCollection handlers)
    {
        handlers.AddTransient<IQueryHandler<GetConfiguration.Query, JsonObject>, GetConfiguration.Handler>();
        handlers.AddTransient<IQueryHandler<NextStep.Query, JsonObject>, NextStep.Handler>();
        handlers.AddTransient<ICommandHandler<CompleteStep.Command, JsonObject>, CompleteStep.Handler>();
        handlers.AddTransient<ICommandHandler<WaitGate.Command, JsonObject>, WaitGate.Handler>();
        handlers.AddTransient<ICommandHandler<DecideGate.Command, JsonObject>, DecideGate.Handler>();
        handlers.AddTransient<IQueryHandler<ListHeldGates.Query, JsonObject>, ListHeldGates.Handler>();
    }

    /// <summary>The Factory's groups, scopes and notices.</summary>
    public static McpToolSet Tools { get; } = new(
        Sequencer,
        All.ToDictionary(tool => tool, _ => McpScopes.FactorySequence, StringComparer.OrdinalIgnoreCase),
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [CompleteStep.Tool.Name] = SequencedRunNotice,
            [WaitGate.Tool.Name] = SequencedRunNotice,
            [DecideGate.Tool.Name] = SequencedRunNotice,
        });

    private static McpToolGroup Group(Type tool, string name) =>
        new(FactoryFeatures.Factory, tool, [name]) { PreparesArguments = true };
}
