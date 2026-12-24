using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Services;

/// <summary>
/// Answers the task side's <see cref="IPlanTagSessionRequests"/>, the plan filter chip's queue
/// icon, from the roadmap through the <see cref="GetPlan"/> handler and <see cref="IPlanSessionRequests"/>,
/// so the filter bar and the roadmap item queue the same request. Without a registered
/// <see cref="IPlanSessionRequests"/> it answers that the action is not offered.
/// </summary>
/// <remarks>The join lives here, as <see cref="RoadmapPlanTagSource"/>'s does, because the backlog UI may not reach the plan side.</remarks>
public sealed class RoadmapPlanTagSessionRequests : IPlanTagSessionRequests
{
    private readonly IQueryHandler<GetPlan.Query, RoadmapPlanDto> _getPlan;
    private readonly IPlanChangeNotice _changes;
    private readonly IPlanSessionRequests? _queue;

    /// <param name="getPlan">The roadmap's plan, which says where each plan is filed.</param>
    /// <param name="changes">The plan's change notice.</param>
    /// <param name="queue">The roadmap's plan session queue, or null when the host
    /// composed none.</param>
    public RoadmapPlanTagSessionRequests(
        IQueryHandler<GetPlan.Query, RoadmapPlanDto> getPlan,
        IPlanChangeNotice changes,
        IPlanSessionRequests? queue)
    {
        ArgumentNullException.ThrowIfNull(getPlan);
        ArgumentNullException.ThrowIfNull(changes);
        _getPlan = getPlan;
        _changes = changes;
        _queue = queue;
    }

    /// <summary>The plan's own change notice, held across scopes, so an item's
    /// repositories edited on the roadmap reach the filter bar in its own scope.</summary>
    public event Action? PlanChanged
    {
        add => _changes.Changed += value;
        remove => _changes.Changed -= value;
    }

    public bool IsOffered => _queue?.IsOffered ?? false;

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> RepositoriesAsync(CancellationToken cancellationToken = default)
    {
        var plan = await _getPlan.Handle(new GetPlan.Query(), cancellationToken).ConfigureAwait(false);
        var repositories = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in plan.Items)
        {
            var tag = (item.Tag ?? string.Empty).Trim().TrimStart('+', '#').Trim();
            if (tag.Length > 0) repositories.TryAdd(tag, item.RepositoryAliases);
        }

        return repositories;
    }

    public async Task<IReadOnlyDictionary<string, EntrySessionRequest>> OpenAsync(CancellationToken cancellationToken = default)
    {
        if (_queue is null) return new Dictionary<string, EntrySessionRequest>(StringComparer.OrdinalIgnoreCase);

        var open = await _queue.OpenAsync(cancellationToken).ConfigureAwait(false);

        return open.ToDictionary(pair => pair.Key, pair => Translate(pair.Value), StringComparer.OrdinalIgnoreCase);
    }

    public async Task<EntrySessionRequest> RequestAsync(
        string planTag,
        string repository,
        string cloneFolder,
        CancellationToken cancellationToken = default)
    {
        if (_queue is null) throw new InvalidOperationException("No plan session queue is composed.");

        return Translate(await _queue.RequestAsync(planTag, repository, cloneFolder, cancellationToken).ConfigureAwait(false));
    }

    public Task<bool> CancelAsync(Guid requestId, CancellationToken cancellationToken = default) =>
        _queue is null ? Task.FromResult(false) : _queue.CancelAsync(requestId, cancellationToken);

    private static EntrySessionRequest Translate(PlanSessionRequest request) =>
        new(
            request.Id,
            request.State switch
            {
                PlanSessionRequestState.Claimed => EntrySessionRequestState.Claimed,
                PlanSessionRequestState.Started => EntrySessionRequestState.Started,
                _ => EntrySessionRequestState.Requested
            },
            request.Repository,
            request.RequestedAt,
            request.QueuePosition);
}
