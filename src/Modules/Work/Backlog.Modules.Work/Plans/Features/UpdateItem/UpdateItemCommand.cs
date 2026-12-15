using Backlog.Modules.Work.Abstractions.Plans;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Plans.DomainModels;
using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans.Features.UpdateItem;

/// <summary>
/// Writes an edited item back: everything a form holds, in one go.
/// <para>
/// Every field is sent every time, including the ones the person did not touch. An
/// editor that omitted unchanged fields would make "left alone" and "cleared"
/// indistinguishable on the wire, and the field that would lose is whichever one
/// somebody had just emptied on purpose.
/// </para>
/// </summary>
public sealed record UpdateItemCommand(
    Guid ItemId,
    string Title,
    DateOnly Start,
    DateOnly End,
    PlanningPriority Priority,
    IReadOnlyList<string>? RepositoryAliases = null,
    string? Lane = null,
    Guid? TaskId = null,
    string? Notes = null,
    string? Tag = null,
    IReadOnlyList<string>? KnowledgeRefs = null);

public sealed class UpdateItemCommandHandler(IRoadmapPlanRepository plans, RoadmapPlanGate gate)
    : ICommandHandler<UpdateItemCommand, Result<RoadmapItemDto>>
{
    public async Task<Result<RoadmapItemDto>> Handle(
        UpdateItemCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var window = PlannedWindow.Create(command.Start, command.End);
        return window switch
        {
            Ok<PlannedWindow>(var planned) => await UpdateAsync(planned),
            Error error => error,
            Failure failure => failure,
        };

        async Task<Result<RoadmapItemDto>> UpdateAsync(PlannedWindow planned)
        {
            using var held = await gate.EnterAsync(cancellationToken);
            var plan = await plans.LoadAsync(cancellationToken);
            var updated = plan.UpdateItem(
                command.ItemId,
                command.Title,
                planned,
                command.Priority,
                RepositoryScope.Of(command.RepositoryAliases),
                PlanningLane.Of(command.Lane),
                command.TaskId,
                command.Notes,
                // A cleared tag means "derive one from the title"; the plan does that.
                string.IsNullOrWhiteSpace(command.Tag) ? null : PlanningTag.Of(command.Tag),
                KnowledgeReferences.Of(command.KnowledgeRefs));

            return updated switch
            {
                Ok<RoadmapItem>(var item) => await SavedAsync(plan, item),
                Error error => error,
                Failure failure => failure,
            };
        }

        async Task<Result<RoadmapItemDto>> SavedAsync(RoadmapPlan plan, RoadmapItem item)
        {
            await plans.SaveAsync(plan, cancellationToken);
            return Result.Success(item.ToDto());
        }
    }
}
