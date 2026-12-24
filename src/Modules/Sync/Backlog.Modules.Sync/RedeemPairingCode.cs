using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;
using JSdotNet.Domain.Rules;
using JSdotNet.Validation;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Sync;

/// <summary>The <c>RedeemPairingCode</c> use case: its command, and its handler, the module's own (local ADR 0085 §6).</summary>
public static class RedeemPairingCode
{
    /// <summary>
    /// The second device in. It has no credential and no token yet — the code it
    /// was handed out of band is the whole of its claim, which is why this use case
    /// runs anonymously and why every failure it can produce says as little as
    /// possible. A device that sends its <paramref name="PublicKey"/> is bound to that
    /// key and gets no credential (local ADR 0093 §16).
    /// </summary>
    [ValidatableType]
    public sealed record Command(string Code, [Rule<DeviceToPairHasAName>] string DeviceName, string? PublicKey = null);

    /// <summary>
    /// Trades a live code for a device under the code's owner: bound to the key it sent, or with a
    /// registration credential when it sent none. A wrong code is refused and counted nowhere.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sync/requirements.md#requirement-a-wrong-pairing-code-counts-against-no-code</remarks>
    public sealed class Handler(
        IPairingCodeStore codes,
        IDeviceRegistry devices,
        ICredentialHasher hasher,
        IRegistrationCredentialGenerator credentials,
        TimeProvider clock)
        : ICommandHandler<Command, Result<DeviceRegistrationResponse>>
    {
        /// <summary>
        /// A pairing code is burned before its device is added (local ADR 0079;
        /// <c>.devbook/domain/sync/domain.invariants.md</c>): a code already redeemed, and one whose
        /// burn another redemption won in <see cref="IPairingCodeStore.TryBurn"/>, add no device. The
        /// handler answers a violation with this rule's conflict, coded by its id, which the sync edge
        /// publishes as <see cref="SyncErrorCodes.PairingCodeUsed"/>, the code the clients already
        /// read.
        /// </summary>
        public static readonly Guard<bool> CodeBurnedBeforeDeviceAdded = Rule.Guard<bool>(
            "sync.pairing-code.burned-before-device-added",
            unspent => unspent,
            "That pairing code has already paired a device. Codes work once.");

        /// <summary>A code already spent, as a conflict under <see cref="CodeBurnedBeforeDeviceAdded"/>'s id.</summary>
        private static Error CodeUsed => Error.Conflict(
            CodeBurnedBeforeDeviceAdded.Id,
            "That pairing code has already paired a device. Codes work once.");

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
                // Before the code is looked up, so a malformed key never burns a code.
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
                var normalized = PairingCodeFormat.Normalize(command.Code ?? string.Empty);
                if (!PairingCodeFormat.IsWellFormed(normalized))
                {
                    return Error.Validation(
                        SyncErrorCodes.PairingCodeMalformed,
                        $"A pairing code is {PairingCodeFormat.Length} characters from the pairing alphabet.");
                }

                var codeHash = hasher.Hash(normalized);
                var code = await codes.FindByHash(codeHash, cancellationToken);

                if (code is null)
                {
                    return Error.NotFound(
                        SyncErrorCodes.PairingCodeNotFound,
                        "That pairing code is not one this service issued. Ask the paired device for a new one.");
                }

                if (!CodeBurnedBeforeDeviceAdded.Check(!code.Redeemed))
                {
                    return CodeUsed;
                }

                if (code.HasExpired(clock.GetUtcNow()))
                {
                    return Error.Conflict(
                        SyncErrorCodes.PairingCodeExpired,
                        "That pairing code has expired. Ask the paired device for a new one.");
                }

                // Burn before registering: two devices racing on one code both pass the
                // checks above, and only the one that wins the burn may have a device.
                if (!CodeBurnedBeforeDeviceAdded.Check(await codes.TryBurn(codeHash, cancellationToken)))
                {
                    return CodeUsed;
                }

                var deviceId = DeviceId.New();
                var credential = publicKey is null ? credentials.Next() : null;

                await devices.Add(
                    new Device(
                        deviceId,
                        code.OwnerId,
                        name,
                        credential is null ? null : hasher.Hash(credential),
                        clock.GetUtcNow(),
                        PairedBy: code.IssuedBy,
                        PublicKey: publicKey),
                    cancellationToken);

                return new DeviceRegistrationResponse(code.OwnerId.Value, deviceId.Value, credential);
            }
        }
    }
}

/// <summary>
/// Asks <see cref="DeviceName.DeviceHasAName"/> about the name a device that pairs gives.
/// </summary>
internal sealed class DeviceToPairHasAName : RuleAdapter<RedeemPairingCode.Command, string?>
{
    /// <inheritdoc />
    protected override Guard<string?> Guard => DeviceName.DeviceHasAName;

    /// <inheritdoc />
    protected override bool TryMap(RedeemPairingCode.Command model, out string? input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = model.DeviceName;
        return true;
    }
}
