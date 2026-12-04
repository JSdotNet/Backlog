using Backlog.Modules.Work.Abstractions.Tasks;
using JSdotNet.Domain.Rules;
using JSdotNet.Domain.Validation;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Work.UI.Tasks;

/// <summary>
/// One planned-hours change in the Tasks editor: hours set aside on a day, or none to take
/// the day's block away. The figure carries the task's own rule, so the editor refuses it
/// in the rule's words before the save (local ADR 0079).
/// <para>
/// Declared in a <c>.cs</c> file and <see cref="ValidatableTypeAttribute"/>: the validation
/// source generator skips a model declared in a <c>.razor</c> file without a word.
/// </para>
/// </summary>
[ValidatableType]
public sealed class PlannedHoursForm
{
    /// <summary>The day the hours are set aside on.</summary>
    public DateOnly On { get; set; }

    /// <summary>The hours, or null to take the day's block away.</summary>
    [Rule<PlannedHoursWithinADayOnForm>]
    public decimal? Hours { get; set; }
}

/// <summary>Asks <see cref="PlannedHoursRules.WithinADay"/> about the form's figure; no figure is a removal and nothing to judge.</summary>
public sealed class PlannedHoursWithinADayOnForm : RuleAdapter<PlannedHoursForm, decimal>
{
    /// <inheritdoc />
    protected override Guard<decimal> Guard => PlannedHoursRules.WithinADay;

    /// <inheritdoc />
    protected override bool TryMap(PlannedHoursForm model, out decimal input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = model.Hours.GetValueOrDefault();
        return model.Hours is not null;
    }
}
