using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Ports;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sync.Services;

internal static class ConnectorConsentTickets
{
    /// <summary>The live, unspent consent record a ticket names, or null.</summary>
    internal static async Task<ConnectorAuthorization?> Live(
        IConnectorAuthorizationStore authorizations,
        ICredentialHasher hasher,
        TimeProvider clock,
        string? ticket,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(ticket))
        {
            return null;
        }

        var consent = await authorizations.FindByHash(hasher.Hash(ticket), cancellationToken);

        return consent is { Kind: ConnectorAuthorizationKind.Consent, Redeemed: false, Owner: not null }
            && !consent.HasExpired(clock.GetUtcNow())
            ? consent
            : null;
    }

    internal static Error Unknown() => ConnectorRefusals.Refused(
        OAuthErrors.InvalidRequest,
        "This consent page has expired or was already answered. Connect again from Claude.");
}
