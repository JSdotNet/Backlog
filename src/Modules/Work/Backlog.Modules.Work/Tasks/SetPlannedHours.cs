using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The handler of the <c>SetPlannedHours</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes for the screens and modules that send it
/// (local ADR 0085 §6, §7).</summary>
public sealed class SetPlannedHoursHandler(ITaskRepository entries)
    : ICommandHandler<SetPlannedHours.Command, Result<SetPlannedHours.Response>>
{
    /// <summary>The code a refused figure fails with: the id of the rule it broke, so the
    /// editor's planned-hours form puts the message on the field that carries the rule
    /// (local ADR 0079). Displayed rather than branched on, so it is not one of
    /// <c>TaskEntryErrorCodes</c>.</summary>
    public static string InvalidHoursCode => PlannedHoursRules.WithinADay.Id;

    public static readonly Error NotFound = Error.NotFound(
        "entry.not_found",
        "That entry no longer exists.");

    public Task<Result<SetPlannedHours.Response>> Handle(SetPlannedHours.Command command, CancellationToken cancellationToken = default) =>
        StaleWriteRefusal.Run(() => HandleCore(command, cancellationToken));

    private async Task<Result<SetPlannedHours.Response>> HandleCore(SetPlannedHours.Command command, CancellationToken cancellationToken)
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
        return new SetPlannedHours.Response(entry.ToView());
    }

    // In the rule's own words, as the editor's planned-hours form says it: one rule, one
    // sentence (local ADR 0079).
    private static Error InvalidHours(PlannedHoursDto block) => PlannedHoursBlock.Refusal(block.Hours);
}
