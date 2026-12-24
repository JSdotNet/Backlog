using System.Net;
using System.Text;
using System.Text.Json;
using Backlog.Modules.Sync.Contracts;

namespace Backlog.Sync.Api.UnitTests;

/// <summary>
/// The whole body a push over its cap answers on the feeds that render it as a plain problem,
/// with no <c>errors</c> member.
/// </summary>
/// <remarks>Rule: .devbook/domain/sync/domain.invariants.md#invariant-a-push-over-the-cap-is-refused-whole</remarks>
public sealed class PushCapProblemBodyTests : IDisposable
{
    private readonly SyncServiceFactory _service = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => _service.Dispose();

    [Theory]
    [InlineData(SyncRoutes.FactoryConfigurations, "configurations", 11, "sync.factory_configuration_batch_too_large", "A push may carry at most 10 factory configuration changes; this one carried 11.")]
    [InlineData(SyncRoutes.KnowledgeEvents, "events", 51, "sync.knowledge_event_batch_too_large", "A push may carry at most 50 knowledge event changes; this one carried 51.")]
    [InlineData(SyncRoutes.Notifications, "notifications", 101, "sync.notification_batch_too_large", "A push may carry at most 100 notifications; this one carried 101.")]
    public async Task A_push_over_the_cap_answers_this_whole_body(string route, string field, int carried, string code, string detail)
    {
        var device = await _service.CreateClient().RegisteredDevice("Study desktop");
        using var push = new StringContent(
            $$"""{"{{field}}":[{{string.Join(',', Enumerable.Repeat("null", carried))}}]}""", Encoding.UTF8, "application/json");

        var response = await device.PostAsync(SyncRoutes.Absolute(route), push, Cancellation);

        var body = await response.Content.ReadAsStringAsync(Cancellation);
        using var problem = JsonDocument.Parse(body);
        var traceId = problem.RootElement.GetProperty("traceId").GetString();
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.ToString());
        Assert.Equal(
            $$"""{"type":"https://backlog.jsdotnet.dev/problems/{{code}}","title":"The request was not acceptable.","status":400,"detail":"{{detail}}","code":"{{code}}","traceId":"{{traceId}}"}""",
            body);
    }
}
