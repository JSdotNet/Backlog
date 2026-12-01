using Backlog.Mobile.UI.Components;
using Backlog.Mobile.UI.Notes;
using Backlog.Mobile.UI.Services;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>
/// The phone's Journal tab, on today (.devbook/domain/inbox/features.md#journal-on-the-phone,
/// local ADR 0076 §7): the tab after Inbox, the day and where its journal stands, the
/// All / Work / Personal chips, the day's lines as a timeline, and the composer whose
/// send stamps the time and writes the line into today's journal note.
/// </summary>
public sealed class JournalScreenTests
{
    /// <summary>Monday 30 November, twelve past nine, on a phone whose local zone is
    /// UTC — the fake clock's.</summary>
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 9, 12, 0, TimeSpan.Zero);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void The_journal_tab_follows_inbox_and_opens_on_today()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        var app = host.Open("");

        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='tab-bar-journal']")));
        var tabs = app.FindAll("[data-testid='tab-bar'] a");
        Assert.Equal(["Today", "Inbox", "Journal"], tabs.Select(tab => tab.TextContent.Trim()));

        host.Navigation.NavigateTo("journal");

        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='journal-today']")));
        Assert.Equal("Today", app.Find("h1").TextContent);
        Assert.Equal("Monday 30 November", app.Find("[data-testid='journal-date']").TextContent);
        Assert.Contains("tab-bar__tab--active", app.Find("[data-testid='tab-bar-journal']").ClassList);
        Assert.Contains("Nothing jotted today", app.Find("[data-testid='journal-empty']").TextContent, StringComparison.Ordinal);
        Assert.Equal("true", app.Find("[data-testid='journal-lens-all']").GetAttribute("aria-pressed"));
    }

    [Fact]
    public void Send_stamps_the_time_and_writes_the_line_into_today_s_journal_note()
    {
        var clock = new FakeTimeProvider(Now);
        var tasks = new ScriptedTaskService();
        using var host = ShellHost.Paired(clock: clock, tasks: tasks);
        var app = Open(host);

        Assert.True(app.Find("[data-testid='journal-send']").HasAttribute("disabled"));

        Type(app, "Standup: ledger demo moved to Thursday.");
        app.Find("[data-testid='journal-send']").Click();

        app.WaitForAssertion(() => Assert.Single(app.FindAll("[data-testid='journal-entry']")));
        var journal = host.Service<NoteViewProjection>().Journal(new DateOnly(2026, 11, 30));
        Assert.NotNull(journal);
        Assert.Equal("2026-11-30", journal.Title);
        Assert.Equal("- 09:12 Standup: ledger demo moved to Thursday. #work", journal.Body);

        // The words go; the life stays for the next line.
        Assert.Equal(string.Empty, Draft(app));
        Assert.Contains("Work", app.Find("[data-testid='journal-life']").TextContent, StringComparison.Ordinal);

        var entry = app.Find("[data-testid='journal-entry']");
        Assert.Equal("09:12", entry.QuerySelector("[data-testid='journal-entry-time']")!.TextContent);
        Assert.Equal("Standup: ledger demo moved to Thursday.", entry.QuerySelector("[data-testid='journal-entry-text']")!.TextContent);
        Assert.Equal("Work", entry.QuerySelector("[data-testid='journal-entry-life']")!.TextContent.Trim());
        Assert.Null(entry.QuerySelector("[data-testid='journal-entry-task']"));

        app.WaitForAssertion(() => Assert.Equal(journal.Id, Assert.Single(tasks.Pushed).Id));
        app.WaitForAssertion(() => Assert.Equal("Synced", app.Find("[data-testid='journal-sync']").TextContent));
    }

    [Fact]
    public void A_task_line_reads_inbox_tonight_and_the_toggle_is_dropped_after_it()
    {
        var clock = new FakeTimeProvider(Now);
        using var host = ShellHost.Paired(clock: clock);
        var app = Open(host);

        app.Find("[data-testid='journal-life']").Click();
        app.Find("[data-testid='journal-task']").Click();
        Type(app, "Cat flap stuck again, buy a hinge");
        app.Find("[data-testid='journal-send']").Click();

        app.WaitForAssertion(() => Assert.Single(app.FindAll("[data-testid='journal-entry']")));
        Assert.Equal(
            "- 09:12 [ ] Cat flap stuck again, buy a hinge #personal",
            host.Service<NoteViewProjection>().Journal(new DateOnly(2026, 11, 30))!.Body);

        var entry = app.Find("[data-testid='journal-entry']");
        Assert.Equal("→ inbox tonight", entry.QuerySelector("[data-testid='journal-entry-task']")!.TextContent.Trim());
        Assert.Equal("Personal", entry.QuerySelector("[data-testid='journal-entry-life']")!.TextContent.Trim());
        Assert.Equal("false", app.Find("[data-testid='journal-task']").GetAttribute("aria-pressed"));
        Assert.Contains("Personal", app.Find("[data-testid='journal-life']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_lens_chips_narrow_the_timeline_to_one_life()
    {
        var clock = new FakeTimeProvider(Now);
        using var host = ShellHost.Paired(clock: clock);
        var notes = host.Service<NoteViewProjection>();
        await notes.AppendJournalLineAsync("Slept badly", "personal", cancellationToken: Cancellation);
        clock.Advance(TimeSpan.FromMinutes(5));
        await notes.AppendJournalLineAsync("Ask Amsterdam about the cut-off", "work", isTask: true, cancellationToken: Cancellation);
        clock.Advance(TimeSpan.FromMinutes(5));
        await notes.AppendJournalLineAsync("No life on this one", cancellationToken: Cancellation);
        var app = Open(host);

        app.WaitForAssertion(() => Assert.Equal(3, app.FindAll("[data-testid='journal-entry']").Count));
        Assert.Equal(["09:12", "09:17", "09:22"], Times(app));

        app.Find("[data-testid='journal-lens-work']").Click();
        app.WaitForAssertion(() => Assert.Equal(["09:17"], Times(app)));
        Assert.Equal("true", app.Find("[data-testid='journal-lens-work']").GetAttribute("aria-pressed"));
        Assert.Equal("false", app.Find("[data-testid='journal-lens-all']").GetAttribute("aria-pressed"));

        app.Find("[data-testid='journal-lens-personal']").Click();
        app.WaitForAssertion(() => Assert.Equal(["09:12"], Times(app)));
    }

    [Fact]
    public void A_photo_goes_with_the_next_line_and_marks_it()
    {
        var clock = new FakeTimeProvider(Now);
        using var host = ShellHost.Paired(clock: clock);
        var app = Open(host);

        host.Picker.Next = AttachmentPick.Of([host.Picker.File("sketch.jpg", "image/jpeg", File.ReadAllBytes(TestFolders.Fixture("slide-photo.jpg")))]);
        app.Find("[data-testid='journal-photo']").Click();
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='journal-photo-remove']")));

        Type(app, "Lunch walk, whiteboard sketch of the clarify flow");
        app.Find("[data-testid='journal-send']").Click();

        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='journal-entry-photo']")));
        var journal = host.Service<NoteViewProjection>().Journal(new DateOnly(2026, 11, 30))!;
        Assert.Equal("09-12 sketch.jpg", Assert.Single(journal.Attachments).Name);
        Assert.Equal("- 09:12 Lunch walk, whiteboard sketch of the clarify flow #work", journal.Body);
        app.WaitForAssertion(() => Assert.Empty(app.FindAll("[data-testid='journal-photo-remove']")));
    }

    [Fact]
    public void A_file_that_is_no_photo_is_not_kept_and_says_why()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        var app = Open(host);

        host.Picker.Next = AttachmentPick.Of([host.Picker.Text("handout.pdf", "application/pdf", "%PDF-1.4")]);
        app.Find("[data-testid='journal-photo']").Click();

        app.WaitForAssertion(() => Assert.Contains("is not a photo", app.Find("[data-testid='journal-status']").TextContent, StringComparison.Ordinal));
        Assert.Empty(app.FindAll("[data-testid='journal-photo-remove']"));
    }

    [Fact]
    public void Dictation_appends_to_the_words()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        host.Speech.Supported = true;
        var app = Open(host);

        Type(app, "coffee");
        app.WaitForAssertion(() => Assert.False(app.Find("[data-testid='journal-dictate']").HasAttribute("disabled")));
        app.Find("[data-testid='journal-dictate']").Click();
        app.WaitForAssertion(() => Assert.True(host.Speech.IsListening));

        host.Speech.Complete(SpeechTranscript.Heard("with Sam"));

        app.WaitForAssertion(() => Assert.Equal("coffee with Sam", Draft(app)));
    }

    [Fact]
    public void Every_control_of_the_composer_names_itself()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        var app = Open(host);

        Assert.Equal("Dictate", app.Find("[data-testid='journal-dictate']").GetAttribute("aria-label"));
        Assert.Equal("Take photo", app.Find("[data-testid='journal-photo']").GetAttribute("aria-label"));
        Assert.Equal("Add entry", app.Find("[data-testid='journal-send']").GetAttribute("aria-label"));
        Assert.Equal("Journal entry", app.Find("[data-testid='journal-composer'] textarea").GetAttribute("aria-label"));
        Assert.Equal("Show entries", app.Find("[data-testid='journal-lenses']").GetAttribute("aria-label"));
    }

    [Fact]
    public void Unsent_words_wait_for_their_day_when_the_tab_is_left()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        var app = Open(host);
        Type(app, "Half a thought");
        app.Find("[data-testid='journal-task']").Click();

        host.Navigation.NavigateTo("inbox");
        app.WaitForAssertion(() => Assert.Empty(app.FindAll("[data-testid='journal-composer']")));
        host.Navigation.NavigateTo("journal");

        app.WaitForAssertion(() => Assert.Equal("Half a thought", Draft(app)));
        Assert.Equal("true", app.Find("[data-testid='journal-task']").GetAttribute("aria-pressed"));
    }

    [Fact]
    public void Another_day_opens_on_its_own_draft_and_today_s_comes_back()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        var app = Open(host);
        Type(app, "Meant for today");

        host.Navigation.NavigateTo("journal/2026-11-27");
        app.WaitForAssertion(() => Assert.Equal("Fri 27 Nov", app.Find("h1").TextContent));
        Assert.Equal(string.Empty, Draft(app));
        Type(app, "Meant for Friday");

        host.Navigation.NavigateTo("journal");
        app.WaitForAssertion(() => Assert.Equal("Today", app.Find("h1").TextContent));
        Assert.Equal("Meant for today", Draft(app));

        host.Navigation.NavigateTo("journal/2026-11-27");
        app.WaitForAssertion(() => Assert.Equal("Meant for Friday", Draft(app)));
    }

    [Fact]
    public void A_past_day_s_task_line_reads_inbox_not_tonight()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        var app = Open(host);
        host.Navigation.NavigateTo("journal/2026-11-27");
        app.WaitForAssertion(() => Assert.Equal("Fri 27 Nov", app.Find("h1").TextContent));

        app.Find("[data-testid='journal-task']").Click();
        Type(app, "Call the garage");
        app.Find("[data-testid='journal-send']").Click();

        app.WaitForAssertion(() => Assert.Equal("→ inbox", app.Find("[data-testid='journal-entry-task']").TextContent.Trim()));
        Assert.Equal("- 09:12 [ ] Call the garage #work", host.Service<NoteViewProjection>().Journal(new DateOnly(2026, 11, 27))!.Body);
    }

    [Fact]
    public void A_line_whose_write_fails_keeps_its_words_and_lets_its_photo_go()
    {
        var store = new JournalShareTargetTests.RefusingAddStore { Refuse = true };
        using var host = ShellHost.Paired(store: store, clock: new FakeTimeProvider(Now));
        var app = Open(host);
        host.Picker.Next = AttachmentPick.Of([host.Picker.File("sketch.jpg", "image/jpeg", File.ReadAllBytes(TestFolders.Fixture("slide-photo.jpg")))]);
        app.Find("[data-testid='journal-photo']").Click();
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='journal-photo-remove']")));

        Type(app, "Lunch walk");
        app.Find("[data-testid='journal-send']").Click();

        app.WaitForAssertion(() => Assert.Contains("its photo was let go", app.Find("[data-testid='journal-status']").TextContent, StringComparison.Ordinal));
        Assert.Equal("Lunch walk", Draft(app));
        Assert.Empty(app.FindAll("[data-testid='journal-photo-remove']"));
        var outbox = host.Service<Backlog.Mobile.UI.TalkNotes.TalkNoteFiles>().OutboxFolder;
        Assert.True(!Directory.Exists(outbox) || Directory.GetFiles(outbox).Length == 0);
    }

    private static IRenderedComponent<Routes> Open(ShellHost host)
    {
        var app = host.Open("journal");
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='journal-composer']")));
        return app;
    }

    private static void Type(IRenderedComponent<Routes> app, string text) =>
        app.Find("[data-testid='journal-composer'] textarea").Input(text);

    private static string Draft(IRenderedComponent<Routes> app) =>
        app.Find("[data-testid='journal-composer'] textarea").GetAttribute("value") ?? string.Empty;

    private static List<string> Times(IRenderedComponent<Routes> app) =>
        [.. app.FindAll("[data-testid='journal-entry-time']").Select(time => time.TextContent)];
}
