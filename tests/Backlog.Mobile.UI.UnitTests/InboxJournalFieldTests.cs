using Backlog.Mobile.UI.Components;
using Backlog.Mobile.UI.Notes;
using Backlog.Mobile.UI.Services;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>
/// The Inbox as today's stream (.devbook/domain/inbox/features.md#journal-on-the-phone,
/// local ADR 0092 §15): the date line alone over today's journal field, whose Enter or send
/// stamps the time and writes the line into today's journal note; the day's lines in the
/// stream, read-only; the Journal chip; and the tray that folds earlier days' waiting
/// captures. There is no Journal tab.
/// </summary>
public sealed class InboxJournalFieldTests
{
    /// <summary>Monday 30 November, twelve past nine, on a phone whose local zone is
    /// UTC — the fake clock's.</summary>
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 9, 12, 0, TimeSpan.Zero);

    private static readonly DateOnly Today = new(2026, 11, 30);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void The_header_is_the_date_line_and_the_field_shows_the_time_now_and_names_its_controls()
    {
        var clock = new FakeTimeProvider(Now);
        using var host = ShellHost.Paired(clock: clock);
        var app = Open(host);

        Assert.Equal("Monday 30 November", app.Find("[data-testid='inbox-date']").TextContent);
        Assert.Empty(app.FindAll("[data-testid='inbox-count']"));
        Assert.Empty(app.FindAll("[data-testid='journal-sync']"));
        Assert.Equal("09:12", app.Find("[data-testid='inbox-journal-time']").TextContent);

        var field = app.Find("[data-testid='inbox-journal-field']");
        Assert.Equal("textarea", field.TagName, ignoreCase: true);
        Assert.Equal("3", field.GetAttribute("rows"));
        Assert.Equal("Add to today's journal", field.GetAttribute("aria-label"));
        Assert.Equal("Add to journal", app.Find("[data-testid='inbox-journal-send']").GetAttribute("aria-label"));
        Assert.True(app.Find("[data-testid='inbox-journal-send']").HasAttribute("disabled"));

        // The field's time follows the clock on the half-minute tick.
        clock.Advance(TimeSpan.FromSeconds(60));
        app.WaitForAssertion(() => Assert.Equal("09:13", app.Find("[data-testid='inbox-journal-time']").TextContent));
    }

    [Fact]
    public void Enter_stamps_the_time_and_writes_the_line_into_today_s_journal_note()
    {
        var tasks = new ScriptedTaskService();
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now), tasks: tasks);
        var app = Open(host);

        Type(app, "Standup: ledger demo moved to Thursday.");
        app.Find("[data-testid='inbox-journal-field']").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        app.WaitForAssertion(() => Assert.Single(app.FindAll("[data-testid='inbox-line']")));
        var journal = host.Service<NoteViewProjection>().Journal(Today);
        Assert.NotNull(journal);
        Assert.Equal("- 09:12 Standup: ledger demo moved to Thursday.", journal.Body);
        Assert.Equal(string.Empty, Draft(app));

        var line = app.Find("[data-testid='inbox-line']");
        Assert.Equal("09:12", line.QuerySelector("[data-testid='inbox-line-time']")!.TextContent);
        Assert.Equal("Standup: ledger demo moved to Thursday.", line.QuerySelector("[data-testid='inbox-line-text']")!.TextContent);
        Assert.Null(line.QuerySelector("[data-testid='inbox-line-life']"));
        Assert.Null(line.QuerySelector("[data-testid='inbox-line-task']"));

        app.WaitForAssertion(() => Assert.Equal(journal.Id, Assert.Single(tasks.Pushed).Id));
    }

    /// <summary>Shift+Enter is a new line in the field, not a send; and the library helper
    /// that keeps a plain Enter from writing one is armed on the field.</summary>
    [Fact]
    public void Shift_Enter_and_other_keys_send_nothing()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        var app = Open(host);
        Type(app, "First line");

        var field = app.Find("[data-testid='inbox-journal-field']");
        field.KeyDown(new KeyboardEventArgs { Key = "Enter", ShiftKey = true });
        field.KeyDown(new KeyboardEventArgs { Key = "a" });
        field.KeyDown(new KeyboardEventArgs { Key = "Enter", IsComposing = true });

        Assert.Null(host.Service<NoteViewProjection>().Journal(Today));
        Assert.Equal("First line", Draft(app));
        app.WaitForAssertion(() => Assert.Contains(
            host.JSInterop.Invocations,
            call => call.Identifier == "backlogEnterSends" && Equals(call.Arguments[0], "inbox-journal-field")));
    }

    [Fact]
    public void The_send_button_sends_and_blank_words_send_nothing()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        var app = Open(host);

        Type(app, "   ");
        app.Find("[data-testid='inbox-journal-field']").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        Assert.Null(host.Service<NoteViewProjection>().Journal(Today));
        Assert.True(app.Find("[data-testid='inbox-journal-send']").HasAttribute("disabled"));

        Type(app, "Coffee with Ana");
        app.Find("[data-testid='inbox-journal-send']").Click();

        app.WaitForAssertion(() => Assert.Equal("- 09:12 Coffee with Ana", host.Service<NoteViewProjection>().Journal(Today)!.Body));
    }

    /// <summary>A line is read-only: no link, button or tab stop — just its time, its words
    /// and the marks it already carries. Lines run newest first with the rest of today.</summary>
    [Fact]
    public async Task Today_s_lines_are_read_only_newest_first_and_carry_their_marks()
    {
        var clock = new FakeTimeProvider(Now);
        using var host = ShellHost.Paired(clock: clock);
        var notes = host.Service<NoteViewProjection>();
        await notes.AppendJournalLineAsync("Slept badly", "personal", cancellationToken: Cancellation);
        clock.Advance(TimeSpan.FromMinutes(5));
        await notes.AppendJournalLineAsync("Ask Amsterdam about the cut-off", "work", isTask: true, cancellationToken: Cancellation);
        var app = Open(host);

        app.WaitForAssertion(() => Assert.Equal(2, app.FindAll("[data-testid='inbox-line']").Count));
        Assert.Equal(["09:17", "09:12"], Times(app));

        var lines = app.FindAll("[data-testid='inbox-line']");
        Assert.All(lines, line =>
        {
            Assert.Empty(line.QuerySelectorAll("a, button, [tabindex]"));
            Assert.Null(line.GetAttribute("tabindex"));
        });
        Assert.Equal("Work", lines[0].QuerySelector("[data-testid='inbox-line-life']")!.TextContent.Trim());
        Assert.Equal("→ inbox tonight", lines[0].QuerySelector("[data-testid='inbox-line-task']")!.TextContent.Trim());
        Assert.Equal("Personal", lines[1].QuerySelector("[data-testid='inbox-line-life']")!.TextContent.Trim());
    }

    [Fact]
    public async Task Another_day_s_journal_is_not_shown()
    {
        var clock = new FakeTimeProvider(Now.AddDays(-1));
        using var host = ShellHost.Paired(clock: clock);
        await host.Service<NoteViewProjection>().AppendJournalLineAsync("Yesterday's thought", cancellationToken: Cancellation);
        clock.SetUtcNow(Now);
        var app = Open(host);

        app.Find("[data-testid='inbox-kind-journal']").Click();

        app.WaitForAssertion(() => Assert.Contains("Nothing jotted today", app.Find("[data-testid='journal-empty']").TextContent, StringComparison.Ordinal));
        Assert.Empty(app.FindAll("[data-testid='inbox-line']"));
    }

    [Fact]
    public async Task The_journal_chip_narrows_the_stream_to_today_s_lines()
    {
        var clock = new FakeTimeProvider(Now);
        var inbox = new ScriptedInboxService(new InboxItem(Guid.CreateVersion7(), "Buy filters", "mobile", Now.AddMinutes(-30)));
        using var host = ShellHost.Paired(inbox: inbox, clock: clock);
        await host.Service<NoteViewProjection>().AppendJournalLineAsync("Slept badly", cancellationToken: Cancellation);
        var app = Open(host);
        app.WaitForAssertion(() => Assert.Equal(2, app.FindAll("[data-testid='inbox-list'] > li").Count));

        Assert.Equal(
            ["All", "Journal", "Captures", "Notes", "Meetings"],
            app.Find("[data-testid='inbox-kinds']").QuerySelectorAll("button").Select(chip => chip.TextContent.Trim()));

        app.Find("[data-testid='inbox-kind-journal']").Click();

        app.WaitForAssertion(() => Assert.Single(app.FindAll("[data-testid='inbox-list'] > li")));
        Assert.Single(app.FindAll("[data-testid='inbox-line']"));
        Assert.Empty(app.FindAll("[data-testid='inbox-row']"));
    }

    /// <summary>Earlier days' captures the desktop has not taken in fold into one row
    /// above the stream on All, and a tap on it presses Captures, which lists them.</summary>
    [Fact]
    public void Earlier_days_waiting_captures_fold_into_a_tray_that_presses_captures()
    {
        var inbox = new ScriptedInboxService(
            new InboxItem(Guid.CreateVersion7(), "Call the plumber", "mobile", Now.AddDays(-1)),
            new InboxItem(Guid.CreateVersion7(), "Idea: weekly digest", "mobile", Now.AddDays(-2)),
            new InboxItem(Guid.CreateVersion7(), "Buy filters", "mobile", Now.AddMinutes(-30)));
        using var host = ShellHost.Paired(inbox: inbox, clock: new FakeTimeProvider(Now));
        var app = Open(host);

        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='inbox-tray']")));
        Assert.Equal("2 from earlier days waiting for the desktop", app.Find("[data-testid='inbox-tray-title']").TextContent);
        Assert.Equal("Call the plumber · Idea: weekly digest", app.Find("[data-testid='inbox-tray-items']").TextContent);
        Assert.Equal(["Buy filters"], app.FindAll("[data-testid='inbox-row-title']").Select(title => title.TextContent));

        app.Find("[data-testid='inbox-tray']").Click();

        app.WaitForAssertion(() => Assert.Equal("true", app.Find("[data-testid='inbox-kind-captures']").GetAttribute("aria-pressed")));
        Assert.Empty(app.FindAll("[data-testid='inbox-tray']"));
        Assert.Equal(3, app.FindAll("[data-testid='inbox-row']").Count);
    }

    [Fact]
    public void Dictation_appends_to_the_words_and_is_hidden_where_the_phone_cannot_dictate()
    {
        using (var mute = ShellHost.Paired(clock: new FakeTimeProvider(Now)))
        {
            var quiet = Open(mute);
            Assert.Empty(quiet.FindAll("[data-testid='inbox-journal-dictate']"));
        }

        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        host.Speech.Supported = true;
        var app = Open(host);

        Type(app, "coffee");
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='inbox-journal-dictate']")));
        app.Find("[data-testid='inbox-journal-dictate']").Click();
        app.WaitForAssertion(() => Assert.True(host.Speech.IsListening));

        host.Speech.Complete(SpeechTranscript.Heard("with Sam"));

        app.WaitForAssertion(() => Assert.Equal("coffee with Sam", Draft(app)));
    }

    [Fact]
    public void Unsent_words_survive_a_tab_switch()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        var app = Open(host);
        Type(app, "Half a thought");

        host.Navigation.NavigateTo("");
        app.WaitForAssertion(() => Assert.Empty(app.FindAll("[data-testid='inbox-journal']")));
        host.Navigation.NavigateTo("inbox");

        app.WaitForAssertion(() => Assert.Equal("Half a thought", Draft(app)));
    }

    [Fact]
    public void A_line_whose_write_fails_keeps_its_words_and_says_why()
    {
        var store = new JournalShareTargetTests.RefusingAddStore { Refuse = true };
        using var host = ShellHost.Paired(store: store, clock: new FakeTimeProvider(Now));
        var app = Open(host);

        Type(app, "Lunch walk");
        app.Find("[data-testid='inbox-journal-send']").Click();

        app.WaitForAssertion(() => Assert.Contains("Couldn't keep the line", app.Find("[data-testid='inbox-journal-status']").TextContent, StringComparison.Ordinal));
        Assert.Equal("Lunch walk", Draft(app));
    }

    private static IRenderedComponent<Routes> Open(ShellHost host)
    {
        var app = host.Open("inbox");
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='inbox-journal']")));
        return app;
    }

    private static void Type(IRenderedComponent<Routes> app, string text) =>
        app.Find("[data-testid='inbox-journal-field']").Input(text);

    private static string Draft(IRenderedComponent<Routes> app) =>
        app.Find("[data-testid='inbox-journal-field']").GetAttribute("value") ?? string.Empty;

    private static List<string> Times(IRenderedComponent<Routes> app) =>
        [.. app.FindAll("[data-testid='inbox-line-time']").Select(time => time.TextContent)];
}
