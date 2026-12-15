using Backlog.Modules.Events.Abstractions;
using Backlog.Modules.Events.DomainModels;

namespace Backlog.Modules.Events.Services;

/// <summary>
/// Answers <see cref="IKnowledgeEvents"/> over the two repositories: the To Event route's
/// Spotted event, in the series of its watched page or a new one
/// (<c>.devbook/domain/inbox/features.md#route-to-event</c>).
/// <para>
/// The series is saved before the event, so an event never names a series that was not
/// written; a series written for an event that then failed to save is an empty series the
/// person can still see, which costs less than an event pointing nowhere.
/// </para>
/// </summary>
internal sealed class KnowledgeEvents(
    IKnowledgeEventRepository events,
    IEventSeriesRepository series,
    KnowledgeEventSaved? saved = null) : IKnowledgeEvents
{
    public async Task<Result<SpottedKnowledgeEventDto>> SpotAsync(SpotKnowledgeEventDto request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var created = KnowledgeEvent.Create(Guid.CreateVersion7(), request.Title);
        return created switch
        {
            Ok<KnowledgeEvent>(var knowledgeEvent) => await SpottedAsync(knowledgeEvent).ConfigureAwait(false),
            Error error => error,
            Failure failure => failure,
        };

        async Task<Result<SpottedKnowledgeEventDto>> SpottedAsync(KnowledgeEvent knowledgeEvent)
        {
            var linkRefusedVerdict = knowledgeEvent.SetLink(request.Link);
            if (linkRefusedVerdict is Error linkRefused) return linkRefused;
            if (linkRefusedVerdict is Failure linkRefusedFailure) return linkRefusedFailure;
            var datesRefusedVerdict = SetFoundDates(knowledgeEvent, request.Start, request.End);
            if (datesRefusedVerdict is Error datesRefused) return datesRefused;
            if (datesRefusedVerdict is Failure datesRefusedFailure) return datesRefusedFailure;
            var placeRefusedVerdict = knowledgeEvent.SetPlace(PlaceOf(request.Place));
            if (placeRefusedVerdict is Error placeRefused) return placeRefused;
            if (placeRefusedVerdict is Failure placeRefusedFailure) return placeRefusedFailure;

            var (seriesId, started) = await SeriesForAsync(request, cancellationToken).ConfigureAwait(false);
            var seriesRefusedVerdict = knowledgeEvent.SetSeries(seriesId);
            if (seriesRefusedVerdict is Error seriesRefused) return seriesRefused;
            if (seriesRefusedVerdict is Failure seriesRefusedFailure) return seriesRefusedFailure;

            await events.SaveAsync(knowledgeEvent, cancellationToken).ConfigureAwait(false);
            saved?.Raise();

            return new SpottedKnowledgeEventDto(knowledgeEvent.Id, seriesId, started);
        }
    }

    /// <summary>The found dates, read from the event page. What a rule refuses is let go rather
    /// than the route: a start whose time has no offset keeps its day, and an end the start
    /// does not precede is dropped. A start alone with its source is never refused, so the
    /// answer is an Error only if a rule changes.</summary>
    private static Result SetFoundDates(KnowledgeEvent knowledgeEvent, EventDateDto? start, EventDateDto? end)
    {
        if (DateOf(start) is not { } from) return Result.Success();

        return knowledgeEvent.SetDates(from, DateOf(end), DateSource.EventPage) switch
        {
            Ok ok => ok,
            Error => knowledgeEvent.SetDates(from, null, DateSource.EventPage),
        };
    }

    private static EventDate? DateOf(EventDateDto? date)
    {
        if (date is null) return null;

        var exact = EventDate.Create(date.Date, date.Time, date.UtcOffset);
        return exact switch
        {
            Ok<EventDate>(var value) => value,
            Error => DayOf(date.Date),
        };
    }

    // A date with no time is never refused, so the Error arm is the no-date answer the
    // caller already handles rather than a throw (app-defaults ADR 0005).
    private static EventDate? DayOf(DateOnly day) =>
        EventDate.Create(day, null, null) switch
        {
            Ok<EventDate>(var value) => value,
            Error => null,
        };

    // A non-blank venue with no address is never refused, so the Error arm is the no-place
    // answer the caller already handles rather than a throw (app-defaults ADR 0005).
    private static Place? PlaceOf(string? written)
    {
        if (string.IsNullOrWhiteSpace(written)) return null;
        if (string.Equals(written.Trim(), "Online", StringComparison.OrdinalIgnoreCase)) return Place.Online;

        return Place.AtVenue(written) switch
        {
            Ok<Place>(var venue) => venue,
            Error => null,
        };
    }

    /// <summary>The series whose page is the watched page, or a new one named after it; none
    /// without a page.</summary>
    private async Task<(Guid? Id, bool Started)> SeriesForAsync(SpotKnowledgeEventDto request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.SeriesPage)) return (null, false);

        var page = request.SeriesPage.Trim();
        var known = await series.ListAsync(cancellationToken).ConfigureAwait(false);
        if (known.FirstOrDefault(each => SamePage(each.Link, page)) is { } match) return (match.Id, false);

        var name = string.IsNullOrWhiteSpace(request.SeriesPageTitle) ? HostOf(page) : request.SeriesPageTitle;

        // The name is the page's title or its host, never blank, so the Error arm is the
        // no-series answer above rather than a throw (app-defaults ADR 0005).
        return EventSeries.Create(Guid.CreateVersion7(), name, organiser: null, link: page) switch
        {
            Ok<EventSeries>(var started) => await SavedAsync(started).ConfigureAwait(false),
            Error => (null, false),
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
