using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sync;

/// <summary>The <c>DescribeConnectorConsent</c> use case: its query, its response, and its handler, the module's own (local ADR 0085 §6).</summary>
public static class DescribeConnectorConsent
{
    /// <summary>The consent page asks what it is showing, by its ticket.</summary>
    public sealed record Query(string? Ticket);

    /// <summary>One scope on the consent page: its name and what it lets the client do.</summary>
    public sealed record ConsentScope(string Scope, string Description);

    /// <summary>What the consent page shows: the client, each scope, how long the connection
    /// lasts, and the ticket the page posts back.</summary>
    public sealed record Response(
        string Ticket,
        string ClientName,
        IReadOnlyList<ConsentScope> Scopes,
        TimeSpan RefreshTokenLifetime);

    /// <summary>
    /// Reads a consent ticket for the page without spending it: the page may be reloaded, and
    /// only the decision burns it.
    /// </summary>
    public sealed class Handler(
        IConnectorAuthorizationStore authorizations,
        ConnectorSettings settings,
        ICredentialHasher hasher,
        TimeProvider clock)
        : IQueryHandler<Query, Result<Response>>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            using var activity = ConnectorRefusals.Start("sync.connector.consent.describe");

            var consent = await ConnectorConsentTickets.Live(authorizations, hasher, clock, query.Ticket, cancellationToken);
            if (consent is null)
            {
                return ConnectorConsentTickets.Unknown();
            }

            var scopes = consent.Scope.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(scope => new ConsentScope(scope, ConnectorScopes.Describe(scope)))
                .ToList();

            return new Response(query.Ticket!, ConnectorSettings.ClientName, scopes, settings.RefreshTokenLifetime);
        }
    }
}
