using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Domain;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Events;

/// <summary>
/// Built whole on the aggregate before anything is saved, so a field the rules refuse leaves no half-filled
/// event behind, and a series its name would start is saved only once the event holds. One announcement for
/// the lot, after the commit: the sync loop pushes whatever changed. The address is not looked up here.
/// </summary>
public sealed partial class AddDetailedKnowledgeEventHandler(
    IKnowledgeEventRepository events,
    IEventSeriesRepository series,
    KnowledgeEventViews views,
    TimeProvider clock,
    KnowledgeEventChangeNotice? saved = null,
    ILogger<AddDetailedKnowledgeEventHandler>? log = null)
    : ICommandHandler<AddDetailedKnowledgeEvent.Command, Result<KnowledgeEventDto>>
{
    private readonly ILogger _log = log ?? NullLogger<AddDetailedKnowledgeEventHandler>.Instance;

    public async Task<Result<KnowledgeEventDto>> Handle(AddDetailedKnowledgeEvent.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var request = command.Event ?? throw new ArgumentException("The command carries the event to add.", nameof(command));

        var created = KnowledgeEvent.Create(Guid.CreateVersion7(clock.GetUtcNow()), request.Title);
        return created switch
        {
            Ok<KnowledgeEvent>(var added) => await FilledAsync(added).ConfigureAwait(false),
            Failure failure => failure,
        };

        async Task<Result<KnowledgeEventDto>> FilledAsync(KnowledgeEvent added)
        {
            var filledErrorVerdict = EventInput.Fill(added, request);
            if (filledErrorVerdict is Failure filledErrorFailure) return filledErrorFailure;

            var joined = await SeriesNamedAsync(request.SeriesName, cancellationToken).ConfigureAwait(false);
            return joined switch
            {
                Ok<(EventSeries Series, bool IsNew)?>(var seriesNamed) => await SavedAsync(added, seriesNamed).ConfigureAwait(false),
                Failure failure => failure,
            };
        }

        async Task<Result<KnowledgeEventDto>> SavedAsync(KnowledgeEvent added, (EventSeries Series, bool IsNew)? seriesNamed)
        {
            // A store with no transaction keeps a series started here if the event's save then fails, and
            // a series has no delete. It is announced either way, so the sync loop pushes it within seconds
            // rather than on its next tick. Inside a unit of work the series rolls back with the event, and
            // so does the announcement, which waits for a commit that never comes.
            var startedSeries = false;
            try
            {
                if (seriesNamed is { } named)
                {
                    // Nothing refuses a series, so this is checked before the new one is saved.
                    var refusedVerdict = added.SetSeries(named.Series.Id);
                    if (refusedVerdict is Failure refusedFailure) return refusedFailure;

                    if (named.IsNew)
                    {
                        await series.SaveAsync(named.Series, cancellationToken).ConfigureAwait(false);
                        startedSeries = true;
                    }
                }

                await events.SaveAsync(added, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                if (startedSeries) AnnounceBestEffort();
                throw;
            }

            return await views.ReadAsync(added, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Announces a save on the way out of a failed write. A subscriber that throws here
    /// is logged, so the store's failure stays the one the caller sees.</summary>
    private void AnnounceBestEffort()
    {
        try
        {
            saved?.Raise();
        }
#pragma warning disable CA1031 // The write's own failure is rethrown; this one must not replace it.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogSeriesAnnouncementFailed(_log, exception);
        }
    }

    /// <summary>The series a new event names by <paramref name="name"/>: the one series with that
    /// name, trimmed and without regard to case; a new one, not saved yet, when none has it; or
    /// <c>event_series.ambiguous</c> when two or more have it. Null for no name.</summary>
    private async Task<Result<(EventSeries Series, bool IsNew)?>> SeriesNamedAsync(string? name, CancellationToken cancellationToken)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed)) return Result.Success<(EventSeries, bool)?>(null);

        var matches = (await series.ListAsync(cancellationToken).ConfigureAwait(false))
            .Where(s => string.Equals(s.Name.Trim(), trimmed, StringComparison.OrdinalIgnoreCase))
            .Take(2)
            .ToList();

        if (matches.Count > 1) return Result.Failure<(EventSeries, bool)?>(EventsErrors.SeriesNameAmbiguous(trimmed));
        if (matches.Count == 1) return Result.Success<(EventSeries, bool)?>((matches[0], false));

        var started = EventSeries.Create(Guid.CreateVersion7(clock.GetUtcNow()), new StartEventSeries.Command(trimmed));
        return started switch
        {
            Ok<EventSeries>(var newSeries) => Result.Success<(EventSeries, bool)?>((newSeries, true)),
            Failure failure => failure,
        };
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Announcing an event series saved before a failed event save failed.")]
    private static partial void LogSeriesAnnouncementFailed(ILogger logger, Exception exception);
}
