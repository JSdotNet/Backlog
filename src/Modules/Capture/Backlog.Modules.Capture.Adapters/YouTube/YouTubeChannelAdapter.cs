using Backlog.Infrastructure.Web.Feeds;
using Backlog.Infrastructure.Web.YouTube;
using Backlog.Modules.Capture.Abstractions;
using Backlog.Modules.Capture.Abstractions.DataTransferObjects;
using Backlog.Modules.Capture.Adapters.Feeds;
using Backlog.Modules.Capture.Ports;

namespace Backlog.Modules.Capture.Adapters.YouTube;

/// <summary>
/// Answers <see cref="ICaptureSourceAdapter"/> for a YouTube channel through its Atom feed (no API key,
/// the fifteen most recent uploads). <see cref="YouTubeChannelPages"/> turns what was pasted into the
/// feed URL; a handle or custom page is fetched once, with the consent cookie, for its channel id.
/// </summary>
internal sealed class YouTubeChannelAdapter(FeedFetcher fetcher) : ICaptureSourceAdapter
{
    public CaptureSourceKind Kind => CaptureSourceKind.YouTube;

    public Task<CaptureSourceFindings> RunAsync(MonitoredSource source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        return SourceTargets.ReadAllAsync(source, ReadTargetAsync, cancellationToken);
    }

    private async Task<TargetReading> ReadTargetAsync(string target, CancellationToken cancellationToken)
    {
        var feed = YouTubeChannelPages.FeedUrlFor(target);

        if (feed is null)
        {
            var page = await fetcher.GetAsync(YouTubeChannelPages.PageUrlFor(target), YouTubeChannelPages.ConsentHeaders, cancellationToken).ConfigureAwait(false);
            var channelId = YouTubeChannelPages.ChannelIdIn(page.Text);

            if (channelId is null) return TargetReading.Remark("could not find a channel id");

            feed = YouTubeChannelPages.FeedUrlForChannel(channelId);
        }

        var document = await fetcher.GetAsync(feed, cancellationToken).ConfigureAwait(false);

        var xml = document.OpenRead();
        await using var _ = xml.ConfigureAwait(false);
        return new TargetReading(FeedEntries.Captured(FeedReader.Read(xml, document.Url)));
    }
}
