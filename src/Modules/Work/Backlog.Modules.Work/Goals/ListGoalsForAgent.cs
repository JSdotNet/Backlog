using System.ComponentModel;

using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Mcp;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Goals;

/// <summary>
/// <c>list_goals</c>: an agent reads every goal with its progress and its forecast as the Goals
/// view draws it (.devbook/domain/work/features.goals.md#setting-a-goal). The goals are read once
/// through the read port, counted by <see cref="GoalSummaries"/> and forecast by
/// <see cref="StandUpReader"/> over the person's own iteration length, so the session reports the
/// figures the person sees.
/// </summary>
public static class ListGoalsForAgent
{
    public sealed record Query;

    /// <summary>Every goal, as <c>list_goals</c> answers.</summary>
    public sealed record Response(IReadOnlyList<GoalPayload> Goals);

    public sealed class Handler(IGoalReads goals, IImpedimentReads impediments, GoalSummaries summaries, StandUpReader standUp)
        : IQueryHandler<Query, Response>
    {
        public async Task<Response> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            var all = await goals.ListAsync(cancellationToken).ConfigureAwait(false);
            var listed = await summaries.CountAsync(all, window: null, cancellationToken).ConfigureAwait(false);

            var forecasts = await ForecastsAsync(all, cancellationToken).ConfigureAwait(false);

            return new Response([.. listed.Select(summary =>
                GoalPayload.From(summary.Goal, summary.Progress, forecasts.GetValueOrDefault(summary.Goal.Id)))]);
        }

        /// <summary>Each goal's forecast from the reading the Goals view draws — the stand-up over
        /// the person's own iteration length — by goal id. A reading that fails leaves every
        /// forecast out rather than the goals, as the tool's description promises.</summary>
        private async Task<IReadOnlyDictionary<Guid, GoalForecastPayload>> ForecastsAsync(IReadOnlyList<GoalDto> all, CancellationToken cancellationToken)
        {
            StandUpDto reading;
            try
            {
                reading = await standUp.ReadAsync(all, await impediments.ListAsync(cancellationToken).ConfigureAwait(false), cancellationToken: cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
            {
                return new Dictionary<Guid, GoalForecastPayload>();
            }

            var forecasts = new Dictionary<Guid, GoalForecastPayload>();
            foreach (var goal in reading.Goals) forecasts.TryAdd(goal.Id, GoalForecastPayload.From(goal));

            return forecasts;
        }
    }

    /// <summary>The MCP tool: asks the <see cref="Query"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, Response> handler)
    {
        public const string Name = "list_goals";

        // Open world: each goal's progress reads the state of the pull requests it counts from
        // GitHub (IGoalPullRequestReader), so this read can reach the network.
        [McpServerTool(Name = Name, Title = "List the goals", ReadOnly = true, Idempotent = true, OpenWorld = true)]
        [Description(
            "Every goal, in the order they were set: its id, title, outcome and due date, the plans, tasks and pull "
            + "requests attached to it, its progress as done/total with how many open items are doing, blocked "
            + "and to do, and its forecast as the Goals view draws it: standing (on-track or at-risk), the day it is "
            + "expected to land (null when no done rate says), the day it is due on and whether that is the iteration's "
            + "end. forecast is null when the iteration reading could not be made. Read-only.")]
        public Task<Response> ListAsync(CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(), cancellationToken);
    }
}
