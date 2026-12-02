using Backlog.Infrastructure.Web.Feeds;
using Backlog.Modules.Capture.Ports;

namespace Backlog.Modules.Capture.Adapters.Feeds;

/// <summary>A feed's entries in Capture's words: what
/// <see cref="FeedReader"/> read, as the run's <see cref="CapturedEntry"/>.</summary>
internal static class FeedEntries
{
    public static IReadOnlyList<CapturedEntry> Captured(IReadOnlyList<FeedEntry> entries) =>
        [.. entries.Select(entry => new CapturedEntry(entry.Id, entry.Title, entry.Url, entry.Body, entry.PublishedAt))];
}
