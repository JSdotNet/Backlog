using System.Collections.Concurrent;

using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.Connectors;

namespace Backlog.Desktop.WebHarness;

/// <summary>
/// A connector that exists only in this harness, so the linked-task screens —
/// the source badge, its flags, the Source filter, the Connectors settings page —
/// can be driven without a real one. Every connected target answers the same five
/// open items: one assigned to the harness account, one blocked, one with two plan
/// labels assigned to somebody else, one unassigned that waits on the first, and
/// one the source refuses to complete (item 5). Completing at the source holds
/// Done for as long as the harness runs. A target whose name contains <c>fail</c>
/// fails every fetch as a target the source does not have.
/// </summary>
internal sealed class HarnessTaskConnector : ITaskConnector
{
    /// <summary>The harness account the fixture items are assigned to.</summary>
    public const string Me = "harness-user";

    /// <summary>The status names its items carry, open and finished.</summary>
    private const string OpenStatus = "Open";
    private const string DoneStatus = "Done";

    /// <summary>The number of the item every completion of is refused.</summary>
    private const int RefusingItem = 5;

    /// <summary>The external ids completed in this run. Held in memory only: a
    /// restarted harness has every item open again.</summary>
    private readonly ConcurrentDictionary<string, bool> _completed = new(StringComparer.Ordinal);

    public TaskConnectorDescriptor Descriptor { get; } = new("harness", "Harness", "harness", "color-primary-light")
    {
        TargetHelp = "Any name. One containing \"fail\" fails every sync.",
    };

    public TaskConnectorCapabilities Capabilities { get; } = new(CanComplete: true);

    public Task<ConnectorTargetChoices> ListTargetChoicesAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new ConnectorTargetChoices(
        [
            new("harness-alpha", "Harness alpha"),
            new("harness-beta", "Harness beta"),
            new("harness-fail", "Fails every sync"),
        ]));

    /// <summary>The two statuses its items are in, so the Connectors page has status
    /// rows to show: mapping <c>Open</c> to another status moves every open item's
    /// task there on its next move — a new task at once.</summary>
    public Task<IReadOnlyList<SourceStatus>> ListSourceStatusesAsync(string target, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SourceStatus>>(
        [
            new(OpenStatus, NormalisedSourceState.Open),
            new(DoneStatus, NormalisedSourceState.Done),
        ]);

    public Task<IReadOnlyList<SourceItem>> FetchAsync(string target, DateTimeOffset? since, CancellationToken cancellationToken)
    {
        if (target.Contains("fail", StringComparison.OrdinalIgnoreCase))
        {
            throw new TaskConnectorFetchException(
                TaskConnectorFetchFailure.NotFound,
                $"The harness source has no target named {target}. Connect one whose name does not contain \"fail\".");
        }

        var updated = new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);
        var slug = Uri.EscapeDataString(target);

        SourceItem Item(int number, string title, string? assignee, IReadOnlyList<string>? labels = null, bool blocked = false, string? reason = null, int? waitsOn = null)
        {
            var externalId = $"{target}#{number}";
            var done = _completed.ContainsKey(externalId);

            return new(
                externalId,
                $"H-{number}",
                title,
                $"https://example.com/harness/{slug}/{number}",
                string.Empty,
                done ? NormalisedSourceState.Done : NormalisedSourceState.Open,
                done ? DoneStatus : OpenStatus,
                assignee,
                updated,
                labels ?? [],
                IsBlocked: blocked && !done,
                BlockedReason: done ? null : reason,
                WaitsOn: waitsOn is { } other ? [$"{target}#{other}"] : null);
        }

        return Task.FromResult<IReadOnlyList<SourceItem>>(
        [
            Item(1, "Assigned to the harness account", Me),
            Item(2, "Blocked at the source", Me, blocked: true, reason: "Waiting on the design review"),
            Item(3, "Filed under two plans", "someone-else", ["+harness-alpha", "+harness-beta"]),
            Item(4, "Assigned to nobody", null, waitsOn: 1),
            Item(RefusingItem, "Refuses to be completed at the source", Me),
        ]);
    }

    public Task<string?> CompleteAsync(SourceRef item, CancellationToken cancellationToken)
    {
        if (item.ExternalId.EndsWith($"#{RefusingItem}", StringComparison.Ordinal))
        {
            return Task.FromResult<string?>($"The harness source refuses to complete H-{RefusingItem}.");
        }

        _completed[item.ExternalId] = true;
        return Task.FromResult<string?>(null);
    }
}
