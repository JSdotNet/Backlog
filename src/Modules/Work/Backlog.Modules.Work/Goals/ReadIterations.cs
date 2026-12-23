using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Goals.Mcp;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Goals;

/// <summary>
/// <c>read_iterations</c>: the iteration reading the goals view and the stand-up draw from
/// (<c>.devbook/domain/work/domain.impediment.md#stand-up-reading</c>), read by
/// <see cref="StandUpReader"/>, so a session reports the figures the person sees. It moves
/// nothing: Ready to resolve is a reading, and a person resolves (local ADR 0097, 2026-10-29
/// amendment).
/// </summary>
public static class ReadIterations
{
    /// <param name="Length">The length token a call names, or null for the person's own.</param>
    public sealed record Query(string? Length = null);

    /// <summary>Reads at the host's today; a length that is not a token is refused as
    /// <c>work.iteration_length_unknown</c>, an <see cref="ModelContextProtocol.McpException"/>.</summary>
    public sealed class Handler(IGoalReads goals, IImpedimentReads impediments, StandUpReader standUp)
        : IQueryHandler<Query, IterationsPayload>
    {
        public async Task<IterationsPayload> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            IterationLength? length = null;
            if (!string.IsNullOrWhiteSpace(query.Length))
            {
                if (!GoalWire.Lengths.TryGetValue(query.Length.Trim(), out var named))
                {
                    throw McpFailure.From(JSdotNet.Results.Error.Validation(
                        "work.iteration_length_unknown",
                        $"'{query.Length}' is not an iteration length. Use day, week, two-weeks or month, or leave it out for the person's own."));
                }

                length = named;
            }

            var all = await goals.ListAsync(cancellationToken).ConfigureAwait(false);
            var raised = await impediments.ListAsync(cancellationToken).ConfigureAwait(false);

            return IterationsPayload.From(await standUp.ReadAsync(all, raised, today: null, length, cancellationToken).ConfigureAwait(false));
        }
    }

    /// <summary>The MCP tool: asks the <see cref="Query"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, IterationsPayload> handler)
    {
        public const string Name = "read_iterations";

        // Open world for the reason list_goals is: the reading counts pull requests by their state
        // on GitHub, for the goals, what was finished and what an impediment holds back.
        [McpServerTool(Name = Name, Title = "Read the goals and iterations", ReadOnly = true, Idempotent = true, OpenWorld = true)]
        [Description(
            "The last and next iteration windows, and every goal read over them: its standing (on-track or at-risk), "
            + "the day it is expected to land, and its progress with how many items it finished in the last window. "
            + "Then the items finished in the last window and planned for the next, grouped by goal with No goal last; "
            + "the planned effort against the capacity; how many impediments were resolved in the last window; and every "
            + "open impediment with who it is with, its days open, the goal it holds back, each item it holds back and "
            + "whether that is settled, and whether it reads ready to resolve. Read-only: ready to resolve is a reading, "
            + "and resolving is set_impediment_state. Refused for a length that is not day, week, two-weeks or month "
            + "(work.iteration_length_unknown).")]
        public Task<IterationsPayload> ReadIterationsAsync(
            [Description("Optional. The iteration length to read with: day, week, two-weeks or month. Without it, the "
                + "person's own setting applies.")]
            string? length = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(length), cancellationToken);
    }
}
