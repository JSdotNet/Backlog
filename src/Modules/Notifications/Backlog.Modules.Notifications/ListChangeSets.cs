using System.ComponentModel;
using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Notifications.Mcp;
using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Handlers;
using ModelContextProtocol.Server;

namespace Backlog.Modules.Notifications;

/// <summary><c>list_change_sets</c>: an agent reads the change journal (local ADR 0086 §10).</summary>
public static class ListChangeSets
{
    /// <summary>The tool's arguments as a model sent them, read in <see cref="Handler"/>.</summary>
    public sealed record Query(
        string? SessionId = null,
        string? Caller = null,
        DateTimeOffset? Since = null,
        DateTimeOffset? Until = null,
        int? Limit = null);

    /// <summary>Reads the change journal, newest first, narrowed as asked.</summary>
    public sealed class Handler(IChangeJournal? journal = null) : IQueryHandler<Query, ChangeSetListPayload>
    {
        public async Task<ChangeSetListPayload> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);
            var (sessionId, caller, since, until, limit) = query;


            var read = ChangeTools.Journal(journal);

            if (since is { } from && until is { } to && to <= from)
                throw McpFailure.From(Error.Validation("change_sets.window_invalid", "until must come after since."));

            if (limit is < 1)
                throw McpFailure.From(Error.Validation("change_sets.limit_invalid", $"limit is 1 to {ChangeTools.MaxLimit}."));

            var entries = await read.QueryAsync(
                new ChangeSetQuery(sessionId, caller, since, until, Math.Min(limit ?? 50, ChangeTools.MaxLimit)),
                cancellationToken).ConfigureAwait(false);

            return new ChangeSetListPayload([.. entries.Select(ChangeSetPayload.From)]);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Query"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, ChangeSetListPayload> handler)
    {
        public const string Name = ChangeTools.ListChangeSets;

        [McpServerTool(Name = Name, Title = "List the change sets", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description(
            "The change sets of Backlog's change journal, newest first: the writes one agent session, one gesture of the "
            + "person, one sync page or one background pass made together. Each has its id, label, actor (person, agent, "
            + "sync, system or unknown), the MCP caller, the session id, when it started, how many documents it changed, "
            + "and whether it was restored. Narrow by sessionId, caller, or a since/until window. Read-only; "
            + "propose_restore takes an id from here.")]
        public Task<ChangeSetListPayload> ListChangeSetsAsync(
            [Description("Only the change sets made in this Claude session, e.g. your own session id. Optional.")]
            string? sessionId = null,
            [Description("Only the change sets this MCP caller made, as the list names it - a grant as \"name (id)\", or unauthenticated. Optional.")]
            string? caller = null,
            [Description("Only the change sets started at or after this instant, ISO 8601, e.g. 2026-11-25T09:00:00Z. Optional.")]
            DateTimeOffset? since = null,
            [Description("Only the change sets started before this instant, ISO 8601. Optional.")]
            DateTimeOffset? until = null,
            [Description("The most change sets to answer, 1 to 200. Defaults to 50.")]
            int? limit = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(sessionId, caller, since, until, limit), cancellationToken);
    }
}
