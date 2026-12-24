using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Ports;

namespace Backlog.Modules.Sync.Services;

/// <summary>The connector's one client as stored, or an unregistered one when it has never
/// had a secret.</summary>
internal static class ConnectorClients
{
    internal static async Task<ConnectorClient> Current(IConnectorClientStore clients, ConnectorSettings settings, CancellationToken cancellationToken) =>
        await clients.Find(settings.ClientId, cancellationToken) ?? ConnectorClient.Unregistered(settings.ClientId);
}
