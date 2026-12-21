using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Services;

/// <summary>
/// Answers the plan side's <see cref="IImportedPlanSource"/> from the backlog, through
/// the <c>ListTasks</c> handler: every task carrying an <c>import_plan_id</c>, grouped
/// by it and totalled.
/// <para>
/// The same arrangement as <see cref="RoadmapItemRollupService"/> — the band asks
/// its own port, and this adapter, which may see both sides, does the reading.
/// It counts and sums what the tasks registered and estimates nothing.
/// </para>
/// </summary>
public sealed class ImportedPlanSource : IImportedPlanSource
{
    /// <summary>The sigil a plan tag is written with. Import identifies a plan by the
    /// tag written with it, so an id without it is a legacy plan's bare tag.</summary>
    private const char PlanSigil = '+';

    private readonly IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>> _entries;
    private readonly IRepositoryDirectory _repositories;

    public ImportedPlanSource(IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>> entries, IRepositoryDirectory repositories)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(repositories);
        _entries = entries;
        _repositories = repositories;
    }

    public async Task<IReadOnlyList<ImportedPlanDto>> ListAsync(CancellationToken cancellationToken = default)
    {
        var backlog = await _entries.Handle(new ListTasks.Query(), cancellationToken).ConfigureAwait(false);
        return Summarise(backlog, _repositories.Repositories);
    }

    /// <summary>
    /// The grouping on its own, over values already read. Each task's <c>owner/name</c>
    /// repository id is turned back into the alias a roadmap item files under; an id the
    /// registry does not know is kept as written, the nearest thing to an alias there is.
    /// </summary>
    internal static IReadOnlyList<ImportedPlanDto> Summarise(
        IReadOnlyList<TaskView> backlog,
        IReadOnlyList<TasksRepositoryRef> repositories)
    {
        var aliasById = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var repository in repositories) aliasById.TryAdd(repository.Id, repository.Alias);

        var plans = new List<ImportedPlanDto>();

        // Ordinal on the id, as Import matches it: the plan id is exactly what the
        // import wrote. First appearance fixes the order, so the shelf does not
        // reshuffle between two reads of an unchanged backlog.
        foreach (var group in backlog
                     .Where(entry => entry.ImportPlanId is { Length: > 1 } id && id[0] == PlanSigil)
                     .GroupBy(entry => entry.ImportPlanId!, StringComparer.Ordinal))
        {
            var aliases = new List<string>();
            var tasksByAlias = new Dictionary<string, List<TaskView>>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in group)
            {
                // Distinct per task, so a task naming one repository twice counts once.
                var entryAliases = (entry.RepoIds ?? [])
                    .Select(id => aliasById.TryGetValue(id, out var known) ? known : id)
                    .Distinct(StringComparer.OrdinalIgnoreCase);

                foreach (var alias in entryAliases)
                {
                    if (!tasksByAlias.TryGetValue(alias, out var tasks))
                    {
                        aliases.Add(alias);
                        tasksByAlias[alias] = tasks = [];
                    }

                    tasks.Add(entry);
                }
            }

            plans.Add(new ImportedPlanDto(
                Tag: group.Key[1..],
                RepositoryAliases: aliases,
                TaskCount: group.Count(),
                TotalEffort: group.Sum(entry => entry.Effort ?? 0),
                UnestimatedCount: group.Count(entry => entry.Effort is null),
                RepositoryParts:
                [
                    .. aliases.Select(alias => new ImportedPlanPartDto(
                        alias,
                        tasksByAlias[alias].Count,
                        tasksByAlias[alias].Sum(entry => entry.Effort ?? 0),
                        tasksByAlias[alias].Count(entry => entry.Effort is null)))
                ]));
        }

        return plans;
    }
}
