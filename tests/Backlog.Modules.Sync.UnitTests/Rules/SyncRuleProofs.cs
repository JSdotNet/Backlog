using System.Security.Cryptography;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Sync.DomainModels;
using Backlog.Modules.Sync.Features;
using Backlog.Modules.Sync.Features.CaptureInboxItem;
using Backlog.Modules.Sync.Features.Connector;
using Backlog.Modules.Sync.Features.Enrolment;
using Backlog.Modules.Sync.Features.IssueDeviceToken;
using Backlog.Modules.Sync.Features.IssuePairingCode;
using Backlog.Modules.Sync.Features.RedeemPairingCode;
using Backlog.Modules.Sync.Services;
using JSdotNet.Domain.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sync.UnitTests.Rules;

/// <summary>
/// One proving test per Sync rule the module declares (local ADR 0079 §4). Each
/// <c>[ProofFact]</c> runs twice: as written, and with its rule knocked out, where it has to fail
/// on an assertion for the rule to read PROVEN. The id is the invariant chapter's <c>rule:</c> in
/// <c>.devbook/domain/sync/domain.invariants.md</c>. The rules the sync service holds at its edge
/// are proved in <c>Backlog.Modules.Sync.Api.UnitTests</c>.
/// </summary>
public sealed class SyncRuleProofs : IDisposable
{
    private static readonly OwnerScope Phone = new(OwnerId.New(), DeviceId.New());

    private readonly SyncModuleFixture _sync = new();
    private readonly ConnectorFixture _connector = new();
    private readonly DeviceSigningKey _key = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => _key.Dispose();

    [ProofFact("sync.device.secret-compared-in-constant-time")]
    public void A_credential_that_is_not_the_one_on_file_does_not_match()
    {
        var hasher = new Sha256CredentialHasher();

        Assert.False(hasher.Matches("not-the-credential", hasher.Hash("the-credential")));
        Assert.True(hasher.Matches("the-credential", hasher.Hash("the-credential")));
    }

    [ProofFact("sync.device.has-a-name")]
    public void A_blank_name_is_refused()
    {
        var result = DeviceName.Validate("   ");

        Assert.Equal(DeviceName.DeviceHasAName.Id, Assert.IsType<Failure>(result.Value).Error.Code);
    }

    [ProofFact("sync.device.key-or-credential-never-both")]
    public async Task A_credential_with_an_assertion_beside_it_gets_no_token()
    {
        var (scope, credential) = await _sync.RegisterFirstDevice();

        var result = await _sync.IssueToken.Handle(
            new IssueDeviceTokenCommand(
                scope.DeviceId.Value,
                credential,
                SyncAssertion.ClientAssertionType,
                _key.Assertion(scope.DeviceId.Value, _sync.Clock.GetUtcNow())),
            Cancellation);

        Assert.Equal(IssueDeviceTokenCommandHandler.KeyOrCredentialNeverBoth.Id, Assert.IsType<Failure>(result.Value).Error.Code);
        Assert.Empty(_sync.Tokens.Issued);
    }

    [ProofFact("sync.device.key-is-p256")]
    public async Task A_key_on_another_curve_is_refused_at_registration()
    {
        using var p384 = new DeviceSigningKey(ECCurve.NamedCurves.nistP384);

        var result = await _sync.Register.Handle(
            await _sync.Enrolled("Study desktop") with { PublicKey = p384.PublicKey }, Cancellation);

        Assert.Equal(DevicePublicKey.KeyIsP256.Id, Assert.IsType<Failure>(result.Value).Error.Code);
    }

    [ProofFact("sync.device.assertion-is-es256-from-its-device")]
    public async Task An_assertion_for_another_audience_gets_no_token()
    {
        var device = await RegisterKeyBound();

        var result = await _sync.IssueToken.Handle(
            Signed(device, _key.Assertion(device.Value, _sync.Clock.GetUtcNow(), audience: "https://elsewhere.example/token")),
            Cancellation);

        Assert.Equal(EcdsaDeviceAssertionVerifier.AssertionIsEs256FromItsDevice.Id, Assert.IsType<Failure>(result.Value).Error.Code);
        Assert.Empty(_sync.Tokens.Issued);
    }

