using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Factory.Abstractions;
using Backlog.SharedKernel.Mcp;

namespace Backlog.Modules.Factory.Adapters.Mcp;

/// <summary>
/// The Factory's MCP tool group (local ADR 0094 §23 and §25): five of the six
/// <c>delivery.sequencer@1</c> operations, behind the <c>factory</c> flag and under the
/// <c>factory:sequence</c> scope only the Backlog delivery grant holds. The sixth,
/// <c>start_run</c>, stays the delivery surface's tool under <c>runs:write</c>, with its optional
/// <c>configuration</c> and <c>entryId</c>.
/// </summary>
public static class FactoryMcpTools
{
    /// <summary>What a sequencer write names as its notice: none is raised. The sequencer's own
    /// place in a run is read by no page; the run itself shows in the Sessions pane, whose list is
    /// read on request, and in the Factory map's figures, read when the map opens its
    /// repository.</summary>
    public const string SequencedRunNotice =
        "None raised: a sequenced run shows in the Sessions pane (its list is read on request) and in the Factory map's figures (read when the map opens its repository)";

    /// <summary>The sequencer tools, behind <c>factory</c>. Their arguments are read against the
    /// tool's own schema before the SDK binds them, as the surface's are: a flow loses its place
    /// when a call fails to bind.</summary>
    public static McpToolGroup Sequencer { get; } = new(
        FactoryFeatures.Factory,
        typeof(SequencerTools),
        SequencerTools.All)
    {
        PreparesArguments = true,
    };

    /// <summary>The Factory's groups, scopes and notices.</summary>
    public static McpToolSet Tools { get; } = new(
        [Sequencer],
        SequencerTools.All.ToDictionary(tool => tool, _ => McpScopes.FactorySequence, StringComparer.OrdinalIgnoreCase),
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [SequencerTools.CompleteStep] = SequencedRunNotice,
            [SequencerTools.WaitGate] = SequencedRunNotice,
            [SequencerTools.DecideGate] = SequencedRunNotice,
        });
}
