using System.ComponentModel.DataAnnotations;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;
using JSdotNet.Domain.Rules;
using JSdotNet.Validation;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The <c>SetPlannedHours</c> use case, one file (local ADR 0085 §6).</summary>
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
    /// figure, for a caller that runs it without the pipeline.
    /// </para>
    /// </summary>
    [ValidatableType]
    public sealed record Command(
        Guid Id,
        [Required] [Rule<PlannedHoursWithinADayOnCommand>] IReadOnlyList<PlannedHoursDto> Blocks);

    public sealed class Handler(ITaskRepository entries)
        : ICommandHandler<Command, Result<TaskItemDto>>
    {
        /// <summary>The code a refused figure fails with: the id of the rule it broke, so the
        /// editor's planned-hours form puts the message on the field that carries the rule
        /// (local ADR 0079). Displayed rather than branched on, so it is not one of
        /// <c>TaskEntryErrorCodes</c>.</summary>
        public static string InvalidHoursCode => PlannedHoursRules.WithinADay.Id;

        public static readonly Error NotFound = Error.NotFound(
            "entry.not_found",
            "That entry no longer exists.");

        public async Task<Result<TaskItemDto>> Handle(
            Command command,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            // Read before the entry is loaded, so a figure the aggregate would refuse
            // fails as a value naming what was wrong rather than as its exception.
            var blocks = new List<PlannedHoursBlock>();
            foreach (var block in command.Blocks)
            {
                if (PlannedHoursBlock.TryCreate(block.On, block.Hours) is not { } made) return InvalidHours(block);
                blocks.Add(made);
            }

            var entry = await entries.GetAsync(command.Id, cancellationToken);
            if (entry is null) return NotFound;

            entry.SetPlannedHours(blocks);

            await entries.SaveAsync(entry, cancellationToken);
            return entry.ToDto();
        }

        // In the rule's own words, as the editor's planned-hours form says it: one rule, one
        // sentence (local ADR 0079).
        private static Error InvalidHours(PlannedHoursDto block) => PlannedHoursBlock.Refusal(block.Hours);
    }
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
        var rounded = model.Blocks?.Select(block => PlannedHoursBlock.Kept(block.Hours)).ToList() ?? [];
        input = rounded.FirstOrDefault(hours => !Guard.Check(hours), rounded.FirstOrDefault());
        return rounded.Count > 0;
    }
}
