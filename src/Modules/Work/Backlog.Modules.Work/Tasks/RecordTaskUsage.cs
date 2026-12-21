using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The <c>RecordTaskUsage</c> use case, one file (local ADR 0085 §6).</summary>
public static class RecordTaskUsage
{
    /// <summary>
    /// Notes that an entry was actually used for something — copied into a prompt,
    /// handed to an agent. This is what makes the Insights context's
    /// <c>AIWorkLogged</c> signal possible (see <c>.devbook/domain/work/dependencies.md</c>), so it
    /// is recorded on the entry rather than left in a log nobody reads.
    /// </summary>
    public sealed record Command(Guid Id, string Action);

    public sealed class Handler(ITaskRepository entries)
        : ICommandHandler<Command>
    {
        public async Task Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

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
}
