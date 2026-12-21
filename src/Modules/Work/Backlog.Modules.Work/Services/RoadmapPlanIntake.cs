using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Services;

/// <summary>
/// Answers the task side's <see cref="IRoadmapPlanIntake"/> by calling the plan side's
/// own import command (ADR 0096 §5).
/// <para>
/// The first adapter between the two sides that writes, and it still holds no roadmap
/// logic: it lifts the plan sigil off each tag, maps the task side's values onto the plan side's DTO,
/// and sends <see cref="ImportPlanItems"/> to its handler — the same join
/// <see cref="RoadmapPlanTagSource"/> makes in the other direction.
/// </para>
/// </summary>
public sealed class RoadmapPlanIntake : IRoadmapPlanIntake
{
    private readonly ICommandHandler<ImportPlanItems.Command, Result<ImportPlanItems.Response>> _import;

    public RoadmapPlanIntake(ICommandHandler<ImportPlanItems.Command, Result<ImportPlanItems.Response>> import)
    {
        ArgumentNullException.ThrowIfNull(import);
        _import = import;
    }

    public async Task<RoadmapIntakeResultDto> LayOutAsync(
        RoadmapPlanIntakeRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var imported = await _import.Handle(
            new ImportPlanItems.Command(
                [.. request.Entries.Select(ToRoadmap)],
                [.. request.GatheredEffort.Select(effort => new PlanTagEffortDto(Lift(effort.Tag), effort.TotalEffort, effort.UnestimatedCount))],
                [.. request.LayOutIfMissing.Select(ToRoadmap)]),
            cancellationToken).ConfigureAwait(false);

        // All or nothing on the roadmap's side: a refusal left the plan as it was.
        return imported switch
        {
            Ok<ImportPlanItems.Response>(var result) => LaidOut(result),
            Failure { Error: var error } => RoadmapIntakeResultDto.Refused(error.Message),
        };

        static RoadmapIntakeResultDto LaidOut(ImportPlanItems.Response result)
        {
            return new RoadmapIntakeResultDto(
                result.Created.Count,
                result.Updated.Count,
                result.Relengthened.Count,
                result.SkippedWithoutTag,
                [],
                [.. result.AmbiguousTags.Select(ambiguous => ambiguous.Tag)],
                [.. result.UnresolvedDependencies.Select(unresolved => new ImportUnresolvedDependencyDto(unresolved.Tag, unresolved.After))]);
        }
    }

    private static PlanImportEntryDto ToRoadmap(RoadmapPlanEntryDto entry) =>
        new(
            entry.Title,
            Lift(entry.Tag),
            entry.LocalId,
            entry.RepositoryAliases,
            ToPlanning(entry.Priority),
            entry.Due,
            entry.After,
            entry.Notes,
            KnowledgeRefs: entry.KnowledgeRefs);

    /// <summary>The plan holds the bare slug; the backlog stores it as <c>+slug</c>.</summary>
    private static string Lift(string tag) => tag.StartsWith('+') ? tag[1..] : tag;

    /// <summary>The same four words; absent reads as medium.</summary>
    private static PlanningPriority ToPlanning(Priority? priority) => priority switch
    {
        Priority.Low => PlanningPriority.Low,
        Priority.High => PlanningPriority.High,
        Priority.Critical => PlanningPriority.Critical,
        _ => PlanningPriority.Medium
    };
}
