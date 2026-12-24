using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Backlog.Sync.Api.Endpoints;
using Backlog.Sync.Api.Options;
using Backlog.Sync.Api.Security;
using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Domain;
using JSdotNet.Domain.Testing;

namespace Backlog.Sync.Api.UnitTests.Rules;

/// <summary>
/// The proving tests of the Sync rules the sync service holds at its edge (local ADR 0079 §4):
/// the push cap, the devbook subject states it would not store, and a cursor's owner. Each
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

    [ProofFact("sync.change-precedence.push-over-the-cap-refused-whole")]
    public async Task A_factory_configuration_push_over_the_cap_is_refused_and_stores_nothing()
    {
        var device = await _service.CreateClient().RegisteredDevice("Study desktop");

        var response = await device.PushConfigurations(
            [.. Enumerable.Range(0, SyncRequestLimits.MaximumPushFactoryConfigurations + 1)
                .Select(_ => FactoryConfigurationSyncEndpointTests.Record(Guid.CreateVersion7(), DateTimeOffset.UtcNow, "assisted"))]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(SyncErrorCodes.FactoryConfigurationBatchTooLarge, (await response.Content.ReadFromJsonAsync<ProblemBody>(Cancellation))?.Code);
        Assert.Empty((await device.PullConfigurations()).Configurations);
    }

    [ProofFact("sync.change-precedence.push-over-the-cap-refused-whole")]
    public async Task A_knowledge_event_push_over_the_cap_is_refused_and_stores_nothing()
    {
        var device = await _service.CreateClient().RegisteredDevice("Study desktop");

        var response = await device.PushEvents(
            [.. Enumerable.Range(0, SyncRequestLimits.MaximumPushKnowledgeEvents + 1)
                .Select(_ => KnowledgeEventSyncEndpointTests.Event(Guid.CreateVersion7(), DateTimeOffset.UtcNow, "Planned"))]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(SyncErrorCodes.KnowledgeEventBatchTooLarge, (await response.Content.ReadFromJsonAsync<ProblemBody>(Cancellation))?.Code);
        Assert.Empty((await device.PullEvents()).Events);
    }

    [ProofFact("sync.change-precedence.push-over-the-cap-refused-whole")]
    public async Task A_notification_push_over_the_cap_is_refused_and_stores_nothing()
    {
        var device = await _service.CreateClient().RegisteredDevice("Study desktop");

        var response = await device.PushNotifications(
            [.. Enumerable.Range(0, SyncRequestLimits.MaximumPushNotifications + 1)
                .Select(_ => NotificationSyncEndpointTests.Change(Guid.CreateVersion7(), NotificationStates.Open, "Run the migration?"))]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(SyncErrorCodes.NotificationBatchTooLarge, (await response.Content.ReadFromJsonAsync<ProblemBody>(Cancellation))?.Code);
        Assert.Empty((await device.PullNotifications()).Notifications);
    }

    [ProofFact("sync.change-precedence.push-over-the-cap-refused-whole")]
    public async Task A_task_push_over_the_cap_is_refused_and_stores_nothing()
    {
        var device = await _service.CreateClient().RegisteredDevice("Study desktop");

        var response = await device.PostAsJsonAsync(
            SyncRoutes.Absolute(SyncRoutes.Tasks), TaskSyncEndpointTests.Batch(SyncRequestLimits.MaximumPushTasks + 1), Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(SyncErrorCodes.PushBatchTooLarge, await RefusedField(response, "tasks"));
        Assert.Empty((await device.PullTasks()).Tasks);
    }

    [ProofFact("sync.change-precedence.push-over-the-cap-refused-whole")]
    public async Task A_session_push_over_the_cap_is_refused_and_stores_nothing()
    {
        var device = await _service.CreateClient().RegisteredDevice("Study desktop");

        var response = await device.PostAsJsonAsync(
            SyncRoutes.Absolute(SyncRoutes.Sessions), SessionSyncEndpointTests.Batch(SyncRequestLimits.MaximumPushSessions + 1), Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(SyncErrorCodes.SessionBatchTooLarge, await RefusedField(response, "sessions"));
        Assert.Empty((await device.PullSessions()).Sessions);
    }

    [ProofFact("sync.change-precedence.push-over-the-cap-refused-whole")]
    public async Task An_annotation_push_over_the_cap_is_refused_and_stores_nothing()
    {
        var device = await _service.CreateClient().RegisteredDevice("Study desktop");

        var response = await device.PostAsJsonAsync(
            SyncRoutes.Absolute(SyncRoutes.Annotations), AnnotationSyncEndpointTests.Batch(SyncRequestLimits.MaximumPushAnnotations + 1), Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(SyncErrorCodes.AnnotationBatchTooLarge, await RefusedField(response, "annotations"));
        Assert.Empty((await device.PullAnnotations()).Annotations);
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
