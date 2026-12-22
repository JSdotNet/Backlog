using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Work.Contracts.Tasks.Services;

using JSdotNet.Domain.Rules;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Sessions.Mcp;

/// <summary>
/// The agent sessions this machine can describe. The optional repository argument filters on
/// <see cref="AgentSession.ResolvedRepository"/>, since Claude records none; both repositories
/// travel in the payload, apart. Takes the unkeyed <see cref="IAgentSessionSource"/>, the
/// composite: a keyed reader would answer with half the sessions.
/// </summary>
/// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-a-resolved-repository-sits-beside-the-recorded-one</remarks>
[McpServerToolType]
public sealed class SessionTools(IAgentSessionSource sessions, IRepositoryDirectory repositories)
{
    /// <summary>
    /// The log's completeness counts only what the reading dropped, never the rows a view
    /// removes (<c>.devbook/domain/sessions/domain.session-log.invariants.md#session-log</c>, local ADR
    /// 0079). The effect is the payload carrying the catalog's own
    /// <see cref="AgentSessionCatalog.Discovered"/> and <see cref="AgentSessionCatalog.Capped"/>
    /// whatever the repository filter kept; the Sessions pane reads them off the catalog the
    /// same way, before <see cref="AgentSessionViews.Of"/> narrows its rows.
    /// </summary>
    public static readonly Effect CompletenessIgnoresTheView =
        Rule.Effect("sessions.session-log.completeness-ignores-the-view");

    internal const string ListSessions = "list_sessions";

    [McpServerTool(Name = ListSessions, Title = "List agent sessions", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description(
        "The Claude and Copilot sessions this machine knows about, newest first, with what was dropped by the cap "
        + "and what could not be read. Optionally only those whose working folder this machine placed inside one "
        + "repository's registered clone. Read-only.")]
    public async Task<SessionsPayload> ListSessionsAsync(
        [Description(
            "Optional. The repository in owner/name form, e.g. JSdotNet/Backlog. Omit it for every session this "
            + "machine knows about.")]
        string? repository = null,
        CancellationToken cancellationToken = default)
    {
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
        var completeness = CompletenessIgnoresTheView.Apply(viewed, catalog, static (_, read) => (read.Discovered, read.Capped));

        return new SessionsPayload(
            scope?.Id,
            listed.Count,
            completeness.Discovered,
            completeness.Capped,
            catalog.Unreadable,
            [.. listed.Select(Projections.Session)]);
    }
}
