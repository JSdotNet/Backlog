using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Domain;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

/// <summary>
/// The To Event route's Spotted event, in the series of its watched page or a new one
/// (<c>.devbook/domain/inbox/features.md#route-to-event</c>).
/// <para>
/// The series is saved before the event, so an event never names a series that was not
/// written; a series written for an event that then failed to save is an empty series the
/// person can still see, which costs less than an event pointing nowhere.
/// </para>
/// </summary>
/// <remarks>Transient: a host may send it from any scope, and it holds only the two repositories.</remarks>
public sealed class SpotKnowledgeEventHandler(IKnowledgeEventRepository events, IEventSeriesRepository series)
    : ICommandHandler<SpotKnowledgeEvent.Command, Result<SpotKnowledgeEvent.Response>>
{
    public async Task<Result<SpotKnowledgeEvent.Response>> Handle(SpotKnowledgeEvent.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var created = KnowledgeEvent.Create(Guid.CreateVersion7(), command.Title);
        return created switch
        {
            Ok<KnowledgeEvent>(var knowledgeEvent) => await SpottedAsync(knowledgeEvent).ConfigureAwait(false),
            Failure failure => failure,
        };

        async Task<Result<SpotKnowledgeEvent.Response>> SpottedAsync(KnowledgeEvent knowledgeEvent)
        {
            var linkRefusedVerdict = knowledgeEvent.SetLink(command.Link);
            if (linkRefusedVerdict is Failure linkRefusedFailure) return linkRefusedFailure;
            var datesRefusedVerdict = SetFoundDates(knowledgeEvent, command.Start, command.End);
            if (datesRefusedVerdict is Failure datesRefusedFailure) return datesRefusedFailure;
            var placeRefusedVerdict = knowledgeEvent.SetPlace(PlaceOf(command.Place));
            if (placeRefusedVerdict is Failure placeRefusedFailure) return placeRefusedFailure;

            var (seriesId, started) = await SeriesForAsync(command, cancellationToken).ConfigureAwait(false);
            var seriesRefusedVerdict = knowledgeEvent.SetSeries(seriesId);
            if (seriesRefusedVerdict is Failure seriesRefusedFailure) return seriesRefusedFailure;

            await events.SaveAsync(knowledgeEvent, cancellationToken).ConfigureAwait(false);

            return new SpotKnowledgeEvent.Response(knowledgeEvent.Id, seriesId, started);
        }
    }

    /// <summary>The found dates, read from the event page. What a rule refuses is let go rather
    /// than the route: a start whose time has no offset keeps its day, and an end the start
    /// does not precede is dropped. A start alone with its source is never refused, so the
    /// answer is a Failure only if a rule changes.</summary>
    private static Result SetFoundDates(KnowledgeEvent knowledgeEvent, EventDateDto? start, EventDateDto? end)
    {
        if (DateOf(start) is not { } from) return Result.Success();

        return knowledgeEvent.SetDates(new FoundDates(from, DateOf(end))) switch
        {
            Ok ok => ok,
            Failure => knowledgeEvent.SetDates(new FoundDates(from, End: null)),
        };
    }

    /// <summary>Dates read from the event page.</summary>
    private sealed record FoundDates(EventDateDto? Start, EventDateDto? End) : IEventDatesSpec
    {
        public DateSource? Source => DateSource.EventPage;
    }

    /// <summary>The date as found, or its day alone when its time breaks a rule; none for none.</summary>
    private static EventDateDto? DateOf(EventDateDto? date)
    {
        if (date is null) return null;

        return EventDate.Create(date.Date, date.Time, date.UtcOffset) switch
        {
            Ok<EventDate> => date,
            Failure => new EventDateDto(date.Date),
        };
    }

    // A non-blank venue with no address is never refused, so the Failure arm is the no-place
    // answer the caller already handles rather than a throw (app-defaults ADR 0006).
    private static Place? PlaceOf(string? written)
    {
        if (string.IsNullOrWhiteSpace(written)) return null;
        if (string.Equals(written.Trim(), "Online", StringComparison.OrdinalIgnoreCase)) return Place.Online;

        return Place.AtVenue(written) switch
        {
            Ok<Place>(var venue) => venue,
            Failure => null,
        };
    }

    /// <summary>The series whose page is the watched page, or a new one named after it; none
    /// without a page.</summary>
    private async Task<(Guid? Id, bool Started)> SeriesForAsync(SpotKnowledgeEvent.Command command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.SeriesPage)) return (null, false);

        var page = command.SeriesPage.Trim();
        var known = await series.ListAsync(cancellationToken).ConfigureAwait(false);
        if (known.FirstOrDefault(each => SamePage(each.Link, page)) is { } match) return (match.Id, false);

        var name = string.IsNullOrWhiteSpace(command.SeriesPageTitle) ? HostOf(page) : command.SeriesPageTitle;

        // The name is the page's title or its host, never blank, so the Failure arm is the
        // no-series answer above rather than a throw (app-defaults ADR 0006).
        return EventSeries.Create(Guid.CreateVersion7(), new StartEventSeries.Command(name, Organiser: null, Link: page)) switch
        {
            Ok<EventSeries>(var started) => await SavedAsync(started).ConfigureAwait(false),
            Failure => (null, false),
        };

        async Task<(Guid? Id, bool Started)> SavedAsync(EventSeries started)
        {
            await series.SaveAsync(started, cancellationToken).ConfigureAwait(false);
            return (started.Id, true);
        }
    }

    /// <summary>Two links name the same page when they differ only in case or a trailing
    /// slash: <c>https://TECHORAMA.nl</c> is <c>https://techorama.nl/</c>.</summary>
    internal static bool SamePage(string? link, string page) =>
        link is not null && string.Equals(Normalized(link), Normalized(page), StringComparison.OrdinalIgnoreCase);

    private static string Normalized(string link) => link.Trim().TrimEnd('/');

    /// <summary>A name for a page that gave no title: its host, without <c>www.</c>, or the
    /// link itself when it is no address.</summary>
    private static string HostOf(string page)
    {
        if (!Uri.TryCreate(page, UriKind.Absolute, out var uri) || uri.Host.Length == 0) return page;

        return uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host;
    }
}
