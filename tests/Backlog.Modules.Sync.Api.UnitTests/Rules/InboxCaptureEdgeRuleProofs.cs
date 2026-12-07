using System.Net;
using System.Net.Http.Json;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Api.Endpoints;
using JSdotNet.Domain.Rules;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Sync.Api.UnitTests.Rules;

/// <summary>
/// The proof of the Inbox rule the sync service holds at its capture edge (local ADR 0079 §4):
/// run with the rule on and again knocked out, it passes only when the knockout turns it red.
/// The id is the invariant chapter's <c>rule:</c> in <c>.devbook/domain/inbox/domain.invariants.md</c>.
/// </summary>
public sealed class InboxCaptureEdgeRuleProofs : IDisposable
{
    private readonly SyncServiceFactory _service = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static string Inbox => SyncRoutes.Absolute(SyncRoutes.Inbox);

    public void Dispose() => _service.Dispose();

    [ProofFact("inbox.item.person-travels-as-its-one-name-tag")]
    public async Task A_tag_that_reads_as_a_person_is_refused_and_nothing_is_written()
    {
        var device = await _service.CreateClient().RegisteredDevice("Phone");

        var response = await device.PostAsJsonAsync(
            Inbox,
            new CaptureRequest("Call", "phone", Tags: ["planning", "#@bob"], Person: "ana"),
            Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(SyncErrorCodes.CaptureInvalid, (await response.Content.ReadFromJsonAsync<ProblemBody>(Cancellation))?.Code);
        Assert.Empty((await device.PullTasks()).Tasks);
    }
}

/// <summary>
/// The coverage gate (local ADR 0079 §4) for the Inbox rule the sync service declares at its
/// edge, scoped to the Inbox context's rules beside <see cref="SyncServiceRulesAreProved"/>.
/// </summary>
public sealed class InboxCaptureEdgeRulesAreProved() : RuleCoverageGate(typeof(InboxEndpoints).Assembly)
{
    /// <inheritdoc />
    protected override bool Covers(RuleDescriptor rule) =>
        rule.Id.StartsWith("inbox.", StringComparison.Ordinal);
}
