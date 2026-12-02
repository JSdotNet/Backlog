using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Work.Abstractions.Plans;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.Services;

namespace Backlog.Modules.Inbox.Adapters.FileSystem;

/// <summary>
/// Answers the Inbox's <see cref="IBacklogPlanSource"/> port from the plan's
/// Roadmap Items, read through <see cref="IRoadmapPlanning"/>, and what each
/// gathered, read through <see cref="IRoadmapItemRollup"/>.
/// <para>
/// Here beside <see cref="InboxBacklogTagSource"/> and for its reason: the Inbox
/// may not see Tasks or the plan, and this adapter may see both. A plan is a tag
/// the plan's items share; its title is the first such item's. It is open while
/// any of its items is, read the way the roadmap reads it —
/// <see cref="RoadmapItemCompletion.IsFinished"/> over the item's gathering, its
/// direct links and every entry carrying its tag in any spelling, as
/// <c>RoadmapPlanProgressSource</c> reads it. A tag the route would refuse
/// (<see cref="InboxPlanTag.Existing"/>) is never offered. A host that composes
/// no roadmap has no plan to offer.
/// </para>
/// </summary>
internal sealed class InboxBacklogPlanSource(IRoadmapPlanning? planning = null, IRoadmapItemRollup? rollups = null) : IBacklogPlanSource
{
    public async Task<IReadOnlyList<InboxBacklogPlanDto>> ListPlansAsync(CancellationToken cancellationToken = default)
    {
        if (planning is null) return [];

        var plan = await planning.GetPlanAsync(cancellationToken).ConfigureAwait(false);
        var tagged = plan.Items.Where(item => InboxPlanTag.Existing(item.Tag) is not null).ToList();
        if (tagged.Count == 0) return [];

        IReadOnlyDictionary<Guid, RoadmapItemRollupDto> gathered = rollups is null
            ? new Dictionary<Guid, RoadmapItemRollupDto>()
            : await rollups.GatherPlanAsync(plan with { Items = tagged }, cancellationToken).ConfigureAwait(false);

        var plans = new List<InboxBacklogPlanDto>();
        foreach (var items in tagged.GroupBy(item => item.Tag.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            var open = items.Any(item => !RoadmapItemCompletion.IsFinished(
                item,
                gathered.TryGetValue(item.Id, out var rollup) ? rollup : RoadmapItemRollupDto.Empty));
            if (!open) continue;

            var first = items.First();
            plans.Add(new InboxBacklogPlanDto(InboxPlanTag.Existing(first.Tag)!, first.Title));
        }

        return [.. plans
            .OrderBy(found => found.Title, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(found => found.Tag, StringComparer.Ordinal)];
    }
}
