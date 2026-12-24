using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

/// <summary>
/// The Harvest Task Policy's daily filing (<see cref="HarvestTaskPolicy.FileDueAsync"/>), as the command the
/// Desktop clock, <see cref="HarvestTaskWorker"/>, sends from a scope of its own per check: the harvest task of
/// every event due on <see cref="Command.Today"/>, filed and linked. Its saves are announced once, after the
/// last. Sent by the worker only.
/// </summary>
public static class FileDueHarvestTasks
{
    /// <param name="Today">The desktop's local date.</param>
    [OutsideUnitOfWork("Files each due event's harvest task through Work's CreateTaskIfAbsent command, which runs in its own unit of work, and links it on the event, one event at a time, so one event's fault leaves the others filed.")]
    public sealed record Command(DateOnly Today);

    /// <summary>How many harvest tasks were filed.</summary>
    public sealed record Response(int Filed);

    public sealed class Handler(HarvestTaskPolicy policy) : ICommandHandler<Command, Response>
    {
        public async Task<Response> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            return new(await policy.FileDueAsync(command.Today, cancellationToken).ConfigureAwait(false));
        }
    }
}
