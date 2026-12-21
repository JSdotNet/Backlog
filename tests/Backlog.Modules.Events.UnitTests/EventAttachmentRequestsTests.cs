using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Contracts.DataTransferObjects;
using Backlog.Modules.Events.Contracts.Services;
using Backlog.Modules.Events.Domain;
using Backlog.Modules.Events.Extensions;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Events.UnitTests;

/// <summary>
/// The use case a desktop applies the phone's attachment requests through
/// (<c>.devbook/domain/events/domain.md#attachment-request</c>,
/// <c>.devbook/domain/events/features.md#attach-a-talk-note</c>): the event gains a Talk Note
/// Link with the note's title, a request applied twice leaves one link, an incomplete request is
/// refused, and an event this desktop does not hold is answered rather than thrown. Resolved
/// through <c>AddEventsModule()</c> over an in-memory repository.
/// </summary>
public sealed class EventAttachmentRequestsTests : IDisposable
{
    private static readonly Guid NoteId = Guid.Parse("6f1c2d3e-0000-0000-0000-000000000042");

    private readonly InMemoryKnowledgeEvents _events = new();
    private readonly ServiceProvider _provider;
    private readonly Requests _requests;

    public EventAttachmentRequestsTests()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IKnowledgeEventRepository>(_events);
        services.AddSingleton<IEventSeriesRepository>(new InMemoryEventSeries());

        _provider = services.AddEventsModule().BuildServiceProvider();
        _requests = new Requests(_provider.GetRequiredService<ICommandHandler<ApplyAttachmentRequest.Command, ApplyAttachmentRequest.Response>>());
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private async Task<KnowledgeEvent> SavedAsync(params NoteLink[] notes)
    {
        var knowledgeEvent = Assert.IsType<Ok<KnowledgeEvent>>(KnowledgeEvent.Create(Guid.NewGuid(), "Techorama 2026").Value).Value;
        foreach (var note in notes) knowledgeEvent.LinkNote(note);

        await _events.SaveAsync(knowledgeEvent, Cancellation);
        return knowledgeEvent;
    }

    private static EventAttachmentRequestDto Request(Guid eventId, Guid noteId, string? title = "Keynote: Aspire in production") =>
        new(Guid.NewGuid(), eventId, noteId, title);

    /// <summary>A removed event will never take the note, so the request is answered as one to
    /// retire rather than one whose event has not arrived yet.</summary>
    [Fact]
    public async Task A_request_for_a_removed_event_is_retired_unapplied()
    {
        var removed = await SavedAsync();
        Assert.IsType<Ok>(removed.Remove().Value);
        await _events.SaveAsync(removed, Cancellation);
        var saves = _events.Saves;

        var outcome = await _requests.ApplyAsync(Request(removed.Id, NoteId), Cancellation);

        Assert.Equal(EventAttachmentOutcome.RemovedEvent, outcome);
        Assert.Equal(saves, _events.Saves);
        Assert.Equal(EventAttachmentOutcome.UnknownEvent, await _requests.ApplyAsync(Request(Guid.NewGuid(), NoteId), Cancellation));
    }

    [Fact]
    public async Task The_event_gains_a_talk_note_link_with_the_note_title()
    {
        var saved = await SavedAsync(NoteLink.Create(NoteLinkKind.Brain, "knowledge/aspire.md", "Aspire"));

        var outcome = await _requests.ApplyAsync(Request(saved.Id, NoteId), Cancellation);

        Assert.Equal(EventAttachmentOutcome.Attached, outcome);
        var held = (await _events.GetAsync(saved.Id, Cancellation))!;
        Assert.Equal(2, held.Notes.Count);
        Assert.Equal(NoteLinkKind.Talk, held.Notes[1].Kind);
        Assert.Equal("6f1c2d3e-0000-0000-0000-000000000042", held.Notes[1].Reference);
        Assert.Equal("Keynote: Aspire in production", held.Notes[1].Title);
    }

    [Fact]
    public async Task Attached_twice_the_event_holds_one_link_and_is_not_saved_again()
    {
        var saved = await SavedAsync();
        var request = Request(saved.Id, NoteId);

        await _requests.ApplyAsync(request, Cancellation);
        var savesAfterFirst = _events.Saves;
        var again = await _requests.ApplyAsync(request, Cancellation);
        var fromAnotherPhoneTap = await _requests.ApplyAsync(Request(saved.Id, NoteId, "Keynote, retitled"), Cancellation);

        Assert.Equal(EventAttachmentOutcome.AlreadyAttached, again);
        Assert.Equal(EventAttachmentOutcome.AlreadyAttached, fromAnotherPhoneTap);
        Assert.Equal(savesAfterFirst, _events.Saves);
        var link = Assert.Single((await _events.GetAsync(saved.Id, Cancellation))!.Notes);
        Assert.Equal("Keynote: Aspire in production", link.Title);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task A_request_missing_the_event_or_the_note_is_refused_and_changes_nothing(bool namesEvent, bool namesNote)
    {
        var saved = await SavedAsync();
        var savesBefore = _events.Saves;

        var outcome = await _requests.ApplyAsync(
            Request(namesEvent ? saved.Id : Guid.Empty, namesNote ? NoteId : Guid.Empty),
            Cancellation);

        Assert.Equal(EventAttachmentOutcome.Incomplete, outcome);
        Assert.Equal(savesBefore, _events.Saves);
        Assert.Empty((await _events.GetAsync(saved.Id, Cancellation))!.Notes);
    }

    [Fact]
    public async Task A_request_for_an_event_this_desktop_does_not_hold_is_answered_and_writes_nothing()
    {
        var outcome = await _requests.ApplyAsync(Request(Guid.NewGuid(), NoteId), Cancellation);

        Assert.Equal(EventAttachmentOutcome.UnknownEvent, outcome);
        Assert.Equal(0, _events.Saves);
    }

    public void Dispose() => _provider.Dispose();

    /// <summary>Sends <see cref="ApplyAttachmentRequest"/> as the sync loop does, answering its outcome.</summary>
    private sealed class Requests(ICommandHandler<ApplyAttachmentRequest.Command, ApplyAttachmentRequest.Response> handler)
    {
        public async Task<EventAttachmentOutcome> ApplyAsync(EventAttachmentRequestDto request, CancellationToken cancellationToken) =>
            (await handler.Handle(new ApplyAttachmentRequest.Command(request), cancellationToken)).Outcome;
    }
}
