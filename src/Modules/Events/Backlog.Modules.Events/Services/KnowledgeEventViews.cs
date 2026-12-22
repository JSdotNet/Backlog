using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Domain;

namespace Backlog.Modules.Events.Services;

/// <summary>
/// An event as the pane reads it — the editor's <see cref="KnowledgeEventDto"/> and the list's
/// <see cref="KnowledgeEventSummaryDto"/> — with its series, its other editions, its Brain notes as the Brain
/// holds them and its tasks as Tasks holds them. Shared by the pane's handlers, which each answer the event
/// they wrote as it then reads.
/// </summary>
public sealed class KnowledgeEventViews(
    IKnowledgeEventRepository events,
    IEventSeriesRepository series,
    IEventTaskTarget tasks,
    IEventBrainNotes brain)
{
    public async Task<KnowledgeEventDto> ReadAsync(KnowledgeEvent e, CancellationToken cancellationToken)
    {
        var edition = e.Series is { } seriesId ? await series.GetAsync(seriesId, cancellationToken).ConfigureAwait(false) : null;
        var others = edition is null
            ? []
            : (await events.ListAsync(cancellationToken).ConfigureAwait(false))
                .Where(other => other.Series == edition.Id && other.Id != e.Id)
                .OrderBy(other => other.Start is null)
                .ThenBy(other => other.Start?.Date)
                .Select(other => new EventEditionDto(other.Id, other.Title, Day(other.Start), other.State))
                .ToList();

        var brainPaths = e.Notes.Where(note => note.Kind == NoteLinkKind.Brain).Select(note => note.Reference).ToList();
        var notes = brainPaths.Count == 0
            ? new Dictionary<string, EventBrainNoteDto>()
            : await brain.ResolveAsync(brainPaths, cancellationToken).ConfigureAwait(false);

        var taskIds = e.Tasks.Select(task => task.TaskId).ToList();
        var facts = taskIds.Count == 0
            ? new Dictionary<string, EventTaskFactsDto>()
            : await tasks.LookupAsync(taskIds, cancellationToken).ConfigureAwait(false);

        return new KnowledgeEventDto(
            e.Id,
            e.Title,
            edition is null ? null : SeriesDto(edition),
            Day(e.Start),
            Day(e.End),
            e.DateSource,
            PlaceDtoOf(e.Place),
            e.Link,
            e.State,
            e.SkipReason?.Text,
            e.WhatToLearn,
            [.. e.KeyDates.Select(keyDate => new KeyDateDto(keyDate.Date, keyDate.Label))],
            e.Ticket,
            e.Cost is { } cost ? new CostDto(cost.Amount, cost.Currency) : null,
            [.. e.Notes.Select(note => NoteDto(note, notes))],
            [.. e.Tasks.Select(task => TaskDto(task, facts))],
            e.Verdict?.Text,
            others,
            RemoveOffered: !e.HoldsHarvestTask);
    }

    private static EventNoteLinkDto NoteDto(NoteLink note, IReadOnlyDictionary<string, EventBrainNoteDto> found)
    {
        if (note.Kind != NoteLinkKind.Brain) return new EventNoteLinkDto(note.Kind, note.Reference, note.Title, Missing: false);

        return found.TryGetValue(note.Reference, out var there)
            ? new EventNoteLinkDto(note.Kind, note.Reference, there.Title.Length > 0 ? there.Title : note.Title, Missing: false)
            : new EventNoteLinkDto(note.Kind, note.Reference, note.Title, Missing: true);
    }

    private static EventTaskDto TaskDto(EventTaskLink task, IReadOnlyDictionary<string, EventTaskFactsDto> facts) =>
        facts.TryGetValue(task.TaskId, out var held)
            ? new EventTaskDto(task.TaskId, task.Purpose, held.Title, held.Status, InBacklog: true)
            : new EventTaskDto(task.TaskId, task.Purpose, null, null, InBacklog: false);

    public static KnowledgeEventSummaryDto Summary(KnowledgeEvent e, IReadOnlyDictionary<Guid, string> seriesNames, int? mapNumber) =>
        new(
            e.Id,
            e.Title,
            e.State,
            Day(e.Start),
            Day(e.End),
            e.Series is { } id && seriesNames.TryGetValue(id, out var name) ? name : null,
            PlaceDtoOf(e.Place),
            mapNumber);

    /// <summary>An event as <see cref="IKnowledgeEventReads.ListListedAsync"/> answers it.</summary>
    public static ListedKnowledgeEvent Listed(KnowledgeEvent e) =>
        new(e.Id, e.Title, e.State, e.Series, Day(e.Start), Day(e.End), PlaceDtoOf(e.Place));

    public static PlaceDto? PlaceDtoOf(Place? place) =>
        place is null
            ? null
            : new PlaceDto(
                place.Venue,
                place.IsOnline,
                place.Address is { } address ? AddressDtoOf(address) : null,
                place.Lookup,
                place.Point is { } point ? new MapPointDto(point.Latitude, point.Longitude) : null);

    public static AddressDto AddressDtoOf(Address address) => new(address.Street, address.Postcode, address.Town, address.Country);

    public static EventSeriesDto SeriesDto(EventSeries s) => new(s.Id, s.Name, s.Organiser, s.Link);

    public static EventDateDto? Day(EventDate? date) => date is null ? null : new EventDateDto(date.Date, date.Time, date.UtcOffset);
}
