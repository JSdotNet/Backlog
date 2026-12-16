using System.Reflection;
using System.Text.Json;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Api.Endpoints;
using Backlog.Modules.Sync.Api.Security;
using Backlog.Modules.Sync.DomainModels;
using Backlog.Modules.Sync.Features.CaptureInboxItem;
using Backlog.Modules.Sync.Features.Connector;
using Backlog.Modules.Sync.Features.EditCapture;
using Backlog.Modules.Sync.Features.IssueDeviceToken;
using Backlog.Modules.Sync.Features.RedeemPairingCode;
using Backlog.Modules.Sync.Features.StoreAttachment;
using Backlog.Modules.Sync.Services;
using JSdotNet.Domain.Rules;
using JSdotNet.Domain.Testing;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Sync.Api.UnitTests;

/// <summary>
/// The one mapping from a rule id to the code the sync service publishes (local ADR 0079 §3):
/// every rule whose refusal reaches an edge maps to the code the clients already read, no
/// published code is touched, and a rule-coded error renders the problem body its published
/// code always did. The endpoint tests prove the same answers end to end.
/// </summary>
public sealed class SyncPublishedCodesTests : IDisposable
{
    private readonly SyncServiceFactory _service = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>The rules that only ever answer yes or no to their caller — which version wins —
    /// and are answered under a code no rule owns, because the same refusal covers checks that
    /// are not theirs. Their ids never reach an edge.</summary>
    private static readonly HashSet<string> CheckedOnly =
    [
        "capture.capture.tombstone-is-final",
        "sync.change-precedence.later-stamp-wins",
        "sync.change-precedence.devbook-subject-later-stamp-wins-alone",
    ];

    private static readonly (string RuleId, string? Field, string Published)[] Mappings =
    [
        (CaptureInboxItemCommandHandler.AttachmentsNamedAreStored.Id, null, SyncErrorCodes.CaptureAttachmentMissing),
        (EditCaptureCommandHandler.EditChangesOnlyAWaitingCapture.Id, null, SyncErrorCodes.InboxItemNotFound),
        (StoreAttachmentCommandHandler.StoredBytesMatchTheirDigest.Id, null, SyncErrorCodes.AttachmentInvalid),
        (InboxEndpoints.PersonTravelsAsItsOneNameTag.Id, null, SyncErrorCodes.CaptureInvalid),
        ("sync.device.has-a-name", null, SyncErrorCodes.DeviceNameRequired),
        ("sync.device.key-is-p256", null, SyncErrorCodes.DevicePublicKeyInvalid),
        (IssueDeviceTokenCommandHandler.KeyOrCredentialNeverBoth.Id, null, SyncErrorCodes.DeviceCredentialInvalid),
        (IssueDeviceTokenCommandHandler.AssertionTakenOnce.Id, null, SyncErrorCodes.DeviceCredentialInvalid),
        (EcdsaDeviceAssertionVerifier.AssertionIsEs256FromItsDevice.Id, null, SyncErrorCodes.DeviceCredentialInvalid),
        (Sha256CredentialHasher.SecretComparedInConstantTime.Id, null, SyncErrorCodes.DeviceCredentialInvalid),
        (Sha256CredentialHasher.SecretComparedInConstantTime.Id, SyncPublishedCodes.CursorField, SyncErrorCodes.SyncCursorMalformed),
        (RedeemPairingCodeCommandHandler.CodeBurnedBeforeDeviceAdded.Id, null, SyncErrorCodes.PairingCodeUsed),
        (HmacSyncCursorCodec.CursorCarriesItsOwner.Id, null, SyncErrorCodes.SyncCursorNotYours),
        (DevbookSubjectSyncEndpoints.StateTheServiceWouldStore.Id, "subjects", SyncErrorCodes.DevbookSubjectInvalid),
        (SyncRequestLimits.PushOverTheCapRefusedWhole.Id, "tasks", SyncErrorCodes.PushBatchTooLarge),
        (SyncRequestLimits.PushOverTheCapRefusedWhole.Id, "sessions", SyncErrorCodes.SessionBatchTooLarge),
        (SyncRequestLimits.PushOverTheCapRefusedWhole.Id, "annotations", SyncErrorCodes.AnnotationBatchTooLarge),
        (SyncRequestLimits.PushOverTheCapRefusedWhole.Id, "subjects", SyncErrorCodes.DevbookSubjectBatchTooLarge),
        (ExchangeAuthorizationCodeCommandHandler.CodeWorksOnce.Id, null, OAuthErrors.InvalidGrant),
        (ConnectorRefreshToken.SpentTokenRevokesFamily.Id, null, OAuthErrors.InvalidGrant),
        (ConnectorClient.GenerationOutlivesNothingEarlier.Id, null, OAuthErrors.InvalidGrant),
    ];

    public static TheoryData<string, string?, string> Mapped
    {
        get
        {
            var data = new TheoryData<string, string?, string>();
            foreach (var (ruleId, feed, published) in Mappings) data.Add(ruleId, feed, published);
            return data;
        }
    }

