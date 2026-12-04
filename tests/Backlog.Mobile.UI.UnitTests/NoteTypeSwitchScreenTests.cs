using Backlog.Mobile.UI.Components;
using Backlog.Mobile.UI.Components.Pages;
using Backlog.Mobile.UI.Notes;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>
/// The editor's type switch (scope §11 Q3): Journal, Capture, Note and Meeting above the
/// body. A new entry opens on Journal, an item on the phone on its own type. The tools follow
/// the type. A Journal line or a capture is written by its send tile through NewEntrySave and
/// returns to the Inbox; a Note or a Meeting saves itself. The Inbox's expand control hands
/// the journal field's unsent words to a new Journal entry, and back if it is left unsent.
/// </summary>
public sealed class NoteTypeSwitchScreenTests
{
    /// <summary>Monday 30 November, twelve past nine, on a phone whose local zone is UTC.</summary>
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 9, 12, 0, TimeSpan.Zero);

    private static readonly DateOnly Today = new(2026, 11, 30);

    [Fact]
    public void A_new_entry_opens_on_journal_with_one_type_switch_and_no_title()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        var app = OpenNew(host);

        var group = app.Find("[data-testid='note-type']");
        Assert.Equal("radiogroup", group.GetAttribute("role"));
        Assert.Equal("Type", group.GetAttribute("aria-label"));
        Assert.Equal(
            ["Journal", "Capture", "Note", "Meeting"],
            group.QuerySelectorAll("[role='radio']").Select(radio => radio.TextContent.Trim()));
        Assert.Equal("true", app.Find("[data-testid='note-type-journal']").GetAttribute("aria-checked"));
        Assert.All(group.QuerySelectorAll("[role='radio']"), radio => Assert.False(radio.HasAttribute("disabled")));

        // The switch sits above the body, and a line has no title.
        var editor = app.Find("[data-testid='note-editor']");
        var order = editor.QuerySelectorAll("[data-testid='note-type'], [data-testid='note-editor-body']")
            .Select(part => part.GetAttribute("data-testid"));
        Assert.Equal(["note-type", "note-editor-body"], order);
        Assert.Empty(app.FindAll("[data-testid='note-editor-title']"));
        Assert.Equal("Journal line", app.Find("[data-testid='note-editor-body'] textarea").GetAttribute("aria-label"));
    }

    [Theory]
    [InlineData("journal", new[] { "note-speech-toggle", "note-take-photo", "note-choose-pictures", "note-send" })]
    [InlineData("capture", new[] { "note-speech-toggle", "note-take-photo", "note-choose-pictures", "note-choose-files", "note-send" })]
    [InlineData("note", new[] { "note-speech-toggle", "note-take-photo", "note-choose-pictures", "note-choose-files" })]
    [InlineData("meeting", new[] { "note-speech-toggle", "note-record", "note-take-photo", "note-choose-pictures" })]
    public void The_tools_follow_the_type(string type, string[] tools)
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        var app = OpenNew(host);

        app.Find($"[data-testid='note-type-{type}']").Click();

        app.WaitForAssertion(() => Assert.Equal(
            tools,
            app.FindAll("[data-testid='note-editor-tools'] button").Select(tile => tile.GetAttribute("data-testid"))));
        Assert.Equal("true", app.Find($"[data-testid='note-type-{type}']").GetAttribute("aria-checked"));
        Assert.Empty(host.MeetingRecorder.Started);
    }

    [Fact]
    public void A_journal_line_is_not_saved_as_it_is_typed_and_add_writes_it_into_todays_journal()
    {
        var clock = new FakeTimeProvider(Now);
        using var host = ShellHost.Paired(clock: clock);
        var app = OpenNew(host);
        var send = app.Find("[data-testid='note-send']");
        Assert.True(send.HasAttribute("disabled"));
        Assert.Equal("Add to journal", send.GetAttribute("aria-label"));

        app.Find("[data-testid='note-editor-body'] textarea").Input("Coffee with Ana");
        clock.Advance(NotePage.SaveDelay);

        Assert.Empty(host.Service<NoteViewProjection>().Notes());
        Assert.Null(host.Service<NoteViewProjection>().Journal(Today));

        app.Find("[data-testid='note-send']").Click();

        app.WaitForAssertion(() => Assert.Equal("- 09:12 Coffee with Ana", host.Service<NoteViewProjection>().Journal(Today)!.Body));
        app.WaitForAssertion(() => Assert.EndsWith("/inbox", host.Navigation.Uri, StringComparison.Ordinal));
        app.WaitForAssertion(() => Assert.Equal(
            "Coffee with Ana",
            app.Find("[data-testid='inbox-line-text']").TextContent.Trim()));
        Assert.Equal(string.Empty, app.Find("[data-testid='inbox-journal-field']").GetAttribute("value") ?? string.Empty);
    }

    [Fact]
    public void Send_on_capture_queues_one_inbox_capture_and_makes_no_note()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        var app = OpenNew(host);
        app.Find("[data-testid='note-type-capture']").Click();
        app.Find("[data-testid='note-editor-body'] textarea").Input("Ask Kim about the venue");

        Assert.Equal("Send to Inbox", app.Find("[data-testid='note-send']").GetAttribute("aria-label"));
        app.Find("[data-testid='note-send']").Click();

        app.WaitForAssertion(() => Assert.EndsWith("/inbox", host.Navigation.Uri, StringComparison.Ordinal));
        // Written to the outbox, which hands it to the service at once here.
        app.WaitForAssertion(() => Assert.Equal("Ask Kim about the venue", Assert.Single(host.Inbox.Received).Title));
        Assert.Empty(host.Service<NoteViewProjection>().Notes());
        Assert.Null(host.Service<NoteViewProjection>().Journal(Today));
    }

    [Theory]
    [InlineData("note", false)]
    [InlineData("meeting", true)]
    public void Note_and_meeting_save_themselves_as_their_own_kind(string type, bool meeting)
    {
        var clock = new FakeTimeProvider(Now);
        using var host = ShellHost.Paired(clock: clock);
        var app = OpenNew(host);
        app.Find($"[data-testid='note-type-{type}']").Click();
        Assert.NotNull(app.Find("[data-testid='note-editor-title']"));
        Assert.Empty(app.FindAll("[data-testid='note-send']"));

        app.Find("[data-testid='note-editor-body'] textarea").Input("Venue options");
        clock.Advance(NotePage.SaveDelay);

        var saved = default(NoteViewRow);
        app.WaitForAssertion(() => saved = Assert.Single(host.Service<NoteViewProjection>().Notes()));
        Assert.Equal(meeting, saved!.IsMeeting);
        Assert.Equal("Venue options", saved.Body);
        Assert.Null(host.Service<NoteViewProjection>().Journal(Today));
        Assert.Empty(host.MeetingRecorder.Started);

        // Once saved the type is the item's own: the others are disabled.
        app.WaitForAssertion(() => Assert.EndsWith($"/notes/{saved.Id}", host.Navigation.Uri, StringComparison.Ordinal));
        app.WaitForAssertion(() => Assert.Equal(
            3,
            app.FindAll("[data-testid='note-type'] [role='radio'][disabled]").Count));
    }

    [Fact]
    public void Switching_the_type_of_a_new_entry_with_words_saves_nothing_until_it_is_edited()
    {
        var clock = new FakeTimeProvider(Now);
        using var host = ShellHost.Paired(clock: clock);
        var app = OpenNew(host);
        app.Find("[data-testid='note-editor-body'] textarea").Input("Venue options");

        app.Find("[data-testid='note-type-note']").Click();
        clock.Advance(NotePage.SaveDelay);

        // Still a choice: nothing written, and every type still on offer.
        Assert.Empty(host.Service<NoteViewProjection>().Notes());
        Assert.Empty(app.FindAll("[data-testid='note-type'] [role='radio'][disabled]"));

        app.Find("[data-testid='note-type-meeting']").Click();
        clock.Advance(NotePage.SaveDelay);
        Assert.Empty(host.Service<NoteViewProjection>().Notes());
        Assert.Equal("true", app.Find("[data-testid='note-type-meeting']").GetAttribute("aria-checked"));

        app.Find("[data-testid='note-editor-body'] textarea").Input("Venue options for March");
        clock.Advance(NotePage.SaveDelay);

        var saved = default(NoteViewRow);
        app.WaitForAssertion(() => saved = Assert.Single(host.Service<NoteViewProjection>().Notes()));
        Assert.True(saved!.IsMeeting);
        Assert.Equal("Venue options for March", saved.Body);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='note-record']")));
    }

    [Fact]
    public void The_type_cannot_change_while_the_first_save_is_creating_the_item()
    {
        var clock = new FakeTimeProvider(Now);
        var store = new HeldNoteViewStore();
        using var host = ShellHost.Paired(clock: clock, configure: services => services.AddSingleton<INoteViewStore>(store));
        var app = OpenNew(host);
        app.Find("[data-testid='note-type-note']").Click();
        app.Find("[data-testid='note-editor-body'] textarea").Input("Venue options");

        store.Hold();
        clock.Advance(NotePage.SaveDelay);
        app.WaitForAssertion(() => Assert.True(store.Holding));

        // The create already chose Note: Meeting is not on offer until it lands.
        app.WaitForAssertion(() => Assert.True(app.Find("[data-testid='note-type-meeting']").HasAttribute("disabled")));

        store.Release();

        var saved = default(NoteViewRow);
        app.WaitForAssertion(() => saved = Assert.Single(host.Service<NoteViewProjection>().Notes()));
        Assert.False(saved!.IsMeeting);
        app.WaitForAssertion(() => Assert.Equal("true", app.Find("[data-testid='note-type-note']").GetAttribute("aria-checked")));
        Assert.Empty(app.FindAll("[data-testid='note-record']"));
    }

    [Theory]
    [InlineData(null, "note")]
    [InlineData("meeting", "meeting")]
    public void An_item_on_the_phone_opens_on_its_own_type_and_keeps_it(string? kind, string type)
    {
        var item = NoteViewProjection.NewNote(Guid.CreateVersion7(), "Design sync", "Decisions.", [], Now.AddHours(-1), kind);
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now), tasks: new ScriptedTaskService(item));
        var app = host.Open("inbox?kind=" + (kind is null ? "notes" : "meetings"));
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='note-row']")));

        host.Navigation.NavigateTo($"notes/{item.Id}");

        app.WaitForAssertion(() => Assert.Equal("true", app.Find($"[data-testid='note-type-{type}']").GetAttribute("aria-checked")));
        var disabled = app.FindAll("[data-testid='note-type'] [role='radio']")
            .Where(radio => radio.HasAttribute("disabled"))
            .Select(radio => radio.GetAttribute("data-testid"));
        Assert.Equal(3, disabled.Count());
        Assert.DoesNotContain($"note-type-{type}", disabled);
        Assert.NotNull(app.Find("[data-testid='note-editor-title']"));
    }

    [Fact]
    public void The_inbox_journal_words_are_carried_in_and_back_when_the_entry_is_left_unsent()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        var app = host.Open("inbox");
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='inbox-journal-field']")));
        app.Find("[data-testid='inbox-journal-field']").Input("Kim says");

        app.Find("[data-testid='inbox-journal-expand']").Click();
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='note-editor']")));
        Assert.Equal("Kim says", app.Find("[data-testid='note-editor-body'] textarea").GetAttribute("value"));

        app.Find("[data-testid='note-editor-body'] textarea").Input("Kim says the venue moved");
        host.Navigation.NavigateTo(app.Find("[data-testid='note-editor-back']").GetAttribute("href")!);

        app.WaitForAssertion(() => Assert.Equal(
            "Kim says the venue moved",
            app.Find("[data-testid='inbox-journal-field']").GetAttribute("value")));
        Assert.Null(host.Service<NoteViewProjection>().Journal(Today));
    }

    [Fact]
    public void Carried_words_saved_as_a_note_leave_the_journal_field_empty()
    {
        var clock = new FakeTimeProvider(Now);
        using var host = ShellHost.Paired(clock: clock);
        var app = host.Open("inbox");
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='inbox-journal-field']")));
        app.Find("[data-testid='inbox-journal-field']").Input("Venue options for March");
        app.Find("[data-testid='inbox-journal-expand']").Click();
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='note-editor']")));

        app.Find("[data-testid='note-type-note']").Click();
        clock.Advance(NotePage.SaveDelay);
        Assert.Empty(host.Service<NoteViewProjection>().Notes());

        // Leaving commits the entry as the type it was left on.
        host.Navigation.NavigateTo("inbox");

        app.WaitForAssertion(() => Assert.Single(host.Service<NoteViewProjection>().Notes()));
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='inbox-journal-field']")));
        Assert.Equal(string.Empty, app.Find("[data-testid='inbox-journal-field']").GetAttribute("value") ?? string.Empty);
        Assert.Null(host.Service<NoteViewProjection>().Journal(Today));
    }

    private static IRenderedComponent<Routes> OpenNew(ShellHost host)
    {
        var app = host.Open(NotePage.NewEntryRoute);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='note-editor']")));
        return app;
    }

    /// <summary>The note store, whose next write waits once <see cref="Hold"/> is called
    /// until <see cref="Release"/>: a create still in flight, as a slow phone has it.</summary>
    private sealed class HeldNoteViewStore : INoteViewStore
    {
        private readonly InMemoryNoteViewStore _inner = new();
        private TaskCompletionSource? _gate;

        public bool Holding { get; private set; }

        public void Hold() => _gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release() => _gate?.TrySetResult();

        public IReadOnlyList<NoteViewRow> ReadRows() => _inner.ReadRows();

        public string? ReadCursor() => _inner.ReadCursor();

        public async Task SaveAsync(IReadOnlyList<NoteViewRow> rows, string? cursor = null, CancellationToken cancellationToken = default)
        {
            if (_gate is { } gate)
            {
                Holding = true;
                await gate.Task;
                Holding = false;
            }

            await _inner.SaveAsync(rows, cursor, cancellationToken);
        }

        public Task ResetCursorAsync(CancellationToken cancellationToken = default) => _inner.ResetCursorAsync(cancellationToken);
    }
}
