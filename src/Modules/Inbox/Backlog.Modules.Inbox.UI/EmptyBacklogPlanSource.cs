using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Abstractions.Services;

namespace Backlog.Modules.Inbox.UI;

/// <summary>
/// The backlog plan source a host that has wired none stands in with: it offers
/// no plan, so "Add to an existing plan…" says there are no plans yet. The same
/// shape <see cref="EmptyBacklogTagSource"/> takes, for its reason.
/// </summary>
internal sealed class EmptyBacklogPlanSource : IBacklogPlanSource
{
    public static EmptyBacklogPlanSource Instance { get; } = new();

    public Task<IReadOnlyList<InboxBacklogPlanDto>> ListPlansAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<InboxBacklogPlanDto>>([]);
}
