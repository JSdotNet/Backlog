using Backlog.Mobile.UI.Notes;
using Backlog.Mobile.UI.Outbox;
using Backlog.Mobile.UI.Services;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>
/// The Journal widget on the Android home screen (.devbook/domain/inbox/features.md#journal-widget):
/// the head hands the tap over, and the layout follows it to the Inbox with today's journal
/// field focused — also when the tap launched the app before the layout was drawn, from
/// another tab or the Inbox itself, and with no signal.
/// </summary>
public sealed class JournalWidgetRequestTests
{
    /// <summary>Monday 30 November, twelve past nine, on a phone whose local zone is UTC.</summary>
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 9, 12, 0, TimeSpan.Zero);

    private static readonly DateOnly Today = new(2026, 11, 30);

    private const string FieldId = "inbox-journal-field";

    [Fact]
    public void A_tap_that_launched_the_app_opens_the_inbox_with_the_journal_field_focused()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        host.Service<JournalComposeRequests>().Request();

        var app = host.Open("");

        app.WaitForAssertion(() =>
        {
            Assert.Equal(FieldId, app.Find("[data-testid='inbox-journal-field']").GetAttribute("id"));
            Assert.Equal(1, FocusCalls(host));
            // The address is put back to plain inbox, so a second tap is a change the page sees.
            Assert.Equal(host.Navigation.BaseUri + "inbox", host.Navigation.Uri);
        });
        Assert.Contains("tab-bar__tab--active", app.Find("[data-testid='tab-bar-inbox']").ClassList);
    }

    [Fact]
    public void A_tap_while_the_app_is_open_on_another_tab_opens_the_journal_field()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        var app = host.Open("");
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='today']")));

        host.Service<JournalComposeRequests>().Request();

        app.WaitForAssertion(() =>
        {
            Assert.NotNull(app.Find("[data-testid='inbox-journal']"));
            Assert.Equal(1, FocusCalls(host));
            Assert.Equal(host.Navigation.BaseUri + "inbox", host.Navigation.Uri);
        });
    }

    [Fact]
    public void A_tap_on_the_inbox_focuses_the_field_and_a_second_tap_focuses_it_again()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        var app = host.Open("inbox");
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='inbox-journal']")));
        var requests = host.Service<JournalComposeRequests>();

        requests.Request();
        app.WaitForAssertion(() => Assert.Equal(1, FocusCalls(host)));

        requests.Request();
        app.WaitForAssertion(() => Assert.Equal(2, FocusCalls(host)));
    }

    [Fact]
    public void A_line_written_after_the_tap_with_no_signal_is_kept_on_the_phone()
    {
        var tasks = new ScriptedTaskService { State = InboxServiceState.Unreachable };
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now), tasks: tasks);
        host.Service<JournalComposeRequests>().Request();
        var app = host.Open("");
        app.WaitForAssertion(() => Assert.Equal(1, FocusCalls(host)));

        app.Find("[data-testid='inbox-journal-field']").Input("Train is late");
        app.Find("[data-testid='inbox-journal-send']").Click();

        app.WaitForAssertion(() => Assert.Single(app.FindAll("[data-testid='inbox-line']")));
        var journal = host.Service<NoteViewProjection>().Journal(Today)!;
        Assert.Equal("- 09:12 Train is late", journal.Body);
        Assert.True(NoteOutboxKind.Holds(host.Outbox, journal.Id));
    }

    [Fact]
    public void An_unpaired_phone_shows_the_pairing_box()
    {
        using var host = ShellHost.Unpaired();
        host.Service<JournalComposeRequests>().Request();

        var app = host.Open("");

        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='pairing-code-field'] input")));
    }

    [Fact]
    public void The_widget_and_the_capture_shortcut_are_followed_apart()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        host.Service<CaptureOpenRequests>().Request();
        var app = host.Open("");
        app.WaitForAssertion(() => Assert.Equal(host.Navigation.BaseUri + "capture?from=inbox", host.Navigation.Uri));

        Assert.Equal(0, FocusCalls(host));
    }

    private static int FocusCalls(ShellHost host) =>
        host.JSInterop.Invocations
            .Count(invocation => invocation.Identifier == "backlogFocus"
                && invocation.Arguments.Count > 0
                && Equals(invocation.Arguments[0], FieldId));
}
