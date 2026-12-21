using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Observability;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Sync;

/// <summary>The <c>DescribeConnector</c> use case: its query, and its handler, the module's own (local ADR 0085 §6).</summary>
public static class DescribeConnector
{
    /// <summary>The owner's desktop asks how the remote connector stands.</summary>
    public sealed record Query(OwnerScope Scope);

    /// <summary>Whether a secret exists, when it was made and last used, and the client id and
    /// redirect to enter in claude.ai. Never the secret.</summary>
    public sealed class Handler(IConnectorClientStore clients, OwnerEnrolment owner, ConnectorSettings settings)
        : IQueryHandler<Query, Result<ConnectorStatusResponse>>
    {
        public async Task<Result<ConnectorStatusResponse>> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            using var activity = ConnectorOwnership.Start("sync.connector.describe", query.Scope);

            if (!ConnectorOwnership.IsOwner(owner, query.Scope))
            {
                return ConnectorOwnership.NotOwner();
            }

            var client = await ConnectorClients.Current(clients, settings, cancellationToken);

            return new ConnectorStatusResponse(
                client.HasSecret,
                client.HasSecret ? client.CreatedAt : null,
                client.HasSecret ? client.LastUsedAt : null,
                settings.ClientId,
                new Uri(settings.RedirectUri));
        }
    }
}
