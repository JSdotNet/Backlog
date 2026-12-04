using Microsoft.Extensions.Time.Testing;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>
/// The Journal tab's old addresses (JournalRedirect): the phone has no Journal tab, so each
/// opens the Inbox, replacing the address so Back does not land on it again — the widget's
/// compose address with the journal field focused.
/// </summary>
public sealed class JournalRedirectTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 9, 12, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("journal")]
    [InlineData("journal/days")]
    [InlineData("journal/2026-11-27")]
    public void An_old_journal_address_opens_the_inbox(string address)
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        var app = host.Open(address);

        app.WaitForAssertion(() => Assert.Equal(host.Navigation.BaseUri + "inbox", host.Navigation.Uri));
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='inbox-journal']")));
        Assert.Contains("tab-bar__tab--active", app.Find("[data-testid='tab-bar-inbox']").ClassList);
        Assert.Empty(app.FindAll("[data-testid='tab-bar-journal']"));
    }

    [Fact]
    public void The_old_compose_address_opens_the_inbox_with_the_journal_field_focused()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        var app = host.Open("journal?compose=true");

        app.WaitForAssertion(() =>
        {
            Assert.Equal(host.Navigation.BaseUri + "inbox", host.Navigation.Uri);
            Assert.Contains(
                host.JSInterop.Invocations,
                call => call.Identifier == "backlogFocus" && Equals(call.Arguments[0], "inbox-journal-field"));
        });
    }
}
