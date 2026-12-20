using System.Security.Cryptography;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.DomainModels;
using Backlog.Modules.Sync.Features;
using Backlog.Modules.Sync.Features.IssueDeviceToken;
using Backlog.Modules.Sync.Features.IssuePairingCode;
using Backlog.Modules.Sync.Features.RedeemPairingCode;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.Tests;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Sync.UnitTests;

/// <summary>
/// A device bound to a non-exportable key (local ADR 0093 §16), through the handlers:
/// it registers or pairs with its public key, gets no credential, and trades a signed
/// <c>private_key_jwt</c> assertion for its token. A credential device binds a key once
/// on its next token fetch and loses the credential.
/// </summary>
public sealed class DeviceKeyTests : IDisposable
{
    private readonly SyncModuleFixture _sync = new();
    private readonly DeviceSigningKey _key = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => _key.Dispose();

    [Fact]
    public async Task Registering_with_a_public_key_stores_the_key_and_mints_no_credential()
    {
        var result = Assert.IsType<Ok<DeviceRegistrationResponse>>((await _sync.Register.Handle(
            await _sync.Enrolled("Study desktop") with { PublicKey = _key.PublicKey }, Cancellation)).Value).Value;

        Assert.Null(result.Credential);

        var stored = await _sync.Devices.FindById(new DeviceId(result.DeviceId), Cancellation);
        Assert.NotNull(stored);
        Assert.Equal(_key.PublicKey, stored.PublicKey);
        Assert.Null(stored.CredentialHash);
    }

    [Fact]
    public async Task A_public_key_that_is_not_one_is_refused_before_the_enrolment_code_is_spent()
    {
        var enrolled = await _sync.Enrolled("Study desktop");

        var refused = Assert.IsType<Failure>((await _sync.Register.Handle(enrolled with { PublicKey = "not-a-key" }, Cancellation)).Value).Error;

        Assert.Equal(DevicePublicKey.KeyIsP256.Id, refused.Code);
        Assert.Equal(ErrorType.Validation, refused.Type);

        var retried = await _sync.Register.Handle(enrolled with { PublicKey = _key.PublicKey }, Cancellation);
        Assert.IsType<Ok<DeviceRegistrationResponse>>(retried.Value);
    }

    [Fact]
    public async Task A_key_on_another_curve_is_refused()
    {
        using var p384 = new DeviceSigningKey(ECCurve.NamedCurves.nistP384);

        var refused = Assert.IsType<Failure>((await _sync.Register.Handle(
            await _sync.Enrolled("Study desktop") with { PublicKey = p384.PublicKey }, Cancellation)).Value).Error;

        Assert.Equal(DevicePublicKey.KeyIsP256.Id, refused.Code);
    }

    [Fact]
    public async Task Pairing_with_a_public_key_stores_the_key_and_mints_no_credential()
    {
        var (scope, _) = await _sync.RegisterFirstDevice();
        var code = Assert.IsType<Ok<PairingCodeResponse>>((await _sync.IssueCode.Handle(new IssuePairingCodeCommand(scope), Cancellation)).Value).Value;

        var paired = Assert.IsType<Ok<DeviceRegistrationResponse>>((await _sync.Redeem.Handle(
            new RedeemPairingCodeCommand(code.Code, "Phone", _key.PublicKey), Cancellation)).Value).Value;

        Assert.Null(paired.Credential);

        var stored = await _sync.Devices.FindById(new DeviceId(paired.DeviceId), Cancellation);
        Assert.Equal(_key.PublicKey, stored!.PublicKey);
        Assert.Null(stored.CredentialHash);
        Assert.Equal(scope.DeviceId, stored.PairedBy);
    }

    [Fact]
    public async Task Pairing_with_a_public_key_that_is_not_one_leaves_the_code_unspent()
    {
        var (scope, _) = await _sync.RegisterFirstDevice();
        var code = Assert.IsType<Ok<PairingCodeResponse>>((await _sync.IssueCode.Handle(new IssuePairingCodeCommand(scope), Cancellation)).Value).Value;

        var refused = Assert.IsType<Failure>((await _sync.Redeem.Handle(
            new RedeemPairingCodeCommand(code.Code, "Phone", "AAAA"), Cancellation)).Value).Error;

        Assert.Equal(DevicePublicKey.KeyIsP256.Id, refused.Code);
        Assert.IsType<Ok<DeviceRegistrationResponse>>((await _sync.Redeem.Handle(
            new RedeemPairingCodeCommand(code.Code, "Phone", _key.PublicKey), Cancellation)).Value);
    }

