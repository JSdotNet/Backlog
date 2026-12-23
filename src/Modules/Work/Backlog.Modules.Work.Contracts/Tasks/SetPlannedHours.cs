using System.ComponentModel.DataAnnotations;

using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;

using JSdotNet.Domain.Rules;
using JSdotNet.Validation;

using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Work.Contracts.Tasks;

/// <summary>The <c>SetPlannedHours</c> use case's request and response, published so the screens and the
/// other modules send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>SetPlannedHoursHandler</c> (local ADR 0085 §6, §7).</summary>
public static class SetPlannedHours
{
    /// <summary>
    /// Sets the hours the person has set aside for a task on given days, replacing the
    /// whole list — an empty one clears it.
    /// <para>
    /// A use case of its own rather than a token in the text, for the reason the Devbook
    /// references have one: the blocks are the task's own field, which the text save
    /// neither writes nor clears. They are the person's plan for the Calendar, and no
    /// roadmap rule reads them.
    /// </para>
    /// <para>
    /// Validatable: the handler pipeline refuses a missing list, and a figure out of a day by the
    /// rule's own id, before the task is loaded (local ADR 0085 §12). The handler still judges every
    /// figure, for a caller that runs it without the pipeline. Its metadata is registered by
    /// <see cref="WorkContractsValidation.AddWorkContractsValidation"/>, since this assembly declares it.
    /// </para>
    /// </summary>
    [ValidatableType]
    public sealed record Command(
        Guid Id,
        [Required] [Rule<PlannedHoursWithinADayOnCommand>] IReadOnlyList<PlannedHoursDto> Blocks);

    /// <summary>The task as it stands once its planned hours are set.</summary>
    public sealed record Response(TaskView Entry);
}

/// <summary>
/// Asks <see cref="PlannedHoursRules.WithinADay"/> about the command's figures, each rounded to
/// quarters of an hour as the block keeps it: the first one the rule refuses, else the first
/// one. An empty list — a clear — and a missing one, which <c>[Required]</c> refuses, are
/// nothing to judge.
/// </summary>
public sealed class PlannedHoursWithinADayOnCommand : RuleAdapter<SetPlannedHours.Command, decimal>
{
    /// <inheritdoc />
    protected override Guard<decimal> Guard => PlannedHoursRules.WithinADay;

    /// <inheritdoc />
    protected override bool TryMap(SetPlannedHours.Command model, out decimal input)
    {
        ArgumentNullException.ThrowIfNull(model);
        var rounded = model.Blocks?.Select(block => PlannedHoursRules.Kept(block.Hours)).ToList() ?? [];
        input = rounded.FirstOrDefault(hours => !Guard.Check(hours), rounded.FirstOrDefault());
        return rounded.Count > 0;
    }
}
