using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Services;

/// <summary>
/// Answers the plan side's <see cref="IRoadmapCompletedWork"/> from the backlog, through
/// the <c>ListTasks</c> handler: every entry with a completion day on or after the one
/// asked for, and an estimate, with the repositories it was filed under — every repository's
/// work, each id turned back into the alias a pace is kept under.
/// </summary>
/// <remarks>Both dependencies are resolved per call: plan import asks the roadmap's importer, which
/// asks the pace, which asks this, so eager construction deadlocks the scope.
/// Term: .devbook/domain/work/context.md#story-points-a-week (local ADR 0096)</remarks>
public sealed class RoadmapCompletedWork : IRoadmapCompletedWork
{
    private readonly Func<IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>> _entries;
    private readonly Func<IRepositoryDirectory> _repositories;

    public RoadmapCompletedWork(Func<IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>> entries, Func<IRepositoryDirectory> repositories)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(repositories);
        _entries = entries;
        _repositories = repositories;
    }

    public IReadOnlyList<string> Repositories =>
        [.. _repositories().Repositories.Select(repository => repository.Alias)];

    /// <summary>Each configured repository's <c>owner/name</c> id to its alias, matched
    /// without regard to case, as GitHub matches it — the mapping
    /// <see cref="Completed"/> applies, handed to the roadmap so a gathered task's
    /// repositories resolve to the alias its pace is kept under.</summary>
    public IReadOnlyDictionary<string, string> AliasesById => AliasesByIdOf(_repositories().Repositories);

    public async Task<IReadOnlyList<CompletedEffortDto>> CompletedSinceAsync(
        DateOnly since,
        CancellationToken cancellationToken = default)
    {
        var backlog = await _entries().Handle(new ListTasks.Query(), cancellationToken).ConfigureAwait(false);
        return Completed(backlog, since, _repositories().Repositories);
    }

    /// <summary>
    /// The selection on its own, over values already read. An id the registry does
    /// not know is kept as the task wrote it, as the shelf keeps it: it matches no
    /// configured repository, so it counts toward the global pace and no other.
    /// </summary>
    internal static IReadOnlyList<CompletedEffortDto> Completed(
        IReadOnlyList<TaskView> backlog,
        DateOnly since,
        IReadOnlyList<TasksRepositoryRef> repositories)
    {
        var aliasById = AliasesByIdOf(repositories);

        return
        [
            .. backlog
                .Where(entry => entry.CompletedOn is { } day && day >= since && entry.Effort is > 0)
                .Select(entry => new CompletedEffortDto(entry.CompletedOn!.Value, entry.Effort!.Value)
                {
                    // Distinct, so a task naming one repository twice counts once.
                    RepositoryAliases =
                    [
                        .. (entry.RepoIds ?? [])
                            .Select(id => aliasById.TryGetValue(id, out var alias) ? alias : id)
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                    ]
                })
        ];
    }

    /// <summary>Each id to its alias; the first repository wins an id two share.</summary>
    private static Dictionary<string, string> AliasesByIdOf(IReadOnlyList<TasksRepositoryRef> repositories)
    {
        var aliasById = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var repository in repositories) aliasById.TryAdd(repository.Id, repository.Alias);
        return aliasById;
    }
}
