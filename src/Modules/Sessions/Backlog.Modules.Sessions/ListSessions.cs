using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Sessions;

/// <summary>
/// <c>list_sessions</c>: the agent sessions this machine can describe. The optional repository
/// argument filters on <see cref="AgentSession.ResolvedRepository"/>, since Claude records none;
/// both repositories travel in the payload, apart. Reads the unkeyed
/// <see cref="IAgentSessionSource"/>, the composite: a keyed reader would answer with half the
/// sessions.
/// </summary>
/// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-a-resolved-repository-sits-beside-the-recorded-one</remarks>
public static class ListSessions
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    public sealed record Query(string? Repository = null);

    /// <summary>Reads the catalog and narrows it to the repository asked for.</summary>
    public sealed class Handler(IAgentSessionSource sessions, IRepositoryDirectory repositories) : IQueryHandler<Query, SessionsPayload>
    {
        public async Task<SessionsPayload> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);
            var repository = query.Repository;

            // Resolved before the catalog is read, so an unknown repository is the
            // same refusal here as everywhere else rather than an empty list that
            // looks like "no sessions". Only when one was asked for: absent is not a
            // repository nobody registered, it is no question about repositories.
            var scope = string.IsNullOrWhiteSpace(repository)
                ? null
                : RepositoryScope.Resolve(repositories, repository).ValueOrThrow();

            var catalog = await sessions.GetSessionsAsync(cancellationToken).ConfigureAwait(false);

            var listed = scope is null
                ? catalog.Sessions
                : [.. catalog.Sessions.Where(session => string.Equals(
                    session.ResolvedRepository,
                    scope.Id,
                    StringComparison.OrdinalIgnoreCase))];

            // Discovered and Capped are the catalog's own, never this filter's. The
            // domain rule is that a truncated list has to say so, and the truncation
            // that happened is the source's per-agent cap — which ran before anything
            // here saw a session, so a repository's sessions can be missing from a
            // capped catalog and no filtering of ours would know. Recomputing either
            // number over the filtered list would quietly turn "the cap took
            // something" into "the filter did", and lose the warning.
            (int Discovered, bool Capped) viewed = (listed.Count, false);
            var completeness = SessionTools.CompletenessIgnoresTheView.Apply(viewed, catalog, static (_, read) => (read.Discovered, read.Capped));

            return new SessionsPayload(
                scope?.Id,
                listed.Count,
                completeness.Discovered,
                completeness.Capped,
                catalog.Unreadable,
                [.. listed.Select(Projections.Session)]);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Query"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, SessionsPayload> handler)
    {
        public const string Name = "list_sessions";

        [McpServerTool(Name = Name, Title = "List agent sessions", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description(
            "The Claude and Copilot sessions this machine knows about, newest first, with what was dropped by the cap "
            + "and what could not be read. Optionally only those whose working folder this machine placed inside one "
            + "repository's registered clone. Read-only.")]
        public Task<SessionsPayload> ListSessionsAsync(
            [Description(
                "Optional. The repository in owner/name form, e.g. JSdotNet/Backlog. Omit it for every session this "
                + "machine knows about.")]
            string? repository = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(repository), cancellationToken);
    }
}
