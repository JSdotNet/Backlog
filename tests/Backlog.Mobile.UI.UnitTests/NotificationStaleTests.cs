using Backlog.Mobile.UI.Components;
using Backlog.Modules.Notifications.Abstractions;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>
/// A notification its owner stopped pushing, on the phone's Notifications screen: stale past
/// two of the owner's open refreshes, listed past the pager's end and never counted, and a
/// Dismiss that hides it on this phone alone until the owner pushes it again.
/// </summary>
/// <remarks>Rule: .devbook/domain/notifications/requirements.md#requirement-the-phone-marks-a-notification-its-owner-stopped-refreshing-as-stale,
/// .devbook/domain/notifications/requirements.md#requirement-a-stale-card-is-dismissed-on-the-phone-alone</remarks>
public sealed class NotificationStaleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);

    private static (ShellHost Host, ScriptedNotificationService Service) Phone(NotificationSnapshot notification, DateTimeOffset pushedAt)
    {
        var service = new ScriptedNotificationService();
        service.Publish(notification, pushedAt, ownerName: "LAPTOP-OLD");
        return (ShellHost.Paired(clock: new FakeTimeProvider(Now), notifications: service), service);
    }

    private static string Position(IRenderedComponent<Routes> app) =>
        app.Find("[data-testid='notifications-pager-position']").TextContent.Trim();

    [Fact]
    public void A_sleeping_owner_within_two_refreshes()
    {
        var question = TestNotifications.Question("Which release note?", Now.AddDays(-20), TestNotifications.YesNo);
        var (host, _) = Phone(question, Now.AddDays(-13));
        using var disposing = host;

        var app = host.Open("notifications");

        app.WaitForAssertion(() => Assert.Equal("1 / 1", Position(app)));
        var card = app.Find("[data-testid='notifications-pager-card'] [data-testid='notification-card']");
        Assert.Null(card.GetAttribute("data-stale"));
        Assert.Contains("delivers on wake", card.QuerySelector("[data-testid='notification-owner']")!.TextContent);
        Assert.Empty(app.FindAll("[data-testid='notifications-pager-stale']"));
    }

    [Fact]
    public void An_owner_that_stopped_refreshing()
    {
        var question = TestNotifications.Question("Which release note?", Now.AddDays(-20), TestNotifications.YesNo);
        var (host, _) = Phone(question, Now.AddDays(-15));
        using var disposing = host;

        var app = host.Open("notifications");

        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notifications-pager-stale']")));
        Assert.NotNull(app.Find("[data-testid='notifications-pager-done']"));
        Assert.Empty(app.FindAll("[data-testid='notifications-pager-card']"));

        var card = app.Find("[data-testid='notifications-pager-stale'] [data-testid='notification-card']");
        Assert.Equal("true", card.GetAttribute("data-stale"));
        Assert.Equal("Stale", card.QuerySelector("[data-testid='notification-stale']")!.TextContent.Trim());
        Assert.StartsWith("No longer coming back from LAPTOP-OLD", card.QuerySelector("[data-testid='notification-stale-note']")!.TextContent.Trim());
        Assert.NotNull(card.QuerySelector("[data-testid='notification-dismiss-here']"));
        Assert.Null(card.QuerySelector("[data-testid='notification-answer']"));
        Assert.Null(card.QuerySelector("[data-testid='notification-choice-yes']"));
    }

    [Fact]
    public void Dismissing_a_stale_card()
    {
        var alert = TestNotifications.Alert("Remark left on the tech chapter", Now.AddDays(-30));
        var (host, service) = Phone(alert, Now.AddDays(-15));
        using var disposing = host;
        var app = host.Open("notifications");
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-dismiss-here']")));

        app.Find("[data-testid='notification-dismiss-here']").Click();

        app.WaitForAssertion(() => Assert.Empty(app.FindAll("[data-testid='notifications-pager-stale']")));
        Assert.Empty(host.Outbox.Entries);
        Assert.Empty(service.Replies);
        Assert.Null(host.Service<Backlog.Mobile.UI.Notifications.NotificationViewProjection>().Find(alert.Id));
    }

    [Fact]
    public void The_owner_pushes_it_again()
    {
        var question = TestNotifications.Question("Which release note?", Now.AddDays(-20), TestNotifications.YesNo);
        var (host, service) = Phone(question, Now.AddDays(-15));
        using var disposing = host;
        var app = host.Open("notifications");
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-dismiss-here']")));
        app.Find("[data-testid='notification-dismiss-here']").Click();
        app.WaitForAssertion(() => Assert.Empty(app.FindAll("[data-testid='notifications-pager-stale']")));

        service.Publish(question, Now.AddMinutes(-1), ownerName: "LAPTOP-OLD");
        host.Service<Backlog.Mobile.UI.Services.AppLifecycle>().Resume();

        // The pager was at its end, and stays there: the card comes back as one new item waiting.
        app.WaitForAssertion(() => Assert.Contains("1 new", app.Find("[data-testid='notifications-pager-end']").TextContent));
        app.Find("[data-testid='notifications-pager-again']").Click();

        app.WaitForAssertion(() => Assert.Equal("1 / 1", Position(app)));
        Assert.Null(app.Find("[data-testid='notifications-pager-card'] [data-testid='notification-card']").GetAttribute("data-stale"));
        Assert.NotNull(app.Find("[data-testid='notification-choice-yes']"));
    }
}
