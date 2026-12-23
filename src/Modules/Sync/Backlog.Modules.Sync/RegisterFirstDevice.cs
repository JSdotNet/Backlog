using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Observability;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;
using JSdotNet.Domain.Rules;
using JSdotNet.Validation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Sync;

/// <summary>The <c>RegisterFirstDevice</c> use case: its command, and its handler, the module's own (local ADR 0085 §6).</summary>
public static partial class RegisterFirstDevice
{
    /// <summary>
    /// A device enrols as the owner's: the first device, or — when the owner already has
    /// devices — a recovery. What authorizes it is the one-time code an owner sign-in
    /// handed back to its loopback and the PKCE verifier behind it (local ADR 0093 §15).
    /// A device that sends its <paramref name="PublicKey"/> is bound to that key and gets
    /// no credential (§16).
    /// </summary>
    [ValidatableType]
    public sealed record Command([Rule<DeviceToRegisterHasAName>] string DeviceName, string? EnrolmentCode = null, string? CodeVerifier = null, string? PublicKey = null);

    /// <summary>
    /// Redeems the enrolment code, then registers the device: under its public key when it brought one,
    /// else with a credential whose plaintext is in this answer only. The key and the verifier are
    /// checked before the code is burned, so neither a malformed key nor a wrong verifier spends it.
    /// Under a configured owner, every other device that owner has is revoked; with none configured, a
    /// Development service only, each enrolment mints an owner of its own.
    /// </summary>
    /// <remarks>Decision: local ADR 0093 §15</remarks>
    /// <remarks>Rule: .devbook/domain/sync/requirements.md#requirement-an-unpinned-deployed-service-enrols-no-device-beside-another-owners</remarks>
    public sealed partial class Handler(
        IDeviceRegistry devices,
        IEnrolmentTicketStore tickets,
        OwnerEnrolment owner,
        ICredentialHasher hasher,
        IRegistrationCredentialGenerator credentials,
        INotificationPushChannel pushes,
        TimeProvider clock,
        ILogger<Handler> log)
        : ICommandHandler<Command, Result<DeviceRegistrationResponse>>
    {
        public async Task<Result<DeviceRegistrationResponse>> Handle(
            Command command,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var validName = DeviceName.Validate(command.DeviceName);
            return validName switch
            {
                Ok<string>(var name) => await NamedAsync(name),
                Failure failure => failure,
            };

            async Task<Result<DeviceRegistrationResponse>> NamedAsync(string name)
            {
                if (command.PublicKey is null) return await RegisterAsync(name, publicKey: null);

                var validated = DevicePublicKey.Validate(command.PublicKey);
                return validated switch
                {
                    Ok<string>(var validKey) => await RegisterAsync(name, validKey),
                    Failure failure => failure,
                };
            }

            async Task<Result<DeviceRegistrationResponse>> RegisterAsync(string name, string? publicKey)
            {
                if (string.IsNullOrEmpty(command.EnrolmentCode) || !EnrolmentPkce.IsWellFormedVerifier(command.CodeVerifier))
                {
                    return Error.Validation(
                        SyncErrorCodes.EnrolmentCodeRequired,
                        "Registering a device needs the owner's sign-in. Start it from Backlog.");
                }

                var key = hasher.Hash(command.EnrolmentCode);
                var ticket = await tickets.FindByHash(key, cancellationToken);

                if (ticket is not { Kind: EnrolmentTicketKind.Code })
                {
                    return Error.NotFound(SyncErrorCodes.EnrolmentCodeNotFound, "That enrolment code is not one this service issued.");
                }

                if (ticket.Redeemed)
                {
                    return Error.Conflict(SyncErrorCodes.EnrolmentCodeUsed, "That enrolment code has already registered a device. Sign in again.");
                }

                if (ticket.HasExpired(clock.GetUtcNow()))
                {
                    return Error.Conflict(SyncErrorCodes.EnrolmentCodeExpired, "That enrolment code has expired. Sign in again.");
                }

                if (!EnrolmentPkce.Matches(command.CodeVerifier!, ticket.CodeChallenge))
                {
                    return Error.Validation(
                        SyncErrorCodes.EnrolmentVerifierMismatch,
                        "This device did not start the sign-in that enrolment code came from.");
                }

                if (owner.MustCheckForOtherOwners && owner.Owner is { } derived && await devices.AnyOutside(derived, cancellationToken))
                {
                    // Before the burn, so the code is not spent on a refusal the person cannot
                    // act on; they sign in again once the owner is pinned.
                    LogOwnerUnpinned(log, derived.Value);
                    return Error.Conflict(
                        SyncErrorCodes.EnrolmentOwnerUnpinned,
                        "This sync service holds devices of an owner it is not pinned to. Its operator must set Owner__OwnerId to that owner's id; until then no device enrols or recovers.");
                }

                if (!await tickets.TryBurn(key, cancellationToken))
                {
                    return Error.Conflict(SyncErrorCodes.EnrolmentCodeUsed, "That enrolment code has already registered a device. Sign in again.");
                }

                var ownerId = owner.Owner ?? OwnerId.New();
                var deviceId = DeviceId.New();
                var credential = publicKey is null ? credentials.Next() : null;

                // The new device first, so a recovery that fails halfway never leaves the
                // owner with no device at all.
                await devices.Add(
                    new Device(
                        deviceId,
                        ownerId,
                        name,
                        credential is null ? null : hasher.Hash(credential),
                        clock.GetUtcNow(),
                        PublicKey: publicKey),
                    cancellationToken);

                var revoked = owner.RequiresSignIn
                    ? await RevokeOthers(ownerId, deviceId, cancellationToken)
                    : 0;

                return new DeviceRegistrationResponse(ownerId.Value, deviceId.Value, credential, revoked);
            }
        }

        private async Task<int> RevokeOthers(OwnerId ownerId, DeviceId keep, CancellationToken cancellationToken)
        {
            var revoked = 0;

            foreach (var other in await devices.ListByOwner(ownerId, cancellationToken))
            {
                if (other.Id == keep || !await devices.Remove(ownerId, other.Id, cancellationToken))
                {
                    continue;
                }

                revoked++;

                try
                {
                    await pushes.RemoveAsync(other.Id, cancellationToken);
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                {
                    SyncTelemetry.PushFailed.Add(1, new KeyValuePair<string, object?>(
                        SyncTelemetry.PushOperationTag, SyncTelemetry.PushOperations.Remove));
                    LogRemoveFailed(log, other.Id.Value, ex);
                }
            }

            if (revoked > 0)
            {
                LogRecovered(log, keep.Value, revoked);
            }

            return revoked;
        }

        [LoggerMessage(Level = LogLevel.Error, Message = "Refused a signed-in enrolment: Owner__OwnerId is unset and devices of an owner other than the derived {DerivedOwnerId} are on record. Pin the existing owner with Owner__OwnerId (azd: SYNC_OWNER_ID) and redeploy.")]
        private static partial void LogOwnerUnpinned(ILogger logger, Guid derivedOwnerId);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Owner recovery enrolled device {DeviceId} and revoked {RevokedCount} other device(s).")]
        private static partial void LogRecovered(ILogger logger, Guid deviceId, int revokedCount);

        [LoggerMessage(Level = LogLevel.Warning, Message = "The push hub did not delete the installation of device {DeviceId}, revoked by an owner recovery.")]
        private static partial void LogRemoveFailed(ILogger logger, Guid deviceId, Exception exception);
    }
}

/// <summary>
/// Asks <see cref="DeviceName.DeviceHasAName"/> about the name a device that enrols gives.
/// </summary>
internal sealed class DeviceToRegisterHasAName : RuleAdapter<RegisterFirstDevice.Command, string?>
{
    /// <inheritdoc />
    protected override Guard<string?> Guard => DeviceName.DeviceHasAName;

    /// <inheritdoc />
    protected override bool TryMap(RegisterFirstDevice.Command model, out string? input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = model.DeviceName;
        return true;
    }
}
