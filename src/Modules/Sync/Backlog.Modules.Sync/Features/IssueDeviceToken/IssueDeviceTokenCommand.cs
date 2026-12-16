using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.DomainModels;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;
using JSdotNet.Domain.Rules;
using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Sync.Features.IssueDeviceToken;

/// <summary>
/// The exchange that happens on every sync: proof that the caller is the device,
/// in return for a token that is good for half an hour. The proof is a signed
/// <paramref name="ClientAssertion"/> from a device bound to a key (local ADR 0058
/// §2), or the <paramref name="Credential"/> of a device that is not. A credential
/// device migrates by sending all of them: its credential, the
/// <paramref name="PublicKey"/> to bind, and an assertion that key signed.
/// </summary>
public sealed record IssueDeviceTokenCommand(
    Guid DeviceId,
    string? Credential = null,
    string? ClientAssertionType = null,
    string? ClientAssertion = null,
    string? PublicKey = null);

/// <summary>
/// Checks the presented proof against the device on file and mints a token naming
/// the device's owner.
/// <para>
/// A device bound to a key is taken only on an assertion its key signed, once per
/// assertion id; its credential path is closed. A device on a credential is taken
/// on its credential alone. A public key offered beside a correct credential binds
/// only with an assertion that key signed — the same checks and the same replay
/// rule as a bound device's — so the caller proves it holds the key and not just
/// the credential; the binding drops the credential hash, happens once, and the
/// same credential is refused from then on.
/// </para>
/// <para>
/// An unknown device and a wrong proof come back as the same error on purpose.
/// They are the same event — a caller failed to authenticate — and answering them
/// differently would let somebody enumerate which device ids exist without holding
/// a credential for any of them. The two are not indistinguishable in every
/// respect: the lookup short-circuits before the hash comparison, so an unknown id
/// is answered slightly sooner. Closing that timing gap would mean hashing against
/// a decoy, which is not worth its own code path for a device id that is a v7 GUID
/// nobody can guess anyway. The one answer that differs is a malformed key on a
/// correct credential, and only a caller holding the credential can see it.
/// </para>
/// </summary>
public sealed partial class IssueDeviceTokenCommandHandler(
    IDeviceRegistry devices,
    ICredentialHasher hasher,
    IDeviceTokenIssuer tokens,
    IDeviceAssertionVerifier assertions,
    IAssertionReplayCache replays,
    ILogger<IssueDeviceTokenCommandHandler> log)
    : ICommandHandler<IssueDeviceTokenCommand, Result<DeviceTokenResponse>>
{
    /// <summary>
    /// A device holds a key or a credential, never both (local ADR 0079;
    /// <c>.devbook/domain/sync/domain.invariants.md</c>): a device on a credential is taken on the
    /// credential alone, with no assertion beside it, and a binding that lost the race to
    /// another one leaves the credential refused. The handler answers a violation with the
    /// credential refusal's message under this rule's id, which the sync edge publishes as
    /// <see cref="SyncErrorCodes.DeviceCredentialInvalid"/>, the code the clients already read.
    /// </summary>
    public static readonly Guard<(string? ClientAssertionType, string? ClientAssertion, bool KeyBoundHere)> KeyOrCredentialNeverBoth =
        Rule.Guard<(string? ClientAssertionType, string? ClientAssertion, bool KeyBoundHere)>(
            "sync.device.key-or-credential-never-both",
            proof => proof.ClientAssertionType is null && proof.ClientAssertion is null && proof.KeyBoundHere,
            "A device on a credential is taken on its credential alone, and binds a key once.");

    /// <summary>
    /// An assertion is taken once (local ADR 0079; <c>.devbook/domain/sync/domain.invariants.md</c>):
    /// its id is spent in <see cref="IAssertionReplayCache.TryAdd"/> before a token is minted,
    /// and an id already spent is refused under this rule's id, which the sync edge publishes as
    /// <see cref="SyncErrorCodes.DeviceCredentialInvalid"/>.
    /// </summary>
    public static readonly Guard<bool> AssertionTakenOnce = Rule.Guard<bool>(
        "sync.device.assertion-taken-once",
        spentHere => spentHere,
        "That assertion was already taken.");

    private const string CredentialRefused = "That device id and credential do not match a registered device.";

    private static Error CredentialInvalid => new(SyncErrorCodes.DeviceCredentialInvalid, CredentialRefused);

    /// <summary>The credential refusal a rule made: the same words and type, coded by the rule's
    /// id (local ADR 0079 §3), so the caller learns nothing more than from any other
    /// refusal here.</summary>
    private static Error RefusedBy<T>(Guard<T> rule) => new(rule.Id, CredentialRefused);

    /// <summary>The same, for a refusal a collaborator's rule made and coded by its id.</summary>
    private static Error RefusedBy(Error refused) => new(refused.Code, CredentialRefused);

    public async Task<Result<DeviceTokenResponse>> Handle(
        IssueDeviceTokenCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var device = await devices.FindById(new DeviceId(command.DeviceId), cancellationToken);

        if (device is null)
        {
            return CredentialInvalid;
        }

        var proven = device.PublicKey is { } bound
            ? await ByAssertion(command, device.Id, bound, cancellationToken)
            : command.PublicKey is not null
                ? await ByMigration(command, device, cancellationToken)
                : ByCredential(command, device);

        if (proven is Failure failure)
        {
            return failure;
        }

        var token = tokens.Issue(new OwnerScope(device.OwnerId, device.Id));

        return new DeviceTokenResponse(token.AccessToken, token.ExpiresAt);
    }

    /// <summary>An assertion <paramref name="publicKey"/> signed for this device,
    /// spent here so it cannot be taken again.</summary>
    private async Task<Result> ByAssertion(
        IssueDeviceTokenCommand command,
        DeviceId deviceId,
        string publicKey,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(command.ClientAssertionType, SyncAssertion.ClientAssertionType, StringComparison.Ordinal))
        {
            return Result.Failure(CredentialInvalid);
        }

        return assertions.Verify(command.ClientAssertion ?? string.Empty, deviceId, publicKey) switch
        {
            Ok<VerifiedAssertion>(var verified) => await SpendAsync(verified),
            Failure { Error: var refused } => Result.Failure(RefusedBy(refused)),
        };

        async Task<Result> SpendAsync(VerifiedAssertion verified)
        {
            if (!AssertionTakenOnce.Check(await replays.TryAdd(deviceId, verified.Id, verified.AcceptableUntil, cancellationToken)))
            {
                LogReplayed(log, deviceId.Value);
                return Result.Failure(RefusedBy(AssertionTakenOnce));
            }

            return Result.Success();
        }
    }

    /// <summary>The credential, and nothing else: an assertion beside it is a
    /// request this path does not understand, and is refused rather than ignored.</summary>
    private Result ByCredential(IssueDeviceTokenCommand command, Device device)
    {
        if (!KeyOrCredentialNeverBoth.Check((command.ClientAssertionType, command.ClientAssertion, KeyBoundHere: true)))
        {
            return Result.Failure(RefusedBy(KeyOrCredentialNeverBoth));
        }

        return CredentialRefusal(command, device) is { } refused
            ? Result.Failure(refused)
            : Result.Success();
    }

    /// <summary>The credential, then the offered key, then an assertion that key
    /// signed; only then the binding.</summary>
    private async Task<Result> ByMigration(IssueDeviceTokenCommand command, Device device, CancellationToken cancellationToken)
    {
        if (CredentialRefusal(command, device) is { } refused)
        {
            return Result.Failure(refused);
        }

        var validated = DevicePublicKey.Validate(command.PublicKey!);
        return validated switch
        {
            Ok<string>(var key) => await BindAsync(key),
            Failure failure => failure,
        };

        async Task<Result> BindAsync(string key)
        {
            var possession = await ByAssertion(command, device.Id, key, cancellationToken);
            if (possession is Failure)
            {
                return possession;
            }

            // False only when another fetch bound a key first: that one migrated, and
            // this credential is no longer good.
            if (!KeyOrCredentialNeverBoth.Check((null, null, await devices.BindKey(device.Id, key, cancellationToken))))
            {
                return Result.Failure(RefusedBy(KeyOrCredentialNeverBoth));
            }

            LogKeyBound(log, device.Id.Value);
            return Result.Success();
        }
    }

    /// <summary>Why the presented credential is not the device's, or null when it is: a device
    /// with no credential on file refuses every one, and one that does not match is refused by
    /// the constant-time comparison's rule (<see cref="Sha256CredentialHasher.SecretComparedInConstantTime"/>).</summary>
    private Error? CredentialRefusal(IssueDeviceTokenCommand command, Device device)
    {
        if (device.CredentialHash is not { Length: > 0 } hash)
        {
            return CredentialInvalid;
        }

        return hasher.Matches(command.Credential ?? string.Empty, hash)
            ? null
            : RefusedBy(Sha256CredentialHasher.SecretComparedInConstantTime);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Device {DeviceId} bound its key and retired its registration credential.")]
    private static partial void LogKeyBound(ILogger logger, Guid deviceId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A spent assertion was replayed for device {DeviceId}.")]
    private static partial void LogReplayed(ILogger logger, Guid deviceId);
}
