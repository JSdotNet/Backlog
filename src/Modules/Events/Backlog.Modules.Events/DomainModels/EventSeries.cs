using Backlog.Modules.Events.DomainModels.Rules;
using JSdotNet.Domain.Entities;

namespace Backlog.Modules.Events.DomainModels;

/// <summary>
/// The organiser's recurring run of knowledge events: a name, the organiser and a link to the
/// series' page. Each edition is a <see cref="KnowledgeEvent"/> naming the series by id.
/// </summary>
/// <remarks>
/// Term: .devbook/domain/events/domain.md#event-series
/// Invariant: .devbook/domain/events/domain.invariants.md#event-series
/// </remarks>
public sealed class EventSeries : AggregateRoot<Guid>
{
    private EventSeries(Guid id, string name, string? organiser, string? link)
        : base(id)
    {
        Name = name;
        Organiser = organiser;
        Link = link;
    }

    /// <summary>Never empty.</summary>
    public string Name { get; private set; }

    /// <summary>Who runs the series, in free text, or null.</summary>
    public string? Organiser { get; }

    /// <summary>The series' page, or null.</summary>
    public string? Link { get; }

    /// <summary>A new series, its texts trimmed and a blank organiser or link read as none.
    /// Refused for a blank name (<see cref="EventSeriesRules.HasAName"/>).</summary>
    public static Result<EventSeries> Create(Guid id, string name, string? organiser, string? link)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        var refusedVerdict = EventSeriesRules.HasAName.Enforce(trimmed);
        if (refusedVerdict is Failure refusedFailure) return refusedFailure;

        return new EventSeries(id, trimmed, Blank(organiser), Blank(link));
    }

    /// <summary>Rehydration from storage. Trusted, as every stored aggregate is: the rules held
    /// when it was written.</summary>
    public static EventSeries Restore(Guid id, string name, string? organiser, string? link) =>
        new(id, name, Blank(organiser), Blank(link));

    /// <summary>Changes the name, trimmed. Refused for a blank one
    /// (<see cref="EventSeriesRules.HasAName"/>).</summary>
    public Result Rename(string name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        var refusedVerdict = EventSeriesRules.HasAName.Enforce(trimmed);
        if (refusedVerdict is Failure refusedFailure) return refusedFailure;

        Name = trimmed;
        return Result.Success();
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
