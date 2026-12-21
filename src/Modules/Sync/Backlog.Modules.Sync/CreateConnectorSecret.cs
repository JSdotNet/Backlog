using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Observability;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Sync;

/// <summary>The <c>CreateConnectorSecret</c> use case: its command, and its handler, the module's own (local ADR 0085 §6).</summary>
public static partial class CreateConnectorSecret
{
    /// <summary>The owner's desktop mints a new client secret, replacing any previous one.</summary>
    public sealed record Command(OwnerScope Scope);

    /// <summary>
    /// Mints a 256-bit client secret, keeps only its hash, and answers the plaintext once. The
    /// client generation moves on, so every code and refresh token issued under the previous
    /// secret dies with it.
    /// </summary>
    public sealed partial class Handler(
        IConnectorClientStore clients,
        OwnerEnrolment owner,
        ConnectorSettings settings,
        ICredentialHasher hasher,
        TimeProvider clock,
        ILogger<Handler> log)
        : ICommandHandler<Command, Result<ConnectorSecretResponse>>
    {
        public async Task<Result<ConnectorSecretResponse>> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            using var activity = ConnectorOwnership.Start("sync.connector.secret.create", command.Scope);

            if (!ConnectorOwnership.IsOwner(owner, command.Scope))
            {
                return ConnectorOwnership.NotOwner();
            }

            var current = await ConnectorClients.Current(clients, settings, cancellationToken);
            var secret = EnrolmentCodes.NewSecret();
            var now = clock.GetUtcNow();

            await clients.Save(
                new ConnectorClient(settings.ClientId, hasher.Hash(secret), now, LastUsedAt: null, current.Generation + 1),
                cancellationToken);

            LogCreated(log, command.Scope.DeviceId.Value, current.Generation + 1);
            return new ConnectorSecretResponse(settings.ClientId, secret, now);
        }

        // Inherited ADR 0008: an administrative operation leaves a trace — who and which
        // generation, never the secret.
        [LoggerMessage(Level = LogLevel.Information, Message = "Connector client secret created by device {DeviceId}; client generation is now {Generation}.")]
        private static partial void LogCreated(ILogger logger, Guid deviceId, int generation);
    }
}