    [ProofFact("sync.device.assertion-taken-once")]
    public async Task The_same_assertion_gets_a_token_once()
    {
        var device = await RegisterKeyBound();
        var assertion = _key.Assertion(device.Value, _sync.Clock.GetUtcNow());

        Assert.IsType<Ok<DeviceTokenResponse>>((await _sync.IssueToken.Handle(Signed(device, assertion), Cancellation)).Value);
        var replay = await _sync.IssueToken.Handle(Signed(device, assertion), Cancellation);

        Assert.Equal(IssueDeviceTokenCommandHandler.AssertionTakenOnce.Id, Assert.IsType<Failure>(replay.Value).Error.Code);
        Assert.Single(_sync.Tokens.Issued);
    }

    [ProofFact("sync.pairing-code.burned-before-device-added")]
    public async Task A_second_redemption_of_one_code_adds_no_device()
    {
        var (scope, _) = await _sync.RegisterFirstDevice();
        var issued = Assert.IsType<Ok<PairingCodeResponse>>(
            (await _sync.IssueCode.Handle(new IssuePairingCodeCommand(scope), Cancellation)).Value).Value;
        Assert.IsType<Ok<DeviceRegistrationResponse>>(
            (await _sync.Redeem.Handle(new RedeemPairingCodeCommand(issued.Code, "Phone"), Cancellation)).Value);

        var second = await _sync.Redeem.Handle(new RedeemPairingCodeCommand(issued.Code, "Tablet"), Cancellation);

        Assert.Equal(RedeemPairingCodeCommandHandler.CodeBurnedBeforeDeviceAdded.Id, Assert.IsType<Failure>(second.Value).Error.Code);
        Assert.Equal(2, await _sync.Devices.CountByOwner(scope.OwnerId, Cancellation));
    }

    [ProofFact("sync.connector-client.generation-outlives-nothing-earlier")]
    public async Task A_code_issued_before_a_new_secret_buys_no_token()
    {
        await _connector.Secret();
        var verifier = EnrolmentPkce.CreateVerifier();
        var code = await _connector.AuthorizationCode(verifier);
        var fresh = await _connector.Secret();

        var result = await _connector.Exchange.Handle(
            new ExchangeAuthorizationCodeCommand(ConnectorFixture.Credentials(fresh), code, ConnectorSettings.DefaultRedirectUri, verifier),
            Cancellation);

        Assert.Equal(ConnectorClient.GenerationOutlivesNothingEarlier.Id, Assert.IsType<Failure>(result.Value).Error.Code);
        Assert.Empty(_connector.Tokens.Issued);
    }

    [ProofFact("sync.connector-authorization.code-works-once")]
    public async Task A_code_traded_a_second_time_buys_no_token()
    {
        var secret = await _connector.Secret();
        var verifier = EnrolmentPkce.CreateVerifier();
        var code = await _connector.AuthorizationCode(verifier);
        var exchange = new ExchangeAuthorizationCodeCommand(
            ConnectorFixture.Credentials(secret), code, ConnectorSettings.DefaultRedirectUri, verifier);
        Assert.IsType<Ok<ConnectorTokenResponse>>((await _connector.Exchange.Handle(exchange, Cancellation)).Value);

        var reuse = await _connector.Exchange.Handle(exchange, Cancellation);

        Assert.Equal(ExchangeAuthorizationCodeCommandHandler.CodeWorksOnce.Id, Assert.IsType<Failure>(reuse.Value).Error.Code);
        Assert.Single(_connector.Tokens.Issued);
    }

