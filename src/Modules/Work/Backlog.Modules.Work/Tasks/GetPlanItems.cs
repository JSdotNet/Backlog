using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Tasks;

/// <summary>
/// <c>get_plan_items</c>: the entries of one import plan, in rank order, whichever repository
/// they are filed against: the ones the import produced and the ones filed under its tag since.
/// </summary>
public static class GetPlanItems
{
    /// <param name="PlanId">The plan tag exactly as the entries carry it, sigil included.</param>
    public sealed record Query(string PlanId);

    /// <summary>The entries of one import plan — imported or filed under its tag since — in rank order.</summary>
    public sealed record Response(string PlanId, int Count, IReadOnlyList<EntryPayload> Entries);

    /// <param name="list">The backlog in rank order.</param>
    public sealed class Handler(IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>> list) : IQueryHandler<Query, Response>
    {
        public async Task<Response> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            var planId = query.PlanId;

            if (string.IsNullOrWhiteSpace(planId))
            {
                throw McpFailure.From(Error.Validation(
                    "plan.required",
                    "A plan id is required — the plan tag the entries carry, sigil and all."));
            }

            var all = await list.Handle(new ListTasks.Query(), cancellationToken).ConfigureAwait(false);

            // Ordinal, and the caller's value used exactly as it arrived. The stored
            // value carries the plan tag's `+` sigil (ImportPlan.Command.SharedTag),
            // so a tool that stripped or added one would answer for a plan nobody
            // named — and a case-insensitive match would merge two tags the grammar
            // keeps apart.
            //
            // An entry with no plan id belongs to the plan whose tag it carries: only
            // an import sets the id, so a follow-up filed under the tag by create_item
            // or typed in the pane has none and is the plan's all the same. Read here
            // rather than written there, so the entries filed before this need no
            // backfill. An entry an import filed under another plan stays that plan's.
            var filtered = all
                .Where(entry => entry.ImportPlanId is { } owner
                    ? string.Equals(owner, planId, StringComparison.Ordinal)
                    : entry.Tags.Contains(planId, StringComparer.Ordinal))
                .OrderBy(entry => entry.Order)
                .Select(Projections.Entry)
                .ToList();

            return new Response(planId, filtered.Count, filtered);
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Query"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, Response> handler)
    {
        public const string Name = "get_plan_items";

        [McpServerTool(Name = Name, Title = "Get the items of an import plan", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description("The backlog entries of one import plan, in rank order, whichever repository they are filed against: the ones the import produced and the ones filed under the plan tag since. Read-only.")]
        public Task<Response> GetPlanItemsAsync(
            [Description("The plan tag exactly as the entries carry it, sigil included, e.g. +backlog-mcp-server.")]
            string planId,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(planId), cancellationToken);
    }
}
