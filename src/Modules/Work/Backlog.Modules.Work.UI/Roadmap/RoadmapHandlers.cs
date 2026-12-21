using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.UI.Roadmap;

/// <summary>
/// The plan's handlers the roadmap band sends its gestures to, gathered so the band takes one
/// parameter rather than eighteen. It maps nothing and decides nothing: each property is the
/// handler of one published use case (local ADR 0085 §7).
/// </summary>
public sealed class RoadmapHandlers(
    IQueryHandler<GetPlan.Query, RoadmapPlanDto> getPlan,
    ICommandHandler<AddItem.Command, Result<AddItem.Response>> addItem,
    ICommandHandler<UpdateItem.Command, Result<UpdateItem.Response>> updateItem,
    ICommandHandler<RescheduleItem.Command, Result<RescheduleItem.Response>> rescheduleItem,
    ICommandHandler<PinItemEnd.Command, Result<PinItemEnd.Response>> pinItemEnd,
    ICommandHandler<UnpinItemEnd.Command, Result<UnpinItemEnd.Response>> unpinItemEnd,
    ICommandHandler<CompleteItem.Command, Result<CompleteItem.Response>> completeItem,
    ICommandHandler<ReopenItem.Command, Result<ReopenItem.Response>> reopenItem,
    ICommandHandler<RemoveItem.Command, Result> removeItem,
    ICommandHandler<AddMilestone.Command, Result<AddMilestone.Response>> addMilestone,
    ICommandHandler<UpdateMilestone.Command, Result<UpdateMilestone.Response>> updateMilestone,
    ICommandHandler<RemoveMilestone.Command, Result> removeMilestone,
    ICommandHandler<AddDependency.Command, Result> addDependency,
    ICommandHandler<RemoveDependency.Command, Result> removeDependency,
    ICommandHandler<ImportPlanItems.Command, Result<ImportPlanItems.Response>> importPlanItems,
    ICommandHandler<KeepUpWithWork.Command, KeepUpWithWork.Response> keepUpWithWork)
{
    public IQueryHandler<GetPlan.Query, RoadmapPlanDto> GetPlan { get; } = getPlan;
    public ICommandHandler<AddItem.Command, Result<AddItem.Response>> AddItem { get; } = addItem;
    public ICommandHandler<UpdateItem.Command, Result<UpdateItem.Response>> UpdateItem { get; } = updateItem;
    public ICommandHandler<RescheduleItem.Command, Result<RescheduleItem.Response>> RescheduleItem { get; } = rescheduleItem;
    public ICommandHandler<PinItemEnd.Command, Result<PinItemEnd.Response>> PinItemEnd { get; } = pinItemEnd;
    public ICommandHandler<UnpinItemEnd.Command, Result<UnpinItemEnd.Response>> UnpinItemEnd { get; } = unpinItemEnd;
    public ICommandHandler<CompleteItem.Command, Result<CompleteItem.Response>> CompleteItem { get; } = completeItem;
    public ICommandHandler<ReopenItem.Command, Result<ReopenItem.Response>> ReopenItem { get; } = reopenItem;
    public ICommandHandler<RemoveItem.Command, Result> RemoveItem { get; } = removeItem;
    public ICommandHandler<AddMilestone.Command, Result<AddMilestone.Response>> AddMilestone { get; } = addMilestone;
    public ICommandHandler<UpdateMilestone.Command, Result<UpdateMilestone.Response>> UpdateMilestone { get; } = updateMilestone;
    public ICommandHandler<RemoveMilestone.Command, Result> RemoveMilestone { get; } = removeMilestone;
    public ICommandHandler<AddDependency.Command, Result> AddDependency { get; } = addDependency;
    public ICommandHandler<RemoveDependency.Command, Result> RemoveDependency { get; } = removeDependency;
    public ICommandHandler<ImportPlanItems.Command, Result<ImportPlanItems.Response>> ImportPlanItems { get; } = importPlanItems;
    public ICommandHandler<KeepUpWithWork.Command, KeepUpWithWork.Response> KeepUpWithWork { get; } = keepUpWithWork;

    /// <summary>The handlers from <paramref name="services"/>, gathered without the host having
    /// registered this class: it is the band's own convenience, not a port of the module.</summary>
    public static RoadmapHandlers From(IServiceProvider services) =>
        ActivatorUtilities.GetServiceOrCreateInstance<RoadmapHandlers>(services);
}