    public static TheoryData<string> Published =>
    [
        .. typeof(SyncErrorCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(constant => constant.IsLiteral && constant.FieldType == typeof(string))
            .Select(constant => (string)constant.GetRawConstantValue()!),
        .. typeof(OAuthErrors)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(constant => constant.IsLiteral && constant.FieldType == typeof(string))
            .Select(constant => (string)constant.GetRawConstantValue()!),
    ];

    public void Dispose()
    {
        _service.Dispose();
        GC.SuppressFinalize(this);
    }

    [Theory]
    [MemberData(nameof(Mapped))]
    public void A_rule_id_maps_to_the_code_its_edge_publishes(string ruleId, string? field, string published)
    {
        var refusal = new Error(ruleId, "Refused.", ErrorType.Conflict);

        Assert.Equal(published, SyncPublishedCodes.For(ruleId, field));
        Assert.Equal(new Error(published, "Refused.", ErrorType.Conflict), refusal.Published(field));
    }

    [Theory]
    [MemberData(nameof(Published))]
    public void A_published_code_passes_through_unchanged(string code) =>
        Assert.Equal(code, SyncPublishedCodes.For(code));

    /// <summary>Every rule the module and the service declare is either mapped or one whose id
    /// never reaches an edge, so a new rule cannot leak its id to a client unseen.</summary>
    [Fact]
    public void Every_rule_that_refuses_at_an_edge_is_mapped()
    {
        var declared = new[] { typeof(CaptureInboxItemCommandHandler).Assembly, typeof(SyncResults).Assembly }
            .SelectMany(assembly => RuleCatalogs.Read(assembly) ?? [])
            .Where(rule => RuleCatalogs.Resolve(rule).GetType() is { IsGenericType: true } type
                && type.GetGenericTypeDefinition() == typeof(Guard<>))
            .Select(rule => rule.Id)
            .ToHashSet(StringComparer.Ordinal);
        var mapped = Mappings.Select(mapping => mapping.RuleId).ToHashSet(StringComparer.Ordinal);

        Assert.Empty(declared.Except(mapped).Except(CheckedOnly).Order(StringComparer.Ordinal));
        Assert.Empty(mapped.Except(declared).Order(StringComparer.Ordinal));
        Assert.All(CheckedOnly, ruleId => Assert.Equal(ruleId, SyncPublishedCodes.For(ruleId)));
    }

    /// <summary>A push cap that names no feed is a defect in the endpoint, not an answer.</summary>
    [Fact]
    public void A_push_cap_refusal_without_its_feed_is_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => SyncPublishedCodes.For(SyncRequestLimits.PushOverTheCapRefusedWhole.Id));

    /// <summary>The secret rule is the credential's and the cursor's: a field other than the
    /// cursor's is a defect in the endpoint, not an answer.</summary>
    [Fact]
    public void A_secret_refusal_keyed_by_another_field_is_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => SyncPublishedCodes.For(Sha256CredentialHasher.SecretComparedInConstantTime.Id, "tasks"));

    /// <summary>A cursor whose signature is not ours renders the 400 <c>sync.cursor_malformed</c>
    /// problem it always did, through the pull endpoints' cursor field, while the same rule over a
    /// credential stays the 401 <c>device.credential_invalid</c>.</summary>
    [Theory]
    [InlineData(SyncPublishedCodes.CursorField, ErrorType.Validation, SyncErrorCodes.SyncCursorMalformed, 400)]
    [InlineData(null, ErrorType.Failure, SyncErrorCodes.DeviceCredentialInvalid, 401)]
    public async Task A_secret_refusal_renders_the_problem_of_what_it_compared(string? field, ErrorType type, string published, int expected)
    {
        using var scope = _service.Services.CreateScope();
        using var body = new MemoryStream();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Response.Body = body;
        var refused = Result.Failure<int>(new Error(Sha256CredentialHasher.SecretComparedInConstantTime.Id, "What went wrong.", type));

        await SyncResults.From(context, refused, _ => Results.NoContent(), field).ExecuteAsync(context);

        body.Position = 0;
        using var document = await JsonDocument.ParseAsync(body, cancellationToken: Cancellation);
        var root = document.RootElement;
        Assert.Equal(expected, context.Response.StatusCode);
        Assert.Equal(SyncResults.ProblemTypeBase + published, root.GetProperty("type").GetString());
        Assert.Equal(published, root.GetProperty("code").GetString());
        Assert.Equal("What went wrong.", root.GetProperty("detail").GetString());
    }

    /// <summary>A refusal coded by its rule renders the body its published code always did: the
    /// status the code singles out (401, 403) or its type decides, and the published
    /// <c>type</c> and <c>code</c>, with the message untouched.</summary>
    [Theory]
    [InlineData("sync.device.key-or-credential-never-both", ErrorType.Failure, SyncErrorCodes.DeviceCredentialInvalid, 401)]
    [InlineData("sync.device.assertion-is-es256-from-its-device", ErrorType.Failure, SyncErrorCodes.DeviceCredentialInvalid, 401)]
    [InlineData("sync.cursor.carries-its-owner", ErrorType.Validation, SyncErrorCodes.SyncCursorNotYours, 403)]
    [InlineData("sync.pairing-code.burned-before-device-added", ErrorType.Conflict, SyncErrorCodes.PairingCodeUsed, 409)]
    [InlineData("capture.capture.edit-changes-only-a-waiting-capture", ErrorType.NotFound, SyncErrorCodes.InboxItemNotFound, 404)]
    [InlineData("capture.capture.stored-bytes-match-their-digest", ErrorType.Validation, SyncErrorCodes.AttachmentInvalid, 400)]
    public async Task A_rule_coded_refusal_renders_its_published_problem(string ruleId, ErrorType type, string published, int expected)
    {
        using var scope = _service.Services.CreateScope();
        using var body = new MemoryStream();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Response.Body = body;

        await SyncResults.From(context, Result.Failure(new Error(ruleId, "What went wrong.", type)), () => Results.NoContent())
            .ExecuteAsync(context);

        body.Position = 0;
        using var document = await JsonDocument.ParseAsync(body, cancellationToken: Cancellation);
        var root = document.RootElement;
        Assert.Equal(expected, context.Response.StatusCode);
        Assert.Equal(SyncResults.ProblemTypeBase + published, root.GetProperty("type").GetString());
        Assert.Equal(published, root.GetProperty("code").GetString());
        Assert.Equal("What went wrong.", root.GetProperty("detail").GetString());
    }
}
