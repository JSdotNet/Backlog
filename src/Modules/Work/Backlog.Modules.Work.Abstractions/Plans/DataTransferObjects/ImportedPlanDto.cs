namespace Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;

/// <summary>One imported plan, as the roadmap needs to know it before it is placed.</summary>
/// <param name="Tag">The plan tag, bare: the sigil lifted.</param>
/// <param name="RepositoryAliases">The repositories its tasks are filed against, by alias;
/// one the registry does not know stays as the tasks wrote it.</param>
/// <param name="TaskCount">How many tasks carry the plan's id.</param>
/// <param name="TotalEffort">The sum of the points those tasks registered.</param>
/// <param name="UnestimatedCount">How many of them registered none.</param>
/// <param name="RepositoryParts">The same figures per repository, in the order of
/// <paramref name="RepositoryAliases"/>; a task filed against two counts in both.</param>
public sealed record ImportedPlanDto(
    string Tag,
    IReadOnlyList<string> RepositoryAliases,
    int TaskCount,
    int TotalEffort,
    int UnestimatedCount,
    IReadOnlyList<ImportedPlanPartDto>? RepositoryParts = null)
{
    /// <summary>The per-repository figures, never null.</summary>
    public IReadOnlyList<ImportedPlanPartDto> Parts => RepositoryParts ?? [];

    /// <summary>The effort as the import command takes it, so placing this plan from
    /// the shelf divides the same numbers an import would.</summary>
    public PlanTagEffortDto Effort => new(Tag, TotalEffort, UnestimatedCount);
}

/// <summary>One repository's share of an imported plan.</summary>
/// <param name="RepositoryAlias">The alias, as in <see cref="ImportedPlanDto.RepositoryAliases"/>.</param>
/// <param name="TaskCount">How many of the plan's tasks are filed against it.</param>
/// <param name="TotalEffort">The points those tasks registered.</param>
/// <param name="UnestimatedCount">How many of them registered none.</param>
public sealed record ImportedPlanPartDto(
    string RepositoryAlias,
    int TaskCount,
    int TotalEffort,
    int UnestimatedCount);
