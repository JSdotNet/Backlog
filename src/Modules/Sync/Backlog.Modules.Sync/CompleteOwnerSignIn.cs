using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Sync;

/// <summary>The <c>CompleteOwnerSignIn</c> use case: its command, and its handler, the module's own (local ADR 0085 §6).</summary>
public static partial class CompleteOwnerSignIn
{
    /// <summary>GitHub came back to the callback with the service's state and, when the
    /// person signed in, an authorization code.</summary>
    public sealed record Command(string? State, string? AuthorizationCode);

    /// <summary>
    /// Ends an owner sign-in and answers the loopback address to send the browser to. The sign-in is
    /// burned first, so its state works once. Only the configured owner gets a one-time code; anybody
    /// else, and a sign-in GitHub did not confirm, gets <c>error=access_denied</c>. A state that names
    /// no live sign-in has no loopback to go to, and is a failure answered in place.
    /// </summary>
    /// <remarks>Term: .devbook/domain/sync/domain.md#enrolment-ticket</remarks>
    /// <remarks>Decision: local ADR 0093 §15</remarks>
    public sealed partial class Handler(
        IEnrolmentTicketStore tickets,
        IGitHubOwnerSignIn gitHub,
        OwnerEnrolment owner,
        ICredentialHasher hasher,
        TimeProvider clock,
        ILogger<Handler> log)
        : ICommandHandler<Command, Result<Uri>>
    {
        public async Task<Result<Uri>> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            if (string.IsNullOrEmpty(command.State) || !owner.RequiresSignIn)
            {
                return Unknown();
            }

            var key = hasher.Hash(command.State);
            var signIn = await tickets.FindByHash(key, cancellationToken);

            if (signIn is not { Kind: EnrolmentTicketKind.SignIn }
                || signIn.HasExpired(clock.GetUtcNow())
                || !await tickets.TryBurn(key, cancellationToken))
            {
                return Unknown();
            }

            if (string.IsNullOrEmpty(command.AuthorizationCode))
            {
                return Denied(signIn, "The GitHub sign-in was cancelled.");
            }

            var userId = await gitHub.ResolveUserIdAsync(command.AuthorizationCode, cancellationToken);

            if (userId is null)
            {
                LogUnconfirmed(log);
                return Denied(signIn, "GitHub did not confirm the sign-in.");
            }

            if (userId != owner.GitHubUserId)
            {
                LogNotOwner(log, userId.Value);
                return Denied(signIn, "Only the owner's GitHub account can enrol a device on this sync service.");
            }

            return await EnrolmentCodes.IssueAsync(
                tickets, hasher, clock, signIn.RedirectUri, signIn.CodeChallenge, signIn.ClientState, cancellationToken);
        }

        private static Uri Denied(EnrolmentTicket signIn, string description) =>
            EnrolmentCodes.Loopback(
                signIn.RedirectUri,
                ("error", "access_denied"),
                ("error_description", description),
                ("state", signIn.ClientState));

        private static Error Unknown() => Error.Validation(
            SyncErrorCodes.EnrolmentSignInUnknown,
            "This sign-in is not one the sync service is waiting for. Start again from Backlog.");

        [LoggerMessage(Level = LogLevel.Warning, Message = "Owner sign-in refused: GitHub user {GitHubUserId} is not the configured owner.")]
        private static partial void LogNotOwner(ILogger logger, long gitHubUserId);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Owner sign-in refused: GitHub did not confirm the authorization code.")]
        private static partial void LogUnconfirmed(ILogger logger);
    }
}
