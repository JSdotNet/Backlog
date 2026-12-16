using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Api.Endpoints;
using Backlog.Modules.Sync.Api.Options;
using Backlog.Modules.Sync.Api.Security;
using Backlog.Modules.Sync.DomainModels;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Sync.Api.UnitTests.Rules;

/// <summary>
/// One proving test per Sync rule the sync service holds at its edge (local ADR 0079 §4): the
/// push caps, the devbook subject states it would not store, and a cursor's owner. Each
/// <c>[ProofFact]</c> runs twice: as written, and with its rule knocked out, where it has to fail
/// on an assertion for the rule to read PROVEN. The id is the invariant chapter's <c>rule:</c> in
/// <c>.devbook/domain/sync/domain.invariants.md</c>.
/// </summary>
public sealed class SyncServiceRuleProofs : IDisposable
{
    private static readonly OwnerId Mine = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly OwnerId Theirs = new(Guid.Parse("22222222-2222-2222-2222-222222222222"));

    private readonly SyncServiceFactory _service = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => _service.Dispose();

    [ProofFact("sync.change-precedence.push-over-the-cap-refused-whole")]
    public async Task A_push_over_the_cap_is_a_validation_problem_and_stores_nothing()
    {
        var device = await _service.CreateClient().RegisteredDevice("Study desktop");

        var response = await device.PushSubjects(
            [.. Enumerable.Range(0, SyncRequestLimits.MaximumPushDevbookSubjects + 1)
                .Select(_ => DevbookSubjectSyncEndpointTests.Debt(Guid.CreateVersion7(), DateTimeOffset.UtcNow, "planned"))]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(SyncErrorCodes.DevbookSubjectBatchTooLarge, await RefusedField(response, "subjects"));
        Assert.Empty((await device.PullSubjects()).Subjects);
    }

    [ProofFact("sync.change-precedence.devbook-subject-unstorable-refuses-push")]
    public async Task A_decision_on_a_debt_refuses_the_whole_push()
    {
        var device = await _service.CreateClient().RegisteredDevice("Study desktop");

        var response = await device.PushSubjects(
        [
            DevbookSubjectSyncEndpointTests.Debt(Guid.CreateVersion7(), DateTimeOffset.UtcNow, "planned"),
            DevbookSubjectSyncEndpointTests.Debt(Guid.CreateVersion7(), DateTimeOffset.UtcNow, "decided"),
        ]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(SyncErrorCodes.DevbookSubjectInvalid, await RefusedField(response, "subjects"));
        Assert.Empty((await device.PullSubjects()).Subjects);
    }

    [ProofFact("sync.cursor.carries-its-owner")]
    public void A_cursor_minted_for_another_owner_is_not_yours()
    {
        var codec = new HmacSyncCursorCodec(SigningKeyRing.Fixed(
            new SyncTokenOptions { SigningKey = SyncServiceFactory.SigningKey }.DecodeSigningKey()));

        var verified = codec.Verify(codec.Mint(Theirs, "continuation"), Mine);

        Assert.Equal(HmacSyncCursorCodec.CursorCarriesItsOwner.Id, Assert.IsType<Failure>(verified.Value).Error.Code);
    }

    /// <summary>The published <c>code</c> of a validation problem, after checking that its one
    /// <c>errors</c> entry is keyed by <paramref name="field"/>, the request field refused.</summary>
    private static async Task<string?> RefusedField(HttpResponseMessage response, string field)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        Assert.Equal(field, Assert.Single(body.RootElement.GetProperty("errors").EnumerateObject()).Name);
        return body.RootElement.GetProperty("code").GetString();
    }
}
