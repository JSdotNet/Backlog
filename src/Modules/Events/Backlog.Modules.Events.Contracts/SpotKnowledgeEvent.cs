using Backlog.Modules.Events.Contracts.Rules;
using JSdotNet.Domain.Rules;
using JSdotNet.Validation;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Events.Contracts;

/// <summary>
/// The <c>SpotKnowledgeEvent</c> use case's request and answer, published so another context sends it to the
/// handler it injects; its handler is the module's <c>SpotKnowledgeEventHandler</c> (local ADR 0085 §6, §7).
/// Today one sender: the Inbox's To Event route (<c>.devbook/domain/events/features.md#to-event-route</c>),
/// answered in the Inbox's <c>FileSystem/</c> over the Inbox's own port, never by a reference to the Inbox.
/// <para>
/// Not gated on <see cref="EventsFeatures.Events"/>: whoever offers the route withdraws it while
/// the area is off, and Events answers whoever asks.
/// </para>
/// </summary>
public static class SpotKnowledgeEvent
{
    /// <summary>
    /// Makes a Spotted knowledge event from what was found: its title, its link, and the dates
    /// and place a capture read, with the date source Event page. The event joins the series
    /// whose page is <see cref="SeriesPage"/>; when none has it, a new series is started, named
    /// after the page's title and linked to the page. With no page the event joins no series.
    /// Dates that break a rule are not a reason to refuse: an end before the start is dropped, a
    /// time with no offset keeps its day. Refused for a blank title
    /// (<c>events.knowledge-event.has-a-title</c>), and then nothing is written.
    /// </summary>
    /// <param name="Title">The event's title.</param>
    /// <param name="Link">The edition's own page, or null.</param>
    /// <param name="Start">When it starts, or null when nothing was found.</param>
    /// <param name="End">When it ends, or null.</param>
    /// <param name="Place">Where, as written — a venue, a town, or <c>Online</c> — or null.</param>
    /// <param name="SeriesPage">The watched page the edition was read from, which picks the
    /// series, or null for an item from no watched page.</param>
    /// <param name="SeriesPageTitle">That page's title, which names a new series.</param>
    [ValidatableType]
    public sealed record Command(
        [Rule<EventToSpotHasATitle>] string Title,
        string? Link,
        [SkipValidation] EventDateDto? Start,
        [SkipValidation] EventDateDto? End,
        string? Place,
        string? SeriesPage,
        string? SeriesPageTitle);

    /// <summary>The event made, the series it joined, and whether that series is new.</summary>
    public sealed record Response(Guid EventId, Guid? SeriesId, bool SeriesStarted);
}

/// <summary>
/// Asks <see cref="KnowledgeEventFieldRules.HasATitle"/> about the title a spotted event is given, trimmed as the
/// event keeps it.
/// </summary>
public sealed class EventToSpotHasATitle : RuleAdapter<SpotKnowledgeEvent.Command, string>
{
    /// <inheritdoc />
    protected override Guard<string> Guard => KnowledgeEventFieldRules.HasATitle;

    /// <inheritdoc />
    protected override bool TryMap(SpotKnowledgeEvent.Command model, out string input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = model.Title?.Trim() ?? string.Empty;
        return true;
    }
}