    [ProofFact("sync.connector-refresh-token.spent-token-revokes-family")]
    public async Task A_rotated_refresh_token_presented_again_mints_nothing_and_kills_its_replacement()
    {
        var secret = await _connector.Secret();
        var first = Assert.IsType<Ok<ConnectorTokenResponse>>((await _connector.Exchanged(secret)).Value).Value;
        var rotated = Assert.IsType<Ok<ConnectorTokenResponse>>((await _connector.Refresh.Handle(
            new RefreshConnectorTokenCommand(ConnectorFixture.Credentials(secret), first.RefreshToken, null), Cancellation)).Value).Value;

        var replay = await _connector.Refresh.Handle(
            new RefreshConnectorTokenCommand(ConnectorFixture.Credentials(secret), first.RefreshToken, null), Cancellation);
        var replacement = await _connector.Refresh.Handle(
            new RefreshConnectorTokenCommand(ConnectorFixture.Credentials(secret), rotated.RefreshToken, null), Cancellation);

        Assert.Equal(ConnectorRefreshToken.SpentTokenRevokesFamily.Id, Assert.IsType<Failure>(replay.Value).Error.Code);
        Assert.Equal(ConnectorRefreshToken.SpentTokenRevokesFamily.Id, Assert.IsType<Failure>(replacement.Value).Error.Code);
    }

    [ProofFact("sync.change-precedence.later-stamp-wins")]
    public async Task An_older_copy_pushed_after_a_later_one_does_not_replace_it()
    {
        var replica = new InMemoryTaskReplica();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
        var captured = Assert.IsType<Ok<CaptureOutcome>>((await new CaptureInboxItemCommandHandler(replica, new InMemoryAttachmentStore(), clock)
            .Handle(new CaptureInboxItemCommand(Phone, "Call the dentist", "phone"), Cancellation)).Value).Value;
        var held = (await replica.Find(Phone.OwnerId, captured.Item.Id, Cancellation))!.Change;
        var echo = held with { UpdatedAt = held.UpdatedAt.AddHours(-1), Task = held.Task with { Title = "Call the doctor" } };

        var accepted = await replica.Upsert(Phone, [echo], Cancellation);

        Assert.Equal(0, accepted);
        Assert.Equal("Call the dentist", (await replica.Find(Phone.OwnerId, captured.Item.Id, Cancellation))!.Change.Task.Title);
    }

    [ProofFact("sync.change-precedence.devbook-subject-later-stamp-wins-alone")]
    public async Task An_older_subject_state_pushed_after_a_later_one_does_not_replace_it()
    {
        var replica = new InMemoryDevbookSubjectReplica();
        var id = Guid.CreateVersion7();
        var identified = new DateTimeOffset(2026, 10, 29, 9, 0, 0, TimeSpan.Zero);
        var planned = identified.AddDays(1);
        await replica.Upsert(Phone, [Debt(id, identified, "identified")], Cancellation);
        await replica.Upsert(Phone, [Debt(id, planned, "planned")], Cancellation);

        var accepted = await replica.Upsert(Phone, [Debt(id, identified, "identified")], Cancellation);

        Assert.Equal(0, accepted);
    }

    private async Task<DeviceId> RegisterKeyBound()
    {
        var result = Assert.IsType<Ok<DeviceRegistrationResponse>>((await _sync.Register.Handle(
            await _sync.Enrolled("Study desktop") with { PublicKey = _key.PublicKey }, Cancellation)).Value).Value;
        return new DeviceId(result.DeviceId);
    }

    private static IssueDeviceTokenCommand Signed(DeviceId device, string assertion) =>
        new(device.Value, ClientAssertionType: SyncAssertion.ClientAssertionType, ClientAssertion: assertion);

    private static DevbookSubjectChange Debt(Guid id, DateTimeOffset updatedAt, string state) =>
        new(id, updatedAt, new DevbookSubjectPayload("JSdotNet/Backlog", "debt", ".devbook/arc42/tdr/0003-paging.md", null, state, "DEV-TOWER", updatedAt));
}
