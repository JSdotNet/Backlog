using Backlog.Modules.Devbook.Abstractions;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// What a decision record's Consequence shows for a debt record it links: the debt's
/// severity and its rung on the debt ladder.
/// </summary>
/// <param name="Path">The debt record's path as the catalog holds it.</param>
/// <param name="Severity">The <c>severity</c> field on the convention's scale; null when
/// missing or off it.</param>
/// <param name="Lifecycle">The rung; null while Devbook status is switched off, or when
/// the state is off the ladder.</param>
public sealed record DecisionDebtBadge(string Path, DevbookDebtSeverity? Severity, DevbookDebtLifecycle? Lifecycle)
{
    /// <summary>
    /// The badge for the debt record at <paramref name="debtPath"/>, or null when the
    /// catalog holds no debt record there — a link that resolves to nothing still renders
    /// as a link, with no badge. The stored state wins over the file's own
    /// <c>status</c> (local ADRs 0089 §9 and 0090 §2); with status switched off neither is
    /// drawn, as everywhere else status is.
    /// </summary>
    public static DecisionDebtBadge? For(string debtPath, Arc42DevbookCatalog? catalog, C4RecordStates? states, bool statusShown)
    {
        ArgumentNullException.ThrowIfNull(debtPath);

        if (catalog is null || !DevbookDocument.IsDebtRecordPath(debtPath)) return null;

        var debt = catalog.Documents.FirstOrDefault(document =>
            DevbookDocument.IsDebtRecordPath(document.Path) && DevbookPath.Matches(document.Path, debtPath));
        if (debt is null) return null;

        var lifecycle = statusShown ? (states ?? C4RecordStates.None).Apply(debt).DebtLifecycle : null;
        return new DecisionDebtBadge(debt.Path, debt.Severity, lifecycle);
    }
}
