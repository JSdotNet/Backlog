using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

public sealed class SetEventSeriesHandler(IEventSeriesRepository series, KnowledgeEventEdits edits)
    : ICommandHandler<SetEventSeries.Command, Result<KnowledgeEventDto>>
{
    public async Task<Result<KnowledgeEventDto>> Handle(SetEventSeries.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.SeriesId is { } named && await series.GetAsync(named, cancellationToken).ConfigureAwait(false) is null)
            return EventsErrors.SeriesNotFound(named);

        return await edits.ChangeAsync(command.Id, e => e.SetSeries(command.SeriesId), cancellationToken).ConfigureAwait(false);
    }
}
