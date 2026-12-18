
namespace Backlog.Modules.Work.UI.Tasks;

/// <summary>
/// What one field changed across a set of rows actually did.
/// </summary>
/// <remarks>Feature: .devbook/domain/work/features.task.md#bulk-editing. A value, never an
/// exception (<c>.devbook/arc42/adr/guidelines/0004-result-objects-for-expected-failures.md</c>):
/// a refused row neither stops the rest nor unwinds the rows already saved.</remarks>
/// <param name="Updated">Rows whose text was rewritten and saved.</param>
/// <param name="Unchanged">Rows already at the value asked for, skipped rather than saved again.</param>
/// <param name="Failures">Rows the store would not take, one entry each.</param>
public sealed record BulkEditOutcome(
    int Updated,
    int Unchanged,
    IReadOnlyList<BulkEditFailure> Failures)
{
    /// <summary>Nothing was selected, so nothing happened. Every bulk method is
    /// safe to call over an empty selection and this is what it answers with.</summary>
    public static readonly BulkEditOutcome Nothing = new(0, 0, []);

    /// <summary>How many rows the change was asked about.</summary>
    public int Total => Updated + Unchanged + Failures.Count;
}

/// <summary>One row the store would not take, and why. The row is named by the
/// same id the list addresses it by, and its title travels along so a message
/// can say which entry it was without resolving anything.</summary>
/// <param name="Id">The row, as the list names it.</param>
/// <param name="Title">What the row is called, for a sentence a reader can act on.</param>
/// <param name="Error">Why, as data.</param>
public readonly record struct BulkEditFailure(string Id, string Title, Error Error);
