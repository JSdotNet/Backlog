using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Observability;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Sync;

/// <summary>The <c>RevokeConnectorSecret</c> use case: its command, and its handler, the module's own (local ADR 0085 §6).</summary>
public static partial class RevokeConnectorSecret
{
    /// <summary>The owner's desktop revokes the client secret and everything issued under it.</summary>
    public sealed record Command(OwnerScope Scope);

    /// <summary>
    /// Forgets the secret and moves the client generation on: the secret stops authenticating,
    /// every refresh token stops refreshing, and a new authorize is refused until a secret is
    /// made again. Access tokens already out carry the earlier generation for the resource server
    /// to refuse.
    /// </summary>
    public sealed partial class Handler(
        IConnectorClientStore clients,
        OwnerEnrolment owner,
        ConnectorSettings settings,
        ILogger<Handler> log)
        : ICommandHandler<Command, Result>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            using var activity = ConnectorOwnership.Start("sync.connector.secret.revoke", command.Scope);

            if (!ConnectorOwnership.IsOwner(owner, command.Scope))
            {
                return Result.Failure(ConnectorOwnership.NotOwner());
            }

            var current = await ConnectorClients.Current(clients, settings, cancellationToken);

            await clients.Save(
                current with { SecretHash = null, CreatedAt = null, LastUsedAt = null, Generation = current.Generation + 1 },
                cancellationToken);

            LogRevoked(log, command.Scope.DeviceId.Value, current.Generation + 1);
            return Result.Success();
        }

        [LoggerMessage(Level = LogLevel.Information, Message = "Connector client secret revoked by device {DeviceId}; client generation is now {Generation}.")]
        private static partial void LogRevoked(ILogger logger, Guid deviceId, int generation);
    }
}
