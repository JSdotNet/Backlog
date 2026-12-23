using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sync;

/// <summary>The <c>StartEnrolment</c> use case: its command, and its handler, the module's own (local ADR 0085 §6).</summary>
public static class StartEnrolment
{
    /// <summary>A device with no owner starts the owner sign-in (local ADR 0093 §15).</summary>
    public sealed record Command(Uri? RedirectUri, string? CodeChallenge, string? CodeChallengeMethod, string? State);

    /// <summary>
    /// Checks the device's loopback and its PKCE challenge, then keeps the sign-in by the
    /// hash of a state of the service's own and answers the GitHub page to open. The
    /// device's state never goes to GitHub: GitHub carries the service's, which the
    /// callback looks the sign-in up by.
    /// <para>
    /// With no owner configured — a Development service only — nobody signs in: the code
    /// is issued at once and the answer is the loopback itself.
    /// </para>
    /// </summary>
    public sealed class Handler(
        IEnrolmentTicketStore tickets,
        IGitHubOwnerSignIn gitHub,
        OwnerEnrolment owner,
        ICredentialHasher hasher,
        TimeProvider clock)
        : ICommandHandler<Command, Result<EnrolmentStartResponse>>
    {
        public async Task<Result<EnrolmentStartResponse>> Handle(
            Command command,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            if (!EnrolmentPkce.IsLoopbackRedirect(command.RedirectUri))
            {
                return Invalid("The redirect must be an http loopback address with a port.");
            }

            if (!string.Equals(command.CodeChallengeMethod, EnrolmentPkce.Method, StringComparison.Ordinal)
                || !EnrolmentPkce.IsWellFormedChallenge(command.CodeChallenge))
            {
                return Invalid("The code challenge must be an S256 challenge.");
            }

            if (string.IsNullOrWhiteSpace(command.State) || command.State.Length > 256)
            {
                return Invalid("A state of at most 256 characters is required.");
            }

            var redirect = command.RedirectUri!;
            var challenge = command.CodeChallenge!;

            if (!owner.RequiresSignIn)
            {
                var loopback = await EnrolmentCodes.IssueAsync(
                    tickets, hasher, clock, redirect, challenge, command.State, cancellationToken);

                return new EnrolmentStartResponse(loopback);
            }

            var signInState = EnrolmentCodes.NewSecret();

            await tickets.Add(
                new EnrolmentTicket(
                    hasher.Hash(signInState),
                    EnrolmentTicketKind.SignIn,
                    challenge,
                    redirect,
                    command.State,
                    clock.GetUtcNow() + EnrolmentCodes.SignInLifetime),
                cancellationToken);

            return new EnrolmentStartResponse(gitHub.AuthorizeAddress(signInState));
        }

        private static Error Invalid(string message) =>
            Error.Validation(SyncErrorCodes.EnrolmentRequestInvalid, message);
    }
}
