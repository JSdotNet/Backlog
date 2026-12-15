using Backlog.Modules.Work.Abstractions.Plans;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Plans.DomainModels;
using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans.Features.AddItem;

/// <summary>
/// Puts a piece of planned work on the plan.
/// <para>
/// A backlog entry is not required, and that is the point of this context existing:
/// most planning happens before anything has been refined into an entry.
/// </para>
/// </summary>
/// <param name="Start">First day, inclusive.</param>
/// <param name="End">Last day, inclusive.</param>
public sealed record AddItemCommand(
    string Title,
    DateOnly Start,
    DateOnly End,
    PlanningPriority Priority = PlanningPriority.Medium,
    IReadOnlyList<string>? RepositoryAliases = null,
    string? Lane = null,
    Guid? TaskId = null,
    string? Notes = null,
    string? Tag = null,
    IReadOnlyList<string>? KnowledgeRefs = null);

public sealed class AddItemCommandHandler(IRoadmapPlanRepository plans, RoadmapPlanGate gate)
    : ICommandHandler<AddItemCommand, Result<RoadmapItemDto>>
{
    public async Task<Result<RoadmapItemDto>> Handle(
        AddItemCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var window = PlannedWindow.Create(command.Start, command.End);
        return window switch
        {
            Ok<PlannedWindow>(var planned) => await AddAsync(planned),
            Error error => error,
            Failure failure => failure,
        };

        async Task<Result<RoadmapItemDto>> AddAsync(PlannedWindow planned)
        {
            using var held = await gate.EnterAsync(cancellationToken);
            var plan = await plans.LoadAsync(cancellationToken);
            var added = plan.AddItem(
                command.Title,
                planned,
                command.Priority,
                RepositoryScope.Of(command.RepositoryAliases),
                PlanningLane.Of(command.Lane),
                command.TaskId,
                command.Notes,
                // No tag means "derive one from the title"; the plan does that for itself.
                string.IsNullOrWhiteSpace(command.Tag) ? null : PlanningTag.Of(command.Tag),
                KnowledgeReferences.Of(command.KnowledgeRefs));

            return added switch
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
