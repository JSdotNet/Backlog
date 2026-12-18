using Backlog.Infrastructure.Web;
using Backlog.Infrastructure.Web.Feeds;
using Backlog.Infrastructure.Web.Html;
using Backlog.Infrastructure.Web.SchemaOrg;
using Backlog.Modules.Capture.Abstractions;
using Backlog.Modules.Capture.Abstractions.DataTransferObjects;
using Backlog.Modules.Capture.Adapters.Feeds;
using Backlog.Modules.Capture.Ports;

namespace Backlog.Modules.Capture.Adapters.EventPages;

/// <summary>
/// Answers <see cref="ICaptureSourceAdapter"/> for a watched event page: each upcoming edition becomes an
/// entry with its dates and place, read by <see cref="SchemaOrgEvents"/>, one hop to
/// <see cref="EventPageHtml.RegistrationLinkIn"/>, then <see cref="PageDates"/>.
/// "Today", for which editions have passed, is the reader's local day, not UTC's.
/// </summary>
/// <remarks>
/// Rule: .devbook/domain/capture/requirements.md#requirement-the-monitor-takes-the-first-step-that-gives-an-edition-to-come
/// </remarks>
internal sealed class EventPageAdapter(FeedFetcher fetcher, TimeProvider clock) : ICaptureSourceAdapter
{
    public CaptureSourceKind Kind => CaptureSourceKind.EventPage;

    public Task<CaptureSourceFindings> RunAsync(MonitoredSource source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        return SourceTargets.ReadAllAsync(source, ReadTargetAsync, cancellationToken);
    }

    private async Task<TargetReading> ReadTargetAsync(string target, CancellationToken cancellationToken)
    {
        var typed = WebAddresses.Parse(target);
        var page = await fetcher.GetAsync(typed, cancellationToken).ConfigureAwait(false);
        var html = page.Text;
        var watched = new WatchedPage(EventPageUrls.PageId(typed), EventPageHtml.TitleOf(html));
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

        var onPage = SchemaOrgEvents.In(html);

        if (EventPageEntries.FromSchema(onPage, page.Url, watched.Url, watched, today) is { } fromPage) return fromPage;

        var lastPassed = EventPageEntries.LastDayOf(onPage);
        string? hopFailure = null;

        if (EventPageHtml.RegistrationLinkIn(html, page.Url) is { } registration)
        {
            try
            {
                var listing = await fetcher.GetAsync(registration, cancellationToken).ConfigureAwait(false);
                var listed = SchemaOrgEvents.In(listing.Text);

                if (EventPageEntries.FromSchema(listed, listing.Url, listing.Url.AbsoluteUri, watched, today) is { } fromListing) return fromListing;

                lastPassed = Later(lastPassed, EventPageEntries.LastDayOf(listed));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // The page's own text is still to be read; this is only worth
                // a word if that finds nothing either.
                hopFailure = $"its registration page {registration.AbsoluteUri} could not be read: {ex.Message.TrimEnd('.')}";
            }
        }

        var inText = PageDates.In(EventPageHtml.TextOf(html));

        if (EventPageEntries.FromText(inText, watched, today) is { } fromText) return fromText;

        // A date was read, only every one had passed: the reader is owed the
        // reason nothing arrived, not a dateless item for a page that has dates.
        // A failed hop is named beside it only when the text had no date
        // either, since then the next edition may be behind that link.
        if (Later(lastPassed, EventPageEntries.LastDayOf(inText)) is { } ended)
        {
            return EventPageEntries.Passed(ended, inText.Count == 0 ? hopFailure : null);
        }

        return new TargetReading([EventPageEntries.Undated(watched)], hopFailure);
    }

    private static DateOnly? Later(DateOnly? one, DateOnly? other) =>
        one is null ? other : other is null ? one : one > other ? one : other;
}
