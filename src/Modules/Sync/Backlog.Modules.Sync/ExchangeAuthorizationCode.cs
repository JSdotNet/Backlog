using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Observability;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;
using JSdotNet.Domain.Rules;
using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Sync;

/// <summary>The <c>ExchangeAuthorizationCode</c> use case: its command, and its handler, the module's own (local ADR 0085 §6).</summary>
public static partial class ExchangeAuthorizationCode
{
    /// <summary><c>grant_type=authorization_code</c> (RFC 6749 §4.1.3, RFC 7636 §4.5).</summary>
    public sealed record Command(
        ConnectorClientCredentials Client,
        string? Code,
        string? RedirectUri,
        string? CodeVerifier);

    /// <summary>
    /// Trades an authorization code for the connector's tokens (local ADR 0093 §19). The client
    /// authenticates with its secret; the code must be live, issued under the client's current
    /// generation, for the exact redirect, and matched by the verifier. It is burned once — and a
    /// code presented again revokes the refresh tokens its first use issued, because a second
    /// use means it leaked.
    /// </summary>
    public sealed partial class Handler(
        IConnectorAuthorizationStore authorizations,
        IConnectorClientStore clients,
        IConnectorRefreshTokenStore refreshTokens,
        IConnectorTokenIssuer issuer,
        ConnectorSettings settings,
        ICredentialHasher hasher,
        TimeProvider clock,
        ILogger<Handler> log)
        : ICommandHandler<Command, Result<ConnectorTokenResponse>>
    {
        private const string GrantType = "authorization_code";

        /// <summary>
        /// A code works once, and its reuse revokes what it issued (local ADR 0079;
        /// <c>.devbook/domain/sync/domain.invariants.md</c>): only the call that wins the burn in
        /// <see cref="IConnectorAuthorizationStore.TryBurn"/> may trade the code, and only with the
        /// verifier behind its S256 challenge and the redirect it was issued for. A second use revokes
        /// the refresh-token family its first use started. The refusal carries the rule id, which the
        /// token endpoint answers as <c>invalid_grant</c>.
        /// </summary>
        public static readonly Guard<bool> CodeWorksOnce = Rule.Guard<bool>(
            "sync.connector-authorization.code-works-once",
            burnedHere => burnedHere,
            "The code was already used.");

        public async Task<Result<ConnectorTokenResponse>> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            using var activity = ConnectorRefusals.Start("sync.connector.exchange_code");
            activity?.SetTag(SyncTelemetry.GrantTypeTag, GrantType);

            var client = await ConnectorTokenGrants.Authenticate(clients, settings, hasher, command.Client, cancellationToken);
            if (client is null)
            {
                return ConnectorTokenGrants.InvalidClient();
            }

            if (string.IsNullOrEmpty(command.Code))
            {
                return ConnectorTokenGrants.Refused(OAuthErrors.InvalidRequest, "The code is required.");
            }

            var key = hasher.Hash(command.Code);
            var code = await authorizations.FindByHash(key, cancellationToken);

            if (code is not { Kind: ConnectorAuthorizationKind.Code, Owner: { } owner })
            {
                return ConnectorTokenGrants.InvalidGrant("The code is not one this service issued.");
            }

            // Burned before anything else is checked, so a wrong verifier spends the code too:
            // nobody gets to try verifiers against one code.
            if (!CodeWorksOnce.Check(await authorizations.TryBurn(key, cancellationToken)))
            {
                LogCodeReused(log, code.FamilyId);
                await refreshTokens.RevokeFamily(code.FamilyId, cancellationToken);
                return ConnectorTokenGrants.InvalidGrant(CodeWorksOnce, "The code was already used.");
            }

            // One description for every mismatch, so the answer says no more than that the code
            // failed; a generation the client has moved past is coded by its rule.
            const string Mismatch = "The code, its redirect or its verifier does not match.";
            var now = clock.GetUtcNow();
            if (code.HasExpired(now))
            {
                return ConnectorTokenGrants.InvalidGrant(Mismatch);
            }

            if (!ConnectorClient.GenerationOutlivesNothingEarlier.Check((code.ClientGeneration, client.Generation)))
            {
                return ConnectorTokenGrants.InvalidGrant(ConnectorClient.GenerationOutlivesNothingEarlier, Mismatch);
            }

            if (!string.Equals(command.RedirectUri, code.RedirectUri, StringComparison.Ordinal)
                || !EnrolmentPkce.IsWellFormedVerifier(command.CodeVerifier)
                || !EnrolmentPkce.Matches(command.CodeVerifier!, code.CodeChallenge))
            {
                return ConnectorTokenGrants.InvalidGrant(Mismatch);
            }

            var grant = new ConnectorGrant(owner, code.Scope, code.Resource, code.FamilyId);
            var refresh = ConnectorTokenGrants.DraftRefreshToken(hasher, settings, now, client, grant);

            // A second use of the code that revoked the family before this add still wins: the
            // store holds a token added to a revoked family as revoked.
            await refreshTokens.Add(refresh.Stored, cancellationToken);

            return await ConnectorTokenGrants.Issue(clients, issuer, now, client, grant, refresh, GrantType, cancellationToken);
        }

        [LoggerMessage(Level = LogLevel.Warning, Message = "Connector authorization code presented twice; revoking refresh-token family {FamilyId}.")]
        private static partial void LogCodeReused(ILogger logger, Guid familyId);
    }
}
