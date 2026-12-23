using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sync;

/// <summary>The <c>DecideConnectorConsent</c> use case: its command, and its handler, the module's own (local ADR 0085 §6).</summary>
public static class DecideConnectorConsent
{
    /// <summary>The owner's decision on the consent page, with the ticket it carried.</summary>
    public sealed record Command(string? Ticket, bool Allow);

    /// <summary>
    /// Spends the consent ticket on the owner's decision. Allow mints a one-time authorization
    /// code bound to the challenge, the redirect, the scope and the client generation, and sends
    /// it to claude.ai with the client's state; Deny sends <c>error=access_denied</c>. An unknown,
    /// expired or spent ticket is refused in place.
    /// </summary>
    public sealed class Handler(
        IConnectorAuthorizationStore authorizations,
        ICredentialHasher hasher,
        TimeProvider clock)
        : ICommandHandler<Command, Result<Uri>>
    {
        public async Task<Result<Uri>> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            using var activity = ConnectorRefusals.Start("sync.connector.consent.decide");

            var consent = await ConnectorConsentTickets.Live(authorizations, hasher, clock, command.Ticket, cancellationToken);
            if (consent is null || !await authorizations.TryBurn(consent.KeyHash, cancellationToken))
            {
                return ConnectorConsentTickets.Unknown();
            }

            if (!command.Allow)
            {
                return ConnectorRedirects.Error(consent.RedirectUri, consent.ClientState, OAuthErrors.AccessDenied, "The owner declined.");
            }

            var code = EnrolmentCodes.NewSecret();

            await authorizations.Add(
                consent with
                {
                    KeyHash = hasher.Hash(code),
                    Kind = ConnectorAuthorizationKind.Code,
                    ExpiresAt = clock.GetUtcNow() + ConnectorRedirects.CodeLifetime,
                    Redeemed = false,
                },
                cancellationToken);

            return ConnectorRedirects.Answer(consent.RedirectUri, consent.ClientState, ("code", code));
        }
    }
}
