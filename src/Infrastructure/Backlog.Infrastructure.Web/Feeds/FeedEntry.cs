namespace Backlog.Infrastructure.Web.Feeds;

/// <summary>One Atom entry or RSS item as <see cref="FeedReader"/> reads it:
/// the four things a reader of new posts needs, and the plain-text body when
/// the feed carries one worth showing.</summary>
/// <param name="Id">The entry's id — Atom's <c>id</c>, RSS's <c>guid</c> —
/// or its link when it states none.</param>
/// <param name="Title">Its title on one line, HTML entities decoded.</param>
/// <param name="Url">Its page, absolute, or null when it names none that resolves.</param>
/// <param name="Body">YouTube's plain-text description, or null.</param>
/// <param name="PublishedAt">When it was published, else updated, or null.</param>
public sealed record FeedEntry(
    string Id,
    string Title,
    string? Url,
    string? Body,
    DateTimeOffset? PublishedAt);