    [Fact]
    public async Task A_valid_assertion_gets_a_token_naming_the_device()
    {
        var device = await RegisterKeyBound();

        var result = await _sync.IssueToken.Handle(Signed(device, _key.Assertion(device.Value, _sync.Clock.GetUtcNow())), Cancellation);

        Assert.IsType<Ok<DeviceTokenResponse>>(result.Value);
        Assert.Equal(device, Assert.Single(_sync.Tokens.Issued).DeviceId);
    }

    [Fact]
    public async Task The_same_assertion_works_once()
    {
        var device = await RegisterKeyBound();
        var assertion = _key.Assertion(device.Value, _sync.Clock.GetUtcNow());

        Assert.IsType<Ok<DeviceTokenResponse>>((await _sync.IssueToken.Handle(Signed(device, assertion), Cancellation)).Value);

        AssertInvalid(await _sync.IssueToken.Handle(Signed(device, assertion), Cancellation), IssueDeviceTokenCommandHandler.AssertionTakenOnce.Id);
    }

    [Fact]
    public async Task An_assertion_signed_by_another_key_is_refused()
    {
        var device = await RegisterKeyBound();
        using var other = new DeviceSigningKey();

        AssertInvalid(await _sync.IssueToken.Handle(Signed(device, other.Assertion(device.Value, _sync.Clock.GetUtcNow())), Cancellation), AssertionRefused);
    }

    [Fact]
    public async Task An_expired_assertion_is_refused_past_the_clock_skew()
    {
        var device = await RegisterKeyBound();
        var issuedAt = _sync.Clock.GetUtcNow();
        var assertion = _key.Assertion(device.Value, issuedAt, TimeSpan.FromMinutes(1));

        _sync.Clock.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromMinutes(2) + TimeSpan.FromSeconds(1));

