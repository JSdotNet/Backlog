using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Devbook.Mcp;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Devbook;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Devbook;

/// <summary>
/// <c>list_sync_directions</c>: which way each devbook sync unit is levelled, read off Backlog's direction map and resolved nearest-wins by <see cref="DevbookSync.ResolveUnit"/>.
/// </summary>
public static class ListSyncDirections
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    public sealed record Query(string Repository, IReadOnlyList<string>? Units = null);

    /// <summary>Answers the query as the tool publishes it, or throws the failure the tool reports.</summary>
    public sealed class Handler(IDevbookSyncDirectionStore directions, IRepositoryDirectory repositories) : IQueryHandler<Query, SyncDirectionsPayload>
    {
        public Task<SyncDirectionsPayload> Handle(Query query, CancellationToken cancellationToken = default) =>
            Task.FromResult(Answer(query));

        private SyncDirectionsPayload Answer(Query query)
        {
            ArgumentNullException.ThrowIfNull(query);

            var repository = query.Repository;
            var units = query.Units;

            if (PersonalScope.Is(repository))
            {
                throw McpFailure.From(Error.Validation(
                    SyncDirectionAnswers.BrainCode,
                    $"The Brain ({PersonalScope.Value}) has no devbook sync units. Name a repository in owner/name form."));
            }

            var scope = RepositoryScope.Resolve(repositories, repository).ValueOrThrow();

            // Listed first: the first read of a repository's map is what imports the
            // directions its Markdown still states, and the units below should see them.
            var stated = directions.List(scope.Alias);

            return new SyncDirectionsPayload(
                scope.Id,
                [.. (units ?? []).Where(unit => !string.IsNullOrWhiteSpace(unit)).Select(unit => SyncDirectionAnswers.Resolve(directions, scope.Alias, unit))],
                [.. stated.Select(statement => new SyncStatementPayload(statement.Address, statement.Direction, statement.By, SyncDirectionAnswers.Utc(statement.At)))]);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the handler as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, SyncDirectionsPayload> handler)
    {
        public const string Name = "list_sync_directions";

        // Closed: the map is Backlog's own store and nothing on this path can reach
        // GitHub.
        [McpServerTool(Name = Name, Title = "List the devbook sync directions", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description(
            "Which way each devbook sync unit is levelled, from Backlog's direction map — what a pull or push sweep reads "
            + "instead of units.mjs --direction. For every unit id sent (as units.mjs --groups --json prints it, e.g. "
            + ".devbook/domain/inbox/domain.md#inbox-item or .devbook/domain/inbox#shared-types): { unit, sync, syncFrom, "
            + "syncLevel }, resolved nearest wins — unit, page, context, folder — and report from default when nothing "
            + "states one. syncFrom is the stating block in the unit's own path form, or null. Also every stated entry: "
            + "{ address, direction, by, at }. A pull sweep takes pull and sync units, a push sweep push and sync. "
            + "Read-only; a direction is set in Backlog's devbook view.")]
        public Task<SyncDirectionsPayload> ListSyncDirectionsOf(
            [Description("The repository in owner/name form, e.g. JSdotNet/Backlog. The Brain (" + PersonalScope.Value + ") has no sync units and is refused.")]
            string repository,
            [Description("The unit ids to resolve, as units.mjs prints them. Omitted: the stated entries alone.")]
            IReadOnlyList<string>? units = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(repository, units), cancellationToken);
    }
}
