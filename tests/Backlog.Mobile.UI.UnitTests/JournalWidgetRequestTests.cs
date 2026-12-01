using Backlog.Mobile.UI.Notes;
using Backlog.Mobile.UI.Services;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>
/// The Journal widget on the Android home screen (.devbook/domain/inbox/features.md#journal-widget):
/// the head hands the tap over, and the layout follows it to the Journal tab on today with the
/// composer's field focused — also when the tap launched the app before the layout was drawn,
/// from another tab or a past day, and with no signal.
/// </summary>
public sealed class JournalWidgetRequestTests
{
    /// <summary>Monday 30 November, twelve past nine, on a phone whose local zone is UTC.</summary>
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 9, 12, 0, TimeSpan.Zero);

    private static readonly DateOnly Today = new(2026, 11, 30);

    private const string DraftFieldId = "journal-draft-field";

    [Fact]
    public void A_tap_that_launched_the_app_opens_the_journal_on_today_with_the_composer_focused()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        host.Service<JournalComposeRequests>().Request();

        var app = host.Open("");

        app.WaitForAssertion(() =>
        {
            Assert.Equal("Today", app.Find(".journal-today__title").TextContent.Trim());
            Assert.Equal(DraftFieldId, app.Find("[data-testid='journal-composer'] textarea").GetAttribute("id"));
            Assert.Equal(1, FocusCalls(host));
            // The address is put back to plain journal, so a second tap is a change the page sees.
            Assert.Equal(host.Navigation.BaseUri + "journal", host.Navigation.Uri);
        });
    }

    [Fact]
    public void A_tap_while_the_app_is_open_on_another_tab_opens_the_composer()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        var app = host.Open("inbox");

        host.Service<JournalComposeRequests>().Request();

        app.WaitForAssertion(() =>
        {
            Assert.NotNull(app.Find("[data-testid='journal-composer']"));
            Assert.Equal(1, FocusCalls(host));
            Assert.Equal(host.Navigation.BaseUri + "journal", host.Navigation.Uri);
        });
    }

    [Fact]
    public void A_tap_on_a_past_day_opens_today_and_a_second_tap_focuses_the_composer_again()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        var app = host.Open("journal/2026-11-27");
        app.WaitForAssertion(() => Assert.Equal("Fri 27 Nov", app.Find(".journal-today__title").TextContent.Trim()));
        var requests = host.Service<JournalComposeRequests>();

        requests.Request();
        app.WaitForAssertion(() =>
        {
            Assert.Equal("Today", app.Find(".journal-today__title").TextContent.Trim());
            Assert.Equal(1, FocusCalls(host));
        });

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

        app.Find("[data-testid='journal-composer'] textarea").Input("Train is late");
        app.Find("[data-testid='journal-send']").Click();

        app.WaitForAssertion(() => Assert.Equal("Waiting to sync", app.Find("[data-testid='journal-sync']").TextContent));
        Assert.Equal("- 09:12 Train is late #work", host.Service<NoteViewProjection>().Journal(Today)!.Body);
        Assert.NotEmpty(host.Outbox.Entries);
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
                && Equals(invocation.Arguments[0], DraftFieldId));
}