        AssertInvalid(await _sync.IssueToken.Handle(Signed(device, assertion), Cancellation), AssertionRefused);
    }

    [Fact]
    public async Task An_assertion_just_past_its_expiry_is_taken_within_the_clock_skew()
    {
        var device = await RegisterKeyBound();
        var assertion = _key.Assertion(device.Value, _sync.Clock.GetUtcNow(), TimeSpan.FromMinutes(1));

        _sync.Clock.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(110));

        Assert.IsType<Ok<DeviceTokenResponse>>((await _sync.IssueToken.Handle(Signed(device, assertion), Cancellation)).Value);
    }

    [Fact]
    public async Task An_assertion_issued_in_the_future_is_refused()
    {
        var device = await RegisterKeyBound();

        AssertInvalid(await _sync.IssueToken.Handle(
            Signed(device, _key.Assertion(device.Value, _sync.Clock.GetUtcNow().AddMinutes(2).AddSeconds(1))), Cancellation), AssertionRefused);
    }

    [Fact]
    public async Task An_assertion_from_a_clock_ahead_within_the_skew_is_taken()
    {
        var device = await RegisterKeyBound();

        Assert.IsType<Ok<DeviceTokenResponse>>((await _sync.IssueToken.Handle(
            Signed(device, _key.Assertion(device.Value, _sync.Clock.GetUtcNow().AddSeconds(90))), Cancellation)).Value);
    }

    [Fact]
    public async Task A_replay_inside_the_clock_skew_after_expiry_is_still_refused()
    {
        var device = await RegisterKeyBound();
        var assertion = _key.Assertion(device.Value, _sync.Clock.GetUtcNow(), TimeSpan.FromMinutes(1));

        Assert.IsType<Ok<DeviceTokenResponse>>((await _sync.IssueToken.Handle(Signed(device, assertion), Cancellation)).Value);
        _sync.Clock.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(110));

        AssertInvalid(await _sync.IssueToken.Handle(Signed(device, assertion), Cancellation), IssueDeviceTokenCommandHandler.AssertionTakenOnce.Id);
    }

    [Fact]
    public async Task An_assertion_for_another_audience_is_refused()
    {
        var device = await RegisterKeyBound();

        AssertInvalid(await _sync.IssueToken.Handle(
            Signed(device, _key.Assertion(device.Value, _sync.Clock.GetUtcNow(), audience: "https://elsewhere.example/token")), Cancellation), AssertionRefused);
    }

    [Fact]
    public async Task An_assertion_living_longer_than_five_minutes_is_refused()
    {
        var device = await RegisterKeyBound();

        AssertInvalid(await _sync.IssueToken.Handle(
            Signed(device, _key.Assertion(device.Value, _sync.Clock.GetUtcNow(), TimeSpan.FromMinutes(6))), Cancellation), AssertionRefused);
    }

    [Fact]
    public async Task An_assertion_issued_by_another_device_is_refused()
    {
        var device = await RegisterKeyBound();

        AssertInvalid(await _sync.IssueToken.Handle(
            Signed(device, _key.Assertion(device.Value, _sync.Clock.GetUtcNow(), issuer: Guid.NewGuid())), Cancellation), AssertionRefused);
    }

    [Fact]
    public async Task An_assertion_naming_another_algorithm_is_refused()
    {
        var device = await RegisterKeyBound();

        AssertInvalid(await _sync.IssueToken.Handle(
            Signed(device, _key.Assertion(device.Value, _sync.Clock.GetUtcNow(), algorithm: "ES384")), Cancellation), AssertionRefused);
    }

    [Fact]
    public async Task An_assertion_of_another_type_is_refused()
    {
        var device = await RegisterKeyBound();
        var assertion = _key.Assertion(device.Value, _sync.Clock.GetUtcNow());

        AssertInvalid(await _sync.IssueToken.Handle(
            new IssueDeviceTokenCommand(device.Value, ClientAssertionType: "urn:example:other", ClientAssertion: assertion), Cancellation));
    }

    [Theory]
    [InlineData("")]
    [InlineData("a.b")]
    [InlineData("not.a.jwt")]
    [InlineData("e30.e30.")]
    public async Task Something_that_is_not_an_assertion_is_refused(string assertion)
    {
        var device = await RegisterKeyBound();

        AssertInvalid(await _sync.IssueToken.Handle(Signed(device, assertion), Cancellation), AssertionRefused);
    }

    [Fact]
    public async Task An_assertion_about_another_subject_is_refused()
    {
        var device = await RegisterKeyBound();

        AssertInvalid(await _sync.IssueToken.Handle(
            Signed(device, _key.Assertion(device.Value, _sync.Clock.GetUtcNow(), subject: Guid.NewGuid())), Cancellation), AssertionRefused);
    }

    [Fact]
    public async Task An_unsigned_assertion_naming_alg_none_is_refused()
    {
        var device = await RegisterKeyBound();

        AssertInvalid(await _sync.IssueToken.Handle(
            Signed(device, _key.Assertion(device.Value, _sync.Clock.GetUtcNow(), algorithm: "none", signed: false)), Cancellation), AssertionRefused);
    }

    [Fact]
    public async Task An_assertion_with_a_critical_header_is_refused()
    {
        var device = await RegisterKeyBound();

        AssertInvalid(await _sync.IssueToken.Handle(
            Signed(device, _key.Assertion(device.Value, _sync.Clock.GetUtcNow(), critical: true)), Cancellation), AssertionRefused);
    }

    [Fact]
    public async Task An_assertion_typed_as_something_other_than_a_jwt_is_refused()
    {
        var device = await RegisterKeyBound();

        AssertInvalid(await _sync.IssueToken.Handle(
            Signed(device, _key.Assertion(device.Value, _sync.Clock.GetUtcNow(), type: "at+jwt")), Cancellation), AssertionRefused);
    }

    [Fact]
    public async Task An_assertion_without_a_type_is_taken()
    {
        var device = await RegisterKeyBound();

        Assert.IsType<Ok<DeviceTokenResponse>>((await _sync.IssueToken.Handle(
            Signed(device, _key.Assertion(device.Value, _sync.Clock.GetUtcNow(), type: null)), Cancellation)).Value);
    }

    /// <summary>An <c>exp</c> at the very end of the calendar must be refused for its
    /// lifetime, not overflow the arithmetic into a 500.</summary>
    [Fact]
    public async Task An_assertion_expiring_at_the_end_of_time_is_refused()
    {
        var device = await RegisterKeyBound();

        AssertInvalid(await _sync.IssueToken.Handle(
            Signed(device, _key.Assertion(device.Value, _sync.Clock.GetUtcNow(), expiresAt: 253402300799)), Cancellation), AssertionRefused);
    }

    /// <summary>A forged assertion must not spend the id it carries: the replay table
    /// is written only after the signature holds, so the genuine one still works.</summary>
    [Fact]
    public async Task A_forged_assertion_does_not_spend_the_id_it_reuses()
    {
        var device = await RegisterKeyBound();
        using var forger = new DeviceSigningKey();

        AssertInvalid(await _sync.IssueToken.Handle(
            Signed(device, forger.Assertion(device.Value, _sync.Clock.GetUtcNow(), id: "shared-jti")), Cancellation), AssertionRefused);

        Assert.IsType<Ok<DeviceTokenResponse>>((await _sync.IssueToken.Handle(
            Signed(device, _key.Assertion(device.Value, _sync.Clock.GetUtcNow(), id: "shared-jti")), Cancellation)).Value);
    }

    [Fact]
    public async Task A_key_bound_device_has_no_credential_to_offer()
    {
        var device = await RegisterKeyBound();

        AssertInvalid(await _sync.IssueToken.Handle(new IssueDeviceTokenCommand(device.Value, "anything"), Cancellation));
    }

    [Fact]
    public async Task A_credential_device_cannot_sign_in_by_assertion()
    {
        var (scope, _) = await _sync.RegisterFirstDevice();

        AssertInvalid(await _sync.IssueToken.Handle(
            Signed(scope.DeviceId, _key.Assertion(scope.DeviceId.Value, _sync.Clock.GetUtcNow())), Cancellation), IssueDeviceTokenCommandHandler.KeyOrCredentialNeverBoth.Id);
    }

    [Fact]
    public async Task A_credential_with_a_stray_assertion_is_refused()
    {
        var (scope, credential) = await _sync.RegisterFirstDevice();

        AssertInvalid(await _sync.IssueToken.Handle(
            new IssueDeviceTokenCommand(
                scope.DeviceId.Value,
                credential,
                SyncAssertion.ClientAssertionType,
                _key.Assertion(scope.DeviceId.Value, _sync.Clock.GetUtcNow())),
            Cancellation),
            IssueDeviceTokenCommandHandler.KeyOrCredentialNeverBoth.Id);
    }

    [Fact]
    public async Task A_credential_device_binds_its_key_once_and_its_credential_stops_working()
    {
        var (scope, credential) = await _sync.RegisterFirstDevice();
        var device = scope.DeviceId;

        var migrated = await _sync.IssueToken.Handle(Migration(device, credential, _key), Cancellation);

        Assert.IsType<Ok<DeviceTokenResponse>>(migrated.Value);
        var stored = await _sync.Devices.FindById(device, Cancellation);
        Assert.Equal(_key.PublicKey, stored!.PublicKey);
        Assert.Null(stored.CredentialHash);

        AssertInvalid(await _sync.IssueToken.Handle(new IssueDeviceTokenCommand(device.Value, credential), Cancellation));

        using var other = new DeviceSigningKey();
        AssertInvalid(await _sync.IssueToken.Handle(Migration(device, credential, other), Cancellation), AssertionRefused);

        Assert.IsType<Ok<DeviceTokenResponse>>((await _sync.IssueToken.Handle(
            Signed(device, _key.Assertion(device.Value, _sync.Clock.GetUtcNow())), Cancellation)).Value);
    }

    /// <summary>Knowing the credential is not knowing the key: a migration that does
    /// not prove possession of the key it offers would let whoever read the
    /// credential bind a key of their own and lock the device out.</summary>
    [Fact]
    public async Task A_migration_without_an_assertion_binds_nothing()
    {
        var (scope, credential) = await _sync.RegisterFirstDevice();

        AssertInvalid(await _sync.IssueToken.Handle(
            new IssueDeviceTokenCommand(scope.DeviceId.Value, credential, PublicKey: _key.PublicKey), Cancellation));

        await AssertCredentialStillWorks(scope.DeviceId, credential);
    }

    [Fact]
    public async Task A_migration_whose_assertion_another_key_signed_binds_nothing()
    {
        var (scope, credential) = await _sync.RegisterFirstDevice();
        using var other = new DeviceSigningKey();

        AssertInvalid(await _sync.IssueToken.Handle(
            new IssueDeviceTokenCommand(
                scope.DeviceId.Value,
                credential,
                SyncAssertion.ClientAssertionType,
                other.Assertion(scope.DeviceId.Value, _sync.Clock.GetUtcNow()),
                _key.PublicKey),
            Cancellation), AssertionRefused);

        await AssertCredentialStillWorks(scope.DeviceId, credential);
    }

    [Fact]
    public async Task A_migration_whose_assertion_names_another_subject_binds_nothing()
    {
        var (scope, credential) = await _sync.RegisterFirstDevice();

        AssertInvalid(await _sync.IssueToken.Handle(
            new IssueDeviceTokenCommand(
                scope.DeviceId.Value,
                credential,
                SyncAssertion.ClientAssertionType,
                _key.Assertion(scope.DeviceId.Value, _sync.Clock.GetUtcNow(), subject: Guid.NewGuid()),
                _key.PublicKey),
            Cancellation), AssertionRefused);

        await AssertCredentialStillWorks(scope.DeviceId, credential);
    }

    [Fact]
    public async Task A_migration_spends_its_assertion()
    {
        var (scope, credential) = await _sync.RegisterFirstDevice();
        var migration = Migration(scope.DeviceId, credential, _key);

        Assert.IsType<Ok<DeviceTokenResponse>>((await _sync.IssueToken.Handle(migration, Cancellation)).Value);

        AssertInvalid(await _sync.IssueToken.Handle(Signed(scope.DeviceId, migration.ClientAssertion!), Cancellation), IssueDeviceTokenCommandHandler.AssertionTakenOnce.Id);
    }

    [Fact]
    public async Task A_migration_with_a_key_that_is_not_one_keeps_the_credential()
    {
        var (scope, credential) = await _sync.RegisterFirstDevice();

        var refused = Assert.IsType<Failure>((await _sync.IssueToken.Handle(
            Migration(scope.DeviceId, credential, _key) with { PublicKey = "not-a-key" }, Cancellation)).Value).Error;

        Assert.Equal(DevicePublicKey.KeyIsP256.Id, refused.Code);
        await AssertCredentialStillWorks(scope.DeviceId, credential);
    }

    [Fact]
    public async Task A_migration_with_a_wrong_credential_binds_nothing()
    {
        var (scope, credential) = await _sync.RegisterFirstDevice();

        AssertInvalid(await _sync.IssueToken.Handle(Migration(scope.DeviceId, "wrong", _key), Cancellation), CredentialRefused);

        Assert.Null((await _sync.Devices.FindById(scope.DeviceId, Cancellation))!.PublicKey);
        await AssertCredentialStillWorks(scope.DeviceId, credential);
    }

    /// <summary>Two migrations racing on one device: the store lets one bind, and the
    /// other, whose credential was good when it was read, must not get a token.</summary>
    [Fact]
    public async Task A_migration_that_loses_the_race_to_bind_is_refused()
    {
        var (scope, credential) = await _sync.RegisterFirstDevice();
        var handler = new IssueDeviceTokenCommandHandler(
            new LosingBindRegistry(_sync.Devices),
            _sync.Hasher,
            _sync.Tokens,
            new EcdsaDeviceAssertionVerifier(_sync.Clock),
            _sync.Replays,
            NullLogger<IssueDeviceTokenCommandHandler>.Instance);

        AssertInvalid(await handler.Handle(Migration(scope.DeviceId, credential, _key), Cancellation), IssueDeviceTokenCommandHandler.KeyOrCredentialNeverBoth.Id);
        Assert.Empty(_sync.Tokens.Issued);
    }

    /// <summary>The replay store is the only thing that knows whether an assertion was
    /// already taken, so when it cannot answer the mint is refused with its coded fault
    /// rather than taken unchecked (inherited ADR 0004).</summary>
    [Fact]
    public async Task A_replay_store_that_cannot_answer_mints_no_token()
    {
        var device = await RegisterKeyBound();
        var handler = new IssueDeviceTokenCommandHandler(
            _sync.Devices,
            _sync.Hasher,
            _sync.Tokens,
            new EcdsaDeviceAssertionVerifier(_sync.Clock),
            new UnreachableReplays(),
            NullLogger<IssueDeviceTokenCommandHandler>.Instance);

        var fault = await Assert.ThrowsAsync<SyncReplicaException>(
            () => handler.Handle(Signed(device, _key.Assertion(device.Value, _sync.Clock.GetUtcNow())), Cancellation));

        Assert.Equal(SyncErrorCodes.ReplicaUnavailable, fault.Code);
        Assert.Empty(_sync.Tokens.Issued);
    }

    private async Task<DeviceId> RegisterKeyBound()
    {
        var result = Assert.IsType<Ok<DeviceRegistrationResponse>>((await _sync.Register.Handle(
            await _sync.Enrolled("Study desktop") with { PublicKey = _key.PublicKey }, Cancellation)).Value).Value;
        return new DeviceId(result.DeviceId);
    }

    private IssueDeviceTokenCommand Migration(DeviceId device, string credential, DeviceSigningKey key) =>
        new(
            device.Value,
            credential,
            SyncAssertion.ClientAssertionType,
            key.Assertion(device.Value, _sync.Clock.GetUtcNow()),
            key.PublicKey);

    private async Task AssertCredentialStillWorks(DeviceId device, string credential) =>
        Assert.IsType<Ok<DeviceTokenResponse>>((await _sync.IssueToken.Handle(new IssueDeviceTokenCommand(device.Value, credential), Cancellation)).Value);

    private static IssueDeviceTokenCommand Signed(DeviceId device, string assertion) =>
        new(device.Value, ClientAssertionType: SyncAssertion.ClientAssertionType, ClientAssertion: assertion);

    /// <summary>The credential refusal, under <paramref name="code"/>: the published code where
    /// no rule refused, the rule's id where one did (local ADR 0079 §3), with the same words and
    /// type either way, so the caller learns nothing about which check failed.</summary>
    /// <summary>An assertion refused by the rule that judges it, coded by that rule's id.</summary>
    private static readonly string AssertionRefused = EcdsaDeviceAssertionVerifier.AssertionIsEs256FromItsDevice.Id;

    /// <summary>A credential refused by the constant-time comparison's rule, coded by its id.</summary>
    private static readonly string CredentialRefused = Sha256CredentialHasher.SecretComparedInConstantTime.Id;

    private static void AssertInvalid<T>(Result<T> result, string code = SyncErrorCodes.DeviceCredentialInvalid)
    {
        var refused = Assert.IsType<Failure>(result.Value).Error;
        Assert.Equal(code, refused.Code);
        Assert.Equal("That device id and credential do not match a registered device.", refused.Message);
        Assert.Equal(ErrorType.Failure, refused.Type);
    }

    /// <summary>A replay store whose backing store is not reachable.</summary>
    private sealed class UnreachableReplays : IAssertionReplayCache
    {
        public Task<bool> TryAdd(DeviceId deviceId, string assertionId, DateTimeOffset acceptableUntil, CancellationToken cancellationToken = default) =>
            throw new SyncReplicaException(SyncErrorCodes.ReplicaUnavailable, "The assertion replay store is not available yet. Try again shortly.");
    }

    /// <summary>The registry as a racing migration sees it: the device reads unbound,
    /// and the binding fails because another got there between the read and the write.</summary>
    private sealed class LosingBindRegistry(IDeviceRegistry inner) : IDeviceRegistry
    {
        public Task Add(Device device, CancellationToken cancellationToken = default) => inner.Add(device, cancellationToken);

        public Task<Device?> FindById(DeviceId id, CancellationToken cancellationToken = default) => inner.FindById(id, cancellationToken);

        public Task<int> CountByOwner(OwnerId ownerId, CancellationToken cancellationToken = default) => inner.CountByOwner(ownerId, cancellationToken);

        public Task<bool> OwnerExists(OwnerId ownerId, CancellationToken cancellationToken = default) => inner.OwnerExists(ownerId, cancellationToken);

        public Task<bool> AnyOutside(OwnerId ownerId, CancellationToken cancellationToken = default) => inner.AnyOutside(ownerId, cancellationToken);

        public Task<IReadOnlyList<Device>> ListByOwner(OwnerId ownerId, CancellationToken cancellationToken = default) => inner.ListByOwner(ownerId, cancellationToken);

        public Task<bool> BindKey(DeviceId id, string publicKey, CancellationToken cancellationToken = default) => Task.FromResult(false);

        public Task<bool> Remove(OwnerId ownerId, DeviceId id, CancellationToken cancellationToken = default) => inner.Remove(ownerId, id, cancellationToken);
    }
}
