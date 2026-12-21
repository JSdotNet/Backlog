using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The handler of the <c>RecordTaskUsage</c> use case, whose request
/// <c>Backlog.Modules.Work.Contracts</c> publishes for the screens and modules that send it
/// (local ADR 0085 §6, §7).</summary>
public sealed class RecordTaskUsageHandler(ITaskRepository entries)
    : ICommandHandler<RecordTaskUsage.Command>
{
    /// <summary>Records a usage event. A usage event is no edit and restamps nothing, so a
    /// refused save only means somebody saved the entry in between: the handler reads it again
    /// and records the event on that version, once. A caller recording usage after a write that
    /// landed — a comment — must not be told the write failed.</summary>
    public async Task Handle(RecordTaskUsage.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        try
        {
            await RecordAsync(command, cancellationToken);
        }
        catch (StaleTaskWriteException)
        {
            await RecordAsync(command, cancellationToken);
        }
    }

    private async Task RecordAsync(RecordTaskUsage.Command command, CancellationToken cancellationToken)
    {
        var entry = await entries.GetAsync(command.Id, cancellationToken);
        if (entry is null) return;

        entry.RecordUsage(command.Action);

        // Noting a use changes nothing a person would take back, so the change
        // journal skips it (local ADR 0086 §7).
        using (ChangeContext.Unjournalled())
        {
            await entries.SaveAsync(entry, cancellationToken);
        }
    }
}
