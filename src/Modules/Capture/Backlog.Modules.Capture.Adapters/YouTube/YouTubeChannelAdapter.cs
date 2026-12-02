using Backlog.Infrastructure.Web.Feeds;
using Backlog.Infrastructure.Web.YouTube;
using Backlog.Modules.Capture.Abstractions;
using Backlog.Modules.Capture.Abstractions.DataTransferObjects;
using Backlog.Modules.Capture.Adapters.Feeds;
using Backlog.Modules.Capture.Ports;

namespace Backlog.Modules.Capture.Adapters.YouTube;

/// <summary>
/// Answers <see cref="ICaptureSourceAdapter"/> for a YouTube channel through
/// the channel's own Atom feed — no API key, no quota, and the feed carries
/// the fifteen most recent uploads, which is what "new on the channel" means
/// on a button press.
/// <para>
/// The work is turning what a person pasted into that feed's URL, which
/// <see cref="YouTubeChannelPages"/> reads: a feed URL, a channel URL or a bare
/// id names the feed directly; anything else is a page fetched once, with the
/// consent cookie only that fetch carries, and its channel id read out.
/// </para>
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
