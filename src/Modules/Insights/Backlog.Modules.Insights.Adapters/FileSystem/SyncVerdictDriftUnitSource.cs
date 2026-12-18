using Backlog.Modules.Insights.Abstractions.Insights;
using Backlog.Modules.Insights.Abstractions.Services;
using Backlog.Modules.Devbook.Abstractions;

namespace Backlog.Modules.Insights.Adapters.FileSystem;

/// <summary>
/// ADAPTER — answers the Insights view's <see cref="IDriftUnitSource"/> from the Devbook
/// context's sync verdicts. Each unit's row is its root chapter's verdict, else the latest
/// of its chapters'.
/// <para>
/// With no verdicts composed the port answers that it cannot, not that no sweep ever ran.
/// </para>
/// </summary>
public sealed class SyncVerdictDriftUnitSource(IDevbookSyncVerdicts? verdicts) : IDriftUnitSource
{
    public bool IsAvailable => verdicts is not null;

    public IReadOnlyList<DriftUnit> Units(InsightsRepository repository)
    {
        ArgumentNullException.ThrowIfNull(repository);

        if (verdicts is null || string.IsNullOrWhiteSpace(repository.FullName)) return [];

        return Units(repository.Alias, verdicts.ForRepository(repository.FullName));
    }

    internal static IReadOnlyList<DriftUnit> Units(string alias, IReadOnlyList<DevbookSyncVerdict> recorded) =>
    [
        .. recorded
            .Where(verdict => !string.IsNullOrWhiteSpace(verdict.Unit))
            .GroupBy(verdict => verdict.Unit.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(unit => unit
                .OrderByDescending(verdict => verdict.IsUnitRoot)
                .ThenByDescending(verdict => verdict.RecordedAt)
                .First())
            .Select(verdict => new DriftUnit(
                alias,
                verdict.Unit.Trim(),
                verdict.UnitKind,
                verdict.Sync,
                verdict.SyncFrom,
                verdict.UnitVerdict,
                verdict.Action,
                verdict.Link,
                verdict.RecordedAt))
    ];
}
