using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.DomainModels;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sync.Features.RedeemPairingCode;

/// <summary>
/// The second device in. It has no credential and no token yet — the code it
/// was handed out of band is the whole of its claim, which is why this slice
/// runs anonymously and why every failure it can produce says as little as
/// possible. A device that sends its <paramref name="PublicKey"/> is bound to that
/// key and gets no credential (local ADR 0058 §2).
/// </summary>
public sealed record RedeemPairingCodeCommand(string Code, string DeviceName, string? PublicKey = null);

/// <summary>
/// Trades a live code for a registration credential under the code's owner.
/// <para>
/// There is no per-code attempt counter, and that is a decision rather than an
/// omission. Codes are stored by hash, so a wrong guess hashes to nothing we
/// hold: there is no code to attribute the failure to and none to burn, and a
/// counter on the code somebody was actually aiming at could only ever be
/// incremented by somebody who already had it right. What limits guessing is
/// the search itself — thirty-one symbols over eight characters is about
/// 8.5 x 10^11 codes, against a window of ten minutes and a single-use code —
/// so a cap would add a field and a branch without adding a bound.
/// </para>
/// <para>
/// A per-IP rate limiter is the control that would help against a caller trying
/// this in bulk, and it is deliberately not in this slice: it belongs at the
/// edge, in front of every anonymous endpoint rather than inside one handler,
/// and it is not built yet.
/// </para>
/// </summary>
public sealed class RedeemPairingCodeCommandHandler(
    IPairingCodeStore codes,
    IDeviceRegistry devices,
    ICredentialHasher hasher,
    IRegistrationCredentialGenerator credentials,
    TimeProvider clock)
    : ICommandHandler<RedeemPairingCodeCommand, Result<DeviceRegistrationResponse>>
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
        RedeemPairingCodeCommand command,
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
