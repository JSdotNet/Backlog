using Backlog.Mobile.UI.Components;
using Backlog.Mobile.UI.Outbox;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Sync;
using Backlog.Modules.Sync.Contracts.DataTransferObjects.Notifications;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>
/// The phone's notification card (<c>.devbook/domain/notifications/features.md#answering-from-another-device</c>):
/// the feed pulled when it opens, the card with its kind, severity, age, owner and whether the
/// owner is running, the answer controls a question's shape asks for, the reply queued through
/// the outbox, and the owner's verdict once the feed brings it back. These open the card on its
/// detail, which draws every notification, settled ones included; the Notifications screen's pager is
/// <see cref="NotificationPagerScreenTests"/>.
/// </summary>
public sealed class NotificationScreenTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 9, 41, 0, TimeSpan.Zero);

    /// <summary>The first notification <see cref="Phone"/> published: the card the test opens.</summary>
    private Guid _card;

    private static FakeTimeProvider Clock() => new(Now);

    private (ShellHost Host, ScriptedNotificationService Service, FakeTimeProvider Clock) Phone(params NotificationSnapshot[] notifications)
    {
        var clock = Clock();
        var service = new ScriptedNotificationService();
        foreach (var notification in notifications) service.Publish(notification, Now.AddMinutes(-1));
        if (notifications.Length > 0) _card = notifications[0].Id;

        return (ShellHost.Paired(clock: clock, notifications: service), service, clock);
    }

    /// <summary>Opens the first notification's detail.</summary>
    private IRenderedComponent<Routes> OpenCard(ShellHost host) => host.Open($"notifications/{_card}");

    private static void PullAgain(ShellHost host) => host.Service<Backlog.Mobile.UI.Services.AppLifecycle>().Resume();

    private static NotificationSnapshot Migration(AnswerSpec? spec = null) =>
        TestNotifications.Question("Run the migration against staging?", Now.AddMinutes(-2), spec,
            summary: "Session sync-version-check wants to apply 0042_add_device_kind.",
            body: "Three tables change.\n\n```mermaid\nflowchart LR\n  A[Pair phone] --> B[Capture note]\n```\n");

    private static List<string> Tabs(IRenderedComponent<Routes> app) =>
        [.. app.FindAll("[data-testid='tab-bar'] a").Select(tab => tab.TextContent.Trim())];

    /// <summary>The Notifications tab follows Inbox and is icon-only
    /// (<c>.devbook/design/interaction-guidelines.md#phone-tab-bar</c>): the bell alone shows, and
    /// the word stays its name and its tooltip. The app bar keeps only the sync line and the cog.</summary>
    [Fact]
    public void The_tab_shows_once_the_phone_holds_a_notification()
    {
        var (host, _, _) = Phone(Migration());
        using var disposing = host;

        var app = host.Open("");

        app.WaitForAssertion(() => Assert.Contains("Notifications", Tabs(app)));
        Assert.Equal(["Today", "Inbox", "Notifications"], Tabs(app));

        var tab = app.Find("[data-testid='tab-bar-notifications']");
        Assert.Equal("notifications", tab.GetAttribute("href"));
        Assert.Equal("Notifications", tab.GetAttribute("title"));
        Assert.Equal("Notifications", tab.QuerySelector(".sr-only")!.TextContent);
        Assert.Null(tab.QuerySelector(".tab-bar__label"));
        Assert.Equal("true", tab.QuerySelector(".tab-bar__icon .bell-icon")!.GetAttribute("aria-hidden"));
        // With no word under it, the bell is drawn at icon-lg rather than its siblings' icon-md.
        Assert.Equal("32", tab.QuerySelector(".tab-bar__icon .bell-icon")!.GetAttribute("width"));

        Assert.Empty(app.FindAll("[data-testid='app-notifications']"));
        Assert.Equal(
            ["sync-status-button", "app-settings"],
            app.FindAll(".app-bar__end > [data-testid]")
                .Select(part => part.GetAttribute("data-testid"))
                // The cog's closed sheet is the cog's own, not a third control.
                .Where(id => id != "app-settings-sheet"));
    }

    /// <remarks>Rule: .devbook/domain/notifications/requirements.md#requirement-hidden-questions-can-be-shown-again</remarks>
    [Fact]
    public void Opening_a_hidden_question()
    {
        var (host, _, _) = Phone(Migration());
        using var disposing = host;
        var app = OpenCard(host);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-hide']")));

        app.Find("[data-testid='notification-hide']").Click();

        app.WaitForAssertion(() => Assert.Equal(
            "Hidden on this phone. It stays open and unanswered on WORKSTATION-01.",
            app.Find("[data-testid='notification-hidden']").TextContent.Trim()));
        Assert.Empty(app.FindAll("[data-testid='notification-answer']"));
        Assert.Empty(app.FindAll("[data-testid='notification-choice-yes']"));
        Assert.Empty(app.FindAll("[data-testid='notification-hide']"));

        app.Find("[data-testid='notification-show-again']").Click();

        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-choice-yes']")));
        Assert.Empty(app.FindAll("[data-testid='notification-hidden']"));
        Assert.Empty(host.Outbox.Entries);
    }

    [Fact]
    public void No_notification_means_no_tab()
    {
        var (host, service, _) = Phone();
        using var disposing = host;

        var app = host.Open("");

        app.WaitForAssertion(() => Assert.True(service.Pulls > 0));
        Assert.Equal(["Today", "Inbox"], Tabs(app));
        Assert.Empty(app.FindAll("[data-testid='tab-bar-notifications']"));
    }

    [Fact]
    public void The_tab_appears_on_the_screen_that_is_open_when_a_pull_brings_the_first_notification()
    {
        var (host, service, _) = Phone();
        using var disposing = host;
        var app = host.Open("inbox");
        app.WaitForAssertion(() => Assert.True(service.Pulls > 0));
        Assert.Empty(app.FindAll("[data-testid='tab-bar-notifications']"));

        service.Publish(Migration(), Now);
        PullAgain(host);

        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='tab-bar-notifications']")));
        Assert.EndsWith("/inbox", host.Navigation.Uri, StringComparison.Ordinal);
        Assert.Contains("tab-bar__tab--active", app.Find("[data-testid='tab-bar-inbox']").ClassList);
        Assert.DoesNotContain("tab-bar__tab--active", app.Find("[data-testid='tab-bar-notifications']").ClassList);
    }

    [Fact]
    public void Forgetting_the_device_takes_the_tab_away()
    {
        var (host, _, _) = Phone(Migration());
        using var disposing = host;
        var app = host.Open("");
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='tab-bar-notifications']")));

        app.Find("[data-testid='sync-status-button']").Click();
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='forget-device-dialog']")));
        app.Find("[data-testid='forget-device-confirm']").Click();

        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='pairing-code-field'] input")));
        Assert.Empty(app.FindAll("[data-testid='tab-bar-notifications']"));
    }

    /// <summary>The tab is lit on the list and on any notification's detail, and no other tab is.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_tab_is_lit_on_the_notifications_screen_and_its_details(bool detail)
    {
        var (host, _, _) = Phone(Migration());
        using var disposing = host;

        var app = host.Open(detail ? $"notifications/{_card}" : "notifications");

        app.WaitForAssertion(() => Assert.Equal("page", app.Find("[data-testid='tab-bar-notifications']").GetAttribute("aria-current")));
        var lit = Assert.Single(app.FindAll("[data-testid='tab-bar'] .tab-bar__tab--active"));
        Assert.Equal("tab-bar-notifications", lit.GetAttribute("data-testid"));
        Assert.Single(app.FindAll("[data-testid='tab-bar'] a[aria-current]"));
    }

    [Fact]
    public void The_tab_is_not_lit_on_today()
    {
        var (host, _, _) = Phone(Migration());
        using var disposing = host;

        var app = host.Open("");

        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='tab-bar-notifications']")));
        var tab = app.Find("[data-testid='tab-bar-notifications']");
        Assert.Null(tab.GetAttribute("aria-current"));
        Assert.DoesNotContain("tab-bar__tab--active", tab.ClassList);
        Assert.Contains("tab-bar__tab--active", app.Find("[data-testid='tab-bar-today']").ClassList);
    }

    [Fact]
    public void A_card_says_its_kind_severity_age_and_that_its_owner_is_online()
    {
        var (host, service, _) = Phone(Migration());
        using var disposing = host;

        var app = OpenCard(host);

        app.WaitForAssertion(() => Assert.Single(app.FindAll("[data-testid='notification-card']")));
        Assert.Equal("Question", app.Find("[data-testid='notification-kind']").TextContent.Trim());
        Assert.Equal("Warning", app.Find("[data-testid='notification-severity']").TextContent.Trim());
        // Each a glyph, the word its tooltip and hidden for a screen reader.
        Assert.NotNull(app.Find("[data-testid='notification-kind'] svg.circle-help-icon"));
        Assert.Equal("Question", app.Find("[data-testid='notification-kind']").GetAttribute("title"));
        Assert.Equal("Question", app.Find("[data-testid='notification-kind'] .sr-only").TextContent);
        Assert.NotNull(app.Find("[data-testid='notification-severity'] svg.triangle-alert-icon"));
        Assert.Equal("Warning", app.Find("[data-testid='notification-severity']").GetAttribute("title"));
        Assert.Equal("2m ago", app.Find("[data-testid='notification-age']").TextContent);
        Assert.Equal("Owned by WORKSTATION-01 · online", app.Find("[data-testid='notification-owner']").TextContent.Trim());
        Assert.Equal("done", app.Find("[data-testid='notification-presence']").GetAttribute("data-tone"));
        Assert.True(service.Pulls > 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_pager_and_the_detail_draw_the_origin_line(bool detail)
    {
        var question = Migration() with { Origin = new NotificationOrigin("Claude Code", "JSdotNet/Backlog · Notification origin") };
        var (host, _, _) = Phone(question);
        using var disposing = host;

        var app = host.Open(detail ? $"notifications/{question.Id}" : "notifications");

        app.WaitForAssertion(() => Assert.Equal("Claude Code", app.Find("[data-testid='notification-origin-system']").TextContent.Trim()));
        Assert.Equal("JSdotNet/Backlog · Notification origin", app.Find("[data-testid='notification-origin-place']").TextContent);
        // Claude Code is a system the app knows: the AI agent's sparkles, its name the tooltip.
        Assert.NotNull(app.Find("[data-testid='notification-origin-system'] svg.sparkles-icon"));
        Assert.Equal("Claude Code", app.Find("[data-testid='notification-origin-system']").GetAttribute("title"));
        // One line with the kind, the severity and the age.
        Assert.NotNull(app.Find("header.phone-notification__meta [data-testid='notification-origin']"));
    }

    [Fact]
    public void A_system_the_app_does_not_know_keeps_its_name_in_the_badge()
    {
        var question = Migration() with { Origin = new NotificationOrigin("Jira", "BL-7") };
        var (host, _, _) = Phone(question);
        using var disposing = host;

        var app = host.Open("notifications");

        app.WaitForAssertion(() => Assert.Equal("Jira", app.Find("[data-testid='notification-origin-system']").TextContent.Trim()));
        Assert.Empty(app.FindAll("[data-testid='notification-origin-system'] svg"));
    }

    [Fact]
    public void A_notification_without_an_origin_draws_no_origin_line()
    {
        var (host, _, _) = Phone(Migration());
        using var disposing = host;

        var app = OpenCard(host);

        app.WaitForAssertion(() => Assert.Single(app.FindAll("[data-testid='notification-card']")));
        Assert.Empty(app.FindAll("[data-testid='notification-origin']"));
    }

    [Fact]
    public void An_owner_that_stopped_pushing_is_offline_and_a_reply_delivers_on_wake()
    {
        var clock = Clock();
        var service = new ScriptedNotificationService();
        var question = TestNotifications.Question("What should the release note say?", Now.AddMinutes(-40), TestNotifications.ReleaseNote);
        service.Publish(question, Now.AddMinutes(-31), ownerName: "LAPTOP-JS");
        using var host = ShellHost.Paired(clock: clock, notifications: service);

        var app = host.Open($"notifications/{question.Id}");

        app.WaitForAssertion(() => Assert.Equal(
            "Owned by LAPTOP-JS · offline since 09:10, delivers on wake",
            app.Find("[data-testid='notification-owner']").TextContent.Trim()));
        Assert.Equal("pending", app.Find("[data-testid='notification-presence']").GetAttribute("data-tone"));
    }

    [Fact]
    public void Tapping_a_choice_queues_one_reply_and_the_card_waits_for_the_owner()
    {
        var question = Migration();
        var (host, service, _) = Phone(question);
        using var disposing = host;
        var app = OpenCard(host);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-choice-yes']")));

        Assert.Contains("btn--primary", app.Find("[data-testid='notification-choice-yes']").ClassList);
        app.Find("[data-testid='notification-choice-yes']").Click();

        app.WaitForAssertion(() => Assert.Single(service.Replies));
        var reply = service.Replies[0];
        Assert.Equal(question.Id, reply.NotificationId);
        Assert.Equal(TestNotifications.Owner, reply.OwnerInstanceId);
        Assert.Equal(["yes"], reply.ChoiceIds);
        Assert.Null(reply.Text);

        app.WaitForAssertion(() => Assert.Equal(
            "Answer sent, waiting for WORKSTATION-01 to accept it.",
            app.Find("[data-testid='notification-standing']").TextContent));
        Assert.Empty(app.FindAll("[data-testid='notification-answer']"));
        Assert.Empty(host.Outbox.Entries);
    }

    [Fact]
    public void A_reply_made_with_no_signal_is_kept_in_the_outbox()
    {
        var (host, service, _) = Phone(Migration());
        using var disposing = host;
        var app = OpenCard(host);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-choice-no']")));
        service.State = InboxServiceState.Unreachable;

        app.Find("[data-testid='notification-choice-no']").Click();

        app.WaitForAssertion(() => Assert.Equal(
            "Your answer is waiting to be sent.",
            app.Find("[data-testid='notification-standing']").TextContent));
        var entry = Assert.Single(host.Outbox.Entries);
        Assert.Equal(ReplyOutboxKind.Token, entry.Kind);
        Assert.Equal(["no"], ReplyOutboxKind.Read(entry).ChoiceIds);
        Assert.Empty(service.Replies);
    }

    [Fact]
    public void The_owner_accepting_the_phones_reply_reads_answered_from_this_phone()
    {
        var question = Migration();
        var (host, service, clock) = Phone(question);
        using var disposing = host;
        var app = OpenCard(host);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-choice-yes']")));
        app.Find("[data-testid='notification-choice-yes']").Click();
        app.WaitForAssertion(() => Assert.Single(service.Replies));

        // The owner accepts it on its next exchange, and pushes the notification answered.
        service.Publish(TestNotifications.Answered(question, service.Replies[0].Id, Guid.NewGuid(), Now.AddMinutes(1), "yes"), Now.AddMinutes(1));
        PullAgain(host);

        app.WaitForAssertion(() => Assert.Equal(
            "Answered from this phone · Yes, run it",
            app.Find("[data-testid='notification-standing']").TextContent));
        Assert.Equal("answered-here", app.Find("[data-testid='notification-card']").GetAttribute("data-standing"));
    }

    [Fact]
    public void An_answer_from_elsewhere_shows_the_answer_that_won()
    {
        var question = Migration();
        var (host, service, _) = Phone(question);
        using var disposing = host;
        service.Publish(TestNotifications.Answered(question, Guid.NewGuid(), Guid.NewGuid(), Now, "no"), Now);

        var app = OpenCard(host);

        app.WaitForAssertion(() => Assert.Equal(
            "Answered elsewhere · Not now",
            app.Find("[data-testid='notification-standing']").TextContent));
        Assert.Empty(app.FindAll("[data-testid='notification-answer']"));
    }

    [Fact]
    public void A_rejected_reply_says_why_and_offers_the_answer_again()
    {
        var question = Migration();
        var (host, service, _) = Phone(question);
        using var disposing = host;
        var app = OpenCard(host);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-choice-yes']")));
        app.Find("[data-testid='notification-choice-yes']").Click();
        app.WaitForAssertion(() => Assert.Single(service.Replies));

        service.Publish(question, Now.AddMinutes(1), rejected:
            [TestNotifications.Rejected(service.Replies[0].Id, Guid.NewGuid(), "This question is closed.", Now.AddMinutes(1))]);
        PullAgain(host);

        app.WaitForAssertion(() => Assert.Contains(
            "WORKSTATION-01 turned your answer down: This question is closed. You can answer again.",
            app.Find("[data-testid='notification-rejected']").TextContent,
            StringComparison.Ordinal));
        Assert.NotNull(app.Find("[data-testid='notification-choice-yes']"));
        Assert.Equal("rejected", app.Find("[data-testid='notification-card']").GetAttribute("data-standing"));
    }

    [Fact]
    public void An_owner_only_question_is_read_only_here()
    {
        var (host, _, _) = Phone(Migration(TestNotifications.YesNo with { AnswerOn = AnswerOn.Owner }));
        using var disposing = host;

        var app = OpenCard(host);

        app.WaitForAssertion(() => Assert.Equal(
            "Only WORKSTATION-01 takes an answer to this one.",
            app.Find("[data-testid='notification-standing']").TextContent));
        Assert.Empty(app.FindAll("[data-testid='notification-answer']"));
        Assert.Empty(app.FindAll("button[data-testid^='notification-choice-']"));
    }

    [Fact]
    public void A_multiple_choice_question_sends_the_picked_boxes()
    {
        var (host, service, _) = Phone(TestNotifications.Question("Which journeys should QA rerun?", Now.AddMinutes(-1), TestNotifications.Journeys));
        using var disposing = host;
        var app = OpenCard(host);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-checkboxes']")));

        Assert.True(app.Find("[data-testid='notification-submit']").HasAttribute("disabled"));
        Assert.Equal("Pick 1 to 2", app.Find(".phone-notification__legend").TextContent);

        app.Find("[data-testid='notification-check-pair'] input").Change(true);
        app.Find("[data-testid='notification-check-sync'] input").Change(true);
        Assert.False(app.Find("[data-testid='notification-submit']").HasAttribute("disabled"));
        app.Find("[data-testid='notification-submit']").Click();

        app.WaitForAssertion(() => Assert.Equal(["pair", "sync"], Assert.Single(service.Replies).ChoiceIds));
    }

    [Fact]
    public void An_open_question_sends_the_typed_answer_as_plain_text()
    {
        var (host, service, _) = Phone(TestNotifications.Question("What should the release note say?", Now.AddMinutes(-14), TestNotifications.ReleaseNote));
        using var disposing = host;
        var app = OpenCard(host);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-text'] textarea")));

        Assert.Equal("Write an answer…", app.Find("[data-testid='notification-text'] textarea").GetAttribute("placeholder"));
        Assert.True(app.Find("[data-testid='notification-send']").HasAttribute("disabled"));

        app.Find("[data-testid='notification-text'] textarea").Input("Phones answer questions now.");
        app.Find("[data-testid='notification-send']").Click();

        app.WaitForAssertion(() => Assert.Equal("Phones answer questions now.", Assert.Single(service.Replies).Text));
        Assert.Empty(service.Replies[0].ChoiceIds);
    }

    [Fact]
    public void A_choice_that_takes_text_asks_for_its_words_before_it_sends()
    {
        var (host, service, _) = Phone(TestNotifications.Question("Approve the validation of run-58?", Now.AddMinutes(-3), TestNotifications.Validation()));
        using var disposing = host;
        var app = OpenCard(host);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-choice-revise']")));

        app.Find("[data-testid='notification-choice-revise']").Click();

        var box = app.Find("[data-testid='notification-choice-text'] textarea");
        Assert.Equal("What should change?", box.GetAttribute("placeholder"));
        Assert.Equal("2000", box.GetAttribute("maxlength"));
        Assert.True(app.Find("[data-testid='notification-choice-send']").HasAttribute("disabled"));
        Assert.Empty(service.Replies);
        Assert.Empty(host.Outbox.Entries);

        app.Find("[data-testid='notification-choice-text'] textarea").Input("The toast overlaps the header");
        app.Find("[data-testid='notification-choice-send']").Click();

        app.WaitForAssertion(() => Assert.Single(service.Replies));
        Assert.Equal(["revise"], service.Replies[0].ChoiceIds);
        Assert.Equal("The toast overlaps the header", service.Replies[0].Text);
    }

    [Fact]
    public void A_quiet_choice_draws_small_after_the_buttons_and_tapping_it_queues_one_reply()
    {
        var validation = TestNotifications.Validation();
        var spec = validation with { Choices = [.. validation.Choices, new AnswerChoice("dismiss", "Dismiss", Quiet: true)] };
        var (host, service, _) = Phone(TestNotifications.Question("Approve the validation of run-58?", Now.AddMinutes(-3), spec));
        using var disposing = host;
        var app = OpenCard(host);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-choice-dismiss']")));

        Assert.Null(app.Find("[data-testid='notification-choices']").QuerySelector("[data-testid='notification-choice-dismiss']"));
        var dismiss = app.Find("[data-testid='notification-quiet-choices'] [data-testid='notification-choice-dismiss']");
        Assert.Contains("btn--ghost", dismiss.ClassList);
        Assert.Contains("btn--small", dismiss.ClassList);

        dismiss.Click();

        app.WaitForAssertion(() => Assert.Equal(["dismiss"], Assert.Single(service.Replies).ChoiceIds));
        Assert.Null(service.Replies[0].Text);
    }

    [Fact]
    public void A_quiet_choice_stays_last_below_the_words_a_choice_asks_for()
    {
        var validation = TestNotifications.Validation();
        var spec = validation with { Choices = [.. validation.Choices, new AnswerChoice("dismiss", "Dismiss", Quiet: true)] };
        var (host, _, _) = Phone(TestNotifications.Question("Approve the validation of run-58?", Now.AddMinutes(-3), spec));
        using var disposing = host;
        var app = OpenCard(host);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-choice-revise']")));

        app.Find("[data-testid='notification-choice-revise']").Click();

        Assert.NotNull(app.Find("[data-testid='notification-choice-text']"));
        var last = app.FindAll("[data-testid='notification-answer'] button, [data-testid='notification-answer'] textarea")[^1];
        Assert.Equal("notification-choice-dismiss", last.GetAttribute("data-testid"));
    }

    [Fact]
    public void Cancelling_a_choices_words_leaves_the_plain_choices_answering_at_once()
    {
        var (host, service, _) = Phone(TestNotifications.Question("Approve the validation of run-58?", Now.AddMinutes(-3), TestNotifications.Validation()));
        using var disposing = host;
        var app = OpenCard(host);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-choice-revise']")));

        app.Find("[data-testid='notification-choice-revise']").Click();
        app.Find("[data-testid='notification-choice-cancel']").Click();
        Assert.Empty(app.FindAll("[data-testid='notification-choice-text']"));

        app.Find("[data-testid='notification-choice-approve']").Click();

        app.WaitForAssertion(() => Assert.Equal(["approve"], Assert.Single(service.Replies).ChoiceIds));
        Assert.Null(service.Replies[0].Text);
    }

    [Fact]
    public void Eight_choices_wrap_and_a_note_goes_with_the_choice_into_the_outbox()
    {
        var spec = new AnswerSpec(
            [.. Enumerable.Range(1, 8).Select(n => new AnswerChoice($"c{n}", $"Choice {n}"))],
            Note: new OpenAnswer("Why, or anything the asker should know", 4000));
        var (host, service, _) = Phone(TestNotifications.Question("Which rounding rule applies to invoice totals?", Now.AddMinutes(-4), spec));
        using var disposing = host;
        var app = OpenCard(host);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-note-toggle']")));

        Assert.Equal(8, app.FindAll("button[data-testid^='notification-choice-']").Count);
        Assert.Contains("phone-notification__choices--many", app.Find("[data-testid='notification-choices']").ClassList);

        // The note is folded until the person opens it.
        var toggle = app.Find("[data-testid='notification-note-toggle']");
        Assert.Contains("Add a note (optional)", toggle.TextContent);
        Assert.Equal("false", toggle.GetAttribute("aria-expanded"));
        Assert.True(app.Find("[data-testid='notification-note']").HasAttribute("hidden"));

        toggle.Click();
        app.WaitForAssertion(() => Assert.False(app.Find("[data-testid='notification-note']").HasAttribute("hidden")));
        Assert.Equal("4000", app.Find("[data-testid='notification-note-text'] textarea").GetAttribute("maxlength"));

        app.Find("[data-testid='notification-note-text'] textarea").Input("Only for invoice totals");
        app.Find("[data-testid='notification-choice-c8']").Click();

        app.WaitForAssertion(() => Assert.Equal("Only for invoice totals", Assert.Single(service.Replies).Note));
        Assert.Equal(["c8"], service.Replies[0].ChoiceIds);
    }

    [Fact]
    public void A_question_without_a_note_draws_no_note_box()
    {
        var (host, _, _) = Phone(Migration());
        using var disposing = host;
        var app = OpenCard(host);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-choice-yes']")));

        Assert.Empty(app.FindAll("[data-testid='notification-note']"));
        Assert.DoesNotContain("phone-notification__choices--many", app.Find("[data-testid='notification-choices']").ClassList);
        Assert.Contains("phone-notification__choices--stack", app.Find("[data-testid='notification-choices']").ClassList);
    }

    /// <summary>An alert takes no answer: its one control is Dismiss, and the owner's presence
    /// is read for it as for a question, since an acknowledgement waits on the owner too.</summary>
    [Fact]
    public void An_alert_draws_dismiss_and_no_answer_controls()
    {
        var (host, _, _) = Phone(TestNotifications.Alert("Remark left on “Storage and sync”", Now.AddHours(-1)));
        using var disposing = host;

        var app = OpenCard(host);

        app.WaitForAssertion(() => Assert.Equal("Alert", app.Find("[data-testid='notification-kind']").TextContent.Trim()));
        Assert.Equal("Info", app.Find("[data-testid='notification-severity']").TextContent.Trim());
        Assert.Equal("1h ago", app.Find("[data-testid='notification-age']").TextContent);
        Assert.Empty(app.FindAll("[data-testid='notification-answer']"));
        Assert.Empty(app.FindAll("[data-testid='notification-standing']"));
        Assert.Equal("Dismiss", app.Find("[data-testid='notification-dismiss']").TextContent.Trim());
        Assert.Equal("Owned by WORKSTATION-01 · online", app.Find("[data-testid='notification-owner']").TextContent.Trim());
    }

    // --- A viewer acknowledges an alert through its owner (local ADR 0039 §2) ----------

    /// <summary><c>requirements.md</c> — scenario "The owner is offline": the owner stopped
    /// pushing, so the detail reads "delivers on wake" and the dismissal waits for it.</summary>
    [Fact]
    public void The_owner_is_offline_and_a_dismiss_delivers_on_wake()
    {
        var clock = Clock();
        var service = new ScriptedNotificationService();
        var alert = TestNotifications.Alert("Build failed on main", Now.AddMinutes(-40));
        service.Publish(alert, Now.AddMinutes(-31), ownerName: "LAPTOP-JS");
        using var host = ShellHost.Paired(clock: clock, notifications: service);
        var app = host.Open($"notifications/{alert.Id}");
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-dismiss']")));

        app.Find("[data-testid='notification-dismiss']").Click();

        app.WaitForAssertion(() => Assert.Single(service.Replies));
        var acknowledgement = service.Replies[0];
        Assert.Equal(alert.Id, acknowledgement.NotificationId);
        Assert.Empty(acknowledgement.ChoiceIds);
        Assert.Null(acknowledgement.Text);
        Assert.Null(acknowledgement.Note);
        app.WaitForAssertion(() => Assert.Equal(
            "Dismissed. It counts once LAPTOP-JS wakes and takes it.",
            app.Find("[data-testid='notification-standing']").TextContent));
        Assert.Equal(
            "Owned by LAPTOP-JS · offline since 09:10, delivers on wake",
            app.Find("[data-testid='notification-owner']").TextContent.Trim());
        Assert.Empty(app.FindAll("[data-testid='notification-dismiss']"));
    }

    /// <summary>Scenario "The phone is offline": the acknowledgement waits in the outbox and
    /// the detail reads "Sending".</summary>
    [Fact]
    public void The_phone_is_offline_and_the_dismiss_waits_in_the_outbox_sending()
    {
        var alert = TestNotifications.Alert("Build failed on main", Now.AddMinutes(-5));
        var (host, service, _) = Phone(alert);
        using var disposing = host;
        var app = OpenCard(host);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-dismiss']")));
        service.State = InboxServiceState.Unreachable;

        app.Find("[data-testid='notification-dismiss']").Click();

        app.WaitForAssertion(() => Assert.StartsWith(
            "Sending",
            app.Find("[data-testid='notification-standing']").TextContent,
            StringComparison.Ordinal));
        var entry = Assert.Single(host.Outbox.Entries);
        Assert.Equal(ReplyOutboxKind.Token, entry.Kind);
        Assert.Empty(ReplyOutboxKind.Read(entry).ChoiceIds);
        Assert.Empty(service.Replies);
    }

    /// <summary>Scenario "The alert closed first": the owner rejects the phone's acknowledgement
    /// as closed, and the phone shows the alert Closed with the reason.</summary>
    [Fact]
    public void The_alert_closed_first_and_every_device_shows_closed()
    {
        var alert = TestNotifications.Alert("Build failed on main", Now.AddMinutes(-5));
        var (host, service, _) = Phone(alert);
        using var disposing = host;
        var app = OpenCard(host);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-dismiss']")));
        app.Find("[data-testid='notification-dismiss']").Click();
        app.WaitForAssertion(() => Assert.Single(service.Replies));

        service.Publish(TestNotifications.Closed(alert, "Run finished", Now.AddMinutes(1)), Now.AddMinutes(1), rejected:
            [new NotificationReplyRejection(service.Replies[0].Id, Guid.NewGuid(), NotificationReplyReasons.Closed, "reply.closed", "The alert was closed, so it takes no acknowledgement.", Now.AddMinutes(1))]);
        PullAgain(host);

        app.WaitForAssertion(() => Assert.Equal(
            "Closed · Run finished",
            app.Find("[data-testid='notification-standing']").TextContent));
        Assert.Equal("closed", app.Find("[data-testid='notification-card']").GetAttribute("data-standing"));
        Assert.Empty(app.FindAll("[data-testid='notification-dismiss']"));
    }

    [Fact]
    public void The_owner_taking_the_phones_dismiss_reads_acknowledged_on_this_phone()
    {
        var alert = TestNotifications.Alert("Build failed on main", Now.AddMinutes(-5));
        var (host, service, _) = Phone(alert);
        using var disposing = host;
        var app = OpenCard(host);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-dismiss']")));
        app.Find("[data-testid='notification-dismiss']").Click();
        app.WaitForAssertion(() => Assert.Single(service.Replies));

        service.Publish(TestNotifications.Acknowledged(alert, host.Credentials.Current!.DeviceId, Now.AddMinutes(1)), Now.AddMinutes(1));
        PullAgain(host);

        app.WaitForAssertion(() => Assert.Equal(
            "Acknowledged on this phone",
            app.Find("[data-testid='notification-standing']").TextContent));
        Assert.Equal("acknowledged-here", app.Find("[data-testid='notification-card']").GetAttribute("data-standing"));
    }

    [Fact]
    public void An_acknowledgement_from_elsewhere_reads_acknowledged_elsewhere()
    {
        var alert = TestNotifications.Alert("Build failed on main", Now.AddMinutes(-5));
        var (host, service, _) = Phone(alert);
        using var disposing = host;
        service.Publish(TestNotifications.Acknowledged(alert, TestNotifications.Owner, Now), Now);

        var app = OpenCard(host);

        app.WaitForAssertion(() => Assert.Equal(
            "Acknowledged elsewhere",
            app.Find("[data-testid='notification-standing']").TextContent));
        Assert.Equal("acknowledged-elsewhere", app.Find("[data-testid='notification-card']").GetAttribute("data-standing"));
        Assert.Empty(app.FindAll("[data-testid='notification-dismiss']"));
    }

    /// <summary><c>requirements.md</c> — "An alert's actions stay on its owner", scenario "A
    /// schedule alert on the phone": what an alert offers to open in Backlog never travels, so
    /// the phone's card offers Dismiss alone.</summary>
    [Fact]
    public void A_schedule_alert_with_actions_on_the_owner_offers_dismiss_alone_on_the_phone()
    {
        var alert = TestNotifications.Alert("The Schedules Manager is offline", Now.AddMinutes(-5));
        var (host, _, _) = Phone(alert);
        using var disposing = host;

        var app = OpenCard(host);

        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-dismiss']")));
        Assert.Equal(["Dismiss"], app.FindAll("[data-testid='notification-card'] button").Select(button => button.TextContent.Trim()));
    }

    [Fact]
    public void The_detail_draws_the_markdown_body_with_its_diagram()
    {
        var question = Migration();
        var (host, _, _) = Phone(question);
        using var disposing = host;

        var app = host.Open($"notifications/{question.Id}");

        app.WaitForAssertion(() => Assert.Equal("Run the migration against staging?", app.Find("[data-testid='notification-title']").TextContent));
        Assert.Contains("Three tables change.", app.Find("[data-testid='notification-body']").TextContent, StringComparison.Ordinal);
        Assert.NotNull(app.Find("[data-testid='notification-body'] [data-testid='diagram-view']"));
        Assert.NotNull(app.Find("[data-testid='notification-choice-yes']"));
    }

    /// <summary>The tab has no refresh button: coming back to the front is its refresh.</summary>
    [Fact]
    public void Coming_back_to_the_front_pulls_the_feed_again()
    {
        var (host, service, _) = Phone(Migration());
        using var disposing = host;
        var app = host.Open("notifications");
        app.WaitForAssertion(() => Assert.Equal("1 / 1", app.Find("[data-testid='notifications-pager-position']").TextContent.Trim()));
        var before = service.Pulls;

        service.Publish(TestNotifications.Question("Approve PR #1431?", Now, TestNotifications.YesNo), Now);
        PullAgain(host);

        app.WaitForAssertion(() => Assert.Equal("1 / 2", app.Find("[data-testid='notifications-pager-position']").TextContent.Trim()));
        Assert.True(service.Pulls > before);
    }

    // Dictation into the answer boxes: each plain-text box has a mic; what is heard is added
    // to that box and nothing goes until Send.

    private static AnswerSpec EveryBox() =>
        TestNotifications.Validation(new OpenAnswer("Write an answer…", 200)) with { Note = new OpenAnswer("Anything else", 4000) };

    private static string Box(IRenderedComponent<Routes> app, string testId) =>
        app.Find($"[data-testid='{testId}'] textarea").GetAttribute("value") ?? string.Empty;

    private static void StartDictating(IRenderedComponent<Routes> app, ShellHost host, string mic)
    {
        app.WaitForAssertion(() => Assert.False(app.Find($"[data-testid='{mic}']").HasAttribute("disabled")));
        app.Find($"[data-testid='{mic}']").Click();
        app.WaitForAssertion(() => Assert.True(host.Speech.IsListening));
    }

    [Fact]
    public void Dictating_an_open_answer_adds_the_words_and_sends_nothing_until_send()
    {
        var (host, service, _) = Phone(TestNotifications.Question("What should the release note say?", Now.AddMinutes(-14), TestNotifications.ReleaseNote));
        using var disposing = host;
        host.Speech.Supported = true;
        var app = OpenCard(host);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-text'] textarea")));

        Assert.Equal("Dictate your answer", app.Find("[data-testid='notification-open-dictate']").GetAttribute("aria-label"));
        app.Find("[data-testid='notification-text'] textarea").Input("Phones");
        StartDictating(app, host, "notification-open-dictate");

        app.WaitForAssertion(() =>
        {
            var mic = app.Find("[data-testid='notification-open-dictate']");
            Assert.Equal("true", mic.GetAttribute("aria-pressed"));
            Assert.Equal("Stop dictating", mic.GetAttribute("aria-label"));
            Assert.Equal("Stop dictating", mic.GetAttribute("title"));
            Assert.Equal("Listening…", app.Find("[data-testid='notification-speech-status']").TextContent);
            Assert.Equal("status", app.Find("[data-testid='notification-speech-status']").GetAttribute("role"));
        });

        host.Speech.Complete(SpeechTranscript.Heard("answer questions now"));

        app.WaitForAssertion(() =>
        {
            Assert.Equal("Phones answer questions now", Box(app, "notification-open-answer"));
            Assert.Equal("false", app.Find("[data-testid='notification-open-dictate']").GetAttribute("aria-pressed"));
            Assert.Empty(app.FindAll("[data-testid='notification-speech-status']"));
        });
        Assert.Empty(service.Replies);
        Assert.Empty(host.Outbox.Entries);

        app.Find("[data-testid='notification-send']").Click();

        app.WaitForAssertion(() => Assert.Equal("Phones answer questions now", Assert.Single(service.Replies).Text));
    }

    [Fact]
    public void Pressing_the_mic_again_asks_the_recogniser_for_its_words()
    {
        var (host, _, _) = Phone(TestNotifications.Question("What should the release note say?", Now.AddMinutes(-14), TestNotifications.ReleaseNote));
        using var disposing = host;
        host.Speech.Supported = true;
        var app = OpenCard(host);

        StartDictating(app, host, "notification-open-dictate");
        app.Find("[data-testid='notification-open-dictate']").Click();
        app.WaitForAssertion(() => Assert.Equal(1, host.Speech.StopCount));

        // The words heard up to the stop are still this box's.
        host.Speech.Complete(SpeechTranscript.Heard("ship it"));

        app.WaitForAssertion(() => Assert.Equal("ship it", Box(app, "notification-open-answer")));
    }

    [Theory]
    [InlineData("Microphone access was denied.", "Microphone access was denied.")]
    [InlineData(null, "Nothing was heard.")]
    public void A_turn_without_words_says_so_and_leaves_the_box_alone(string? error, string said)
    {
        var (host, service, _) = Phone(TestNotifications.Question("What should the release note say?", Now.AddMinutes(-14), TestNotifications.ReleaseNote));
        using var disposing = host;
        host.Speech.Supported = true;
        var app = OpenCard(host);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-text'] textarea")));
        app.Find("[data-testid='notification-text'] textarea").Input("Phones");

        StartDictating(app, host, "notification-open-dictate");
        host.Speech.Complete(error is null ? SpeechTranscript.Heard("   ") : SpeechTranscript.Failed(error));

        app.WaitForAssertion(() =>
        {
            Assert.Equal(said, app.Find("[data-testid='notification-speech-status']").TextContent);
            Assert.Equal("false", app.Find("[data-testid='notification-open-dictate']").GetAttribute("aria-pressed"));
        });
        Assert.Equal("Phones", Box(app, "notification-open-answer"));
        Assert.Empty(service.Replies);
    }

    [Fact]
    public void A_recogniser_that_throws_is_a_failed_turn_and_the_mic_goes_off()
    {
        var (host, _, _) = Phone(TestNotifications.Question("What should the release note say?", Now.AddMinutes(-14), TestNotifications.ReleaseNote));
        using var disposing = host;
        host.Speech.Supported = true;
        host.Speech.ListenFailure = new InvalidOperationException("The recogniser went away.");
        var app = OpenCard(host);
        app.WaitForAssertion(() => Assert.False(app.Find("[data-testid='notification-open-dictate']").HasAttribute("disabled")));

        app.Find("[data-testid='notification-open-dictate']").Click();

        app.WaitForAssertion(() =>
        {
            Assert.Equal("The recogniser went away.", app.Find("[data-testid='notification-speech-status']").TextContent);
            Assert.Equal("false", app.Find("[data-testid='notification-open-dictate']").GetAttribute("aria-pressed"));
        });
        Assert.Equal(string.Empty, Box(app, "notification-open-answer"));
    }

    [Fact]
    public void Without_a_recogniser_every_mic_is_disabled_and_the_boxes_still_take_typing()
    {
        var (host, service, _) = Phone(TestNotifications.Question("Approve the validation of run-58?", Now.AddMinutes(-3), EveryBox()));
        using var disposing = host;
        var app = OpenCard(host);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-choice-revise']")));
        app.Find("[data-testid='notification-choice-revise']").Click();

        foreach (var mic in new[] { "notification-choice-dictate", "notification-open-dictate", "notification-note-dictate" })
        {
            Assert.True(app.Find($"[data-testid='{mic}']").HasAttribute("disabled"), mic);
        }

        app.Find("[data-testid='notification-text'] textarea").Input("Typed instead");
        app.Find("[data-testid='notification-send']").Click();

        app.WaitForAssertion(() => Assert.Equal("Typed instead", Assert.Single(service.Replies).Text));
        Assert.False(host.Speech.IsListening);
    }

    [Fact]
    public void A_question_the_phone_may_not_answer_draws_no_mic()
    {
        var (host, _, _) = Phone(Migration(TestNotifications.ReleaseNote with { AnswerOn = AnswerOn.Owner }));
        using var disposing = host;
        host.Speech.Supported = true;

        var app = OpenCard(host);

        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-standing']")));
        Assert.Empty(app.FindAll("[data-testid$='-dictate']"));
    }

    [Fact]
    public void A_choices_words_and_the_note_take_dictation_into_their_own_box()
    {
        var (host, service, _) = Phone(TestNotifications.Question("Approve the validation of run-58?", Now.AddMinutes(-3), EveryBox()));
        using var disposing = host;
        host.Speech.Supported = true;
        var app = OpenCard(host);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-choice-revise']")));
        app.Find("[data-testid='notification-choice-revise']").Click();

        StartDictating(app, host, "notification-choice-dictate");
        host.Speech.Complete(SpeechTranscript.Heard("The toast overlaps the header"));
        app.WaitForAssertion(() => Assert.Equal("The toast overlaps the header", Box(app, "notification-choice-text")));

        StartDictating(app, host, "notification-note-dictate");
        host.Speech.Complete(SpeechTranscript.Heard("only on the phone"));
        app.WaitForAssertion(() => Assert.Equal("only on the phone", Box(app, "notification-note")));

        Assert.Equal(string.Empty, Box(app, "notification-open-answer"));
        Assert.Empty(service.Replies);

        app.Find("[data-testid='notification-choice-send']").Click();

        app.WaitForAssertion(() => Assert.Single(service.Replies));
        Assert.Equal(["revise"], service.Replies[0].ChoiceIds);
        Assert.Equal("The toast overlaps the header", service.Replies[0].Text);
        Assert.Equal("only on the phone", service.Replies[0].Note);
    }

    [Fact]
    public void Pressing_a_second_mic_stops_the_first_and_its_words_land_nowhere()
    {
        var (host, _, _) = Phone(TestNotifications.Question("Approve the validation of run-58?", Now.AddMinutes(-3), EveryBox()));
        using var disposing = host;
        host.Speech.Supported = true;
        var app = OpenCard(host);

        StartDictating(app, host, "notification-open-dictate");
        app.Find("[data-testid='notification-note-dictate']").Click();

        app.WaitForAssertion(() =>
        {
            Assert.Equal(1, host.Speech.StopCount);
            Assert.Equal("false", app.Find("[data-testid='notification-open-dictate']").GetAttribute("aria-pressed"));
            Assert.Equal("true", app.Find("[data-testid='notification-note-dictate']").GetAttribute("aria-pressed"));
            Assert.Single(app.FindAll("[data-testid='notification-speech-status']"));
        });

        host.Speech.Complete(SpeechTranscript.Heard("for the note"));

        app.WaitForAssertion(() => Assert.Equal("for the note", Box(app, "notification-note")));
        Assert.Equal(string.Empty, Box(app, "notification-open-answer"));
    }

    [Fact]
    public void Sending_stops_the_mic_and_what_it_hears_later_is_dropped()
    {
        var (host, service, _) = Phone(TestNotifications.Question("What should the release note say?", Now.AddMinutes(-14), TestNotifications.ReleaseNote));
        using var disposing = host;
        host.Speech.Supported = true;
        var app = OpenCard(host);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-text'] textarea")));
        app.Find("[data-testid='notification-text'] textarea").Input("Typed");

        StartDictating(app, host, "notification-open-dictate");
        app.Find("[data-testid='notification-send']").Click();

        app.WaitForAssertion(() => Assert.Equal("Typed", Assert.Single(service.Replies).Text));
        Assert.Equal(1, host.Speech.StopCount);

        host.Speech.Complete(SpeechTranscript.Heard("too late"));

        app.WaitForAssertion(() => Assert.Single(service.Replies));
        Assert.Empty(app.FindAll("[data-testid='notification-speech-status']"));
    }

    [Fact]
    public void Cancelling_a_choices_words_stops_its_mic()
    {
        var (host, _, _) = Phone(TestNotifications.Question("Approve the validation of run-58?", Now.AddMinutes(-3), TestNotifications.Validation()));
        using var disposing = host;
        host.Speech.Supported = true;
        var app = OpenCard(host);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-choice-revise']")));
        app.Find("[data-testid='notification-choice-revise']").Click();

        StartDictating(app, host, "notification-choice-dictate");
        app.Find("[data-testid='notification-choice-cancel']").Click();

        app.WaitForAssertion(() => Assert.Equal(1, host.Speech.StopCount));
        Assert.Empty(app.FindAll("[data-testid='notification-speech-status']"));

        // Opened again, the box is empty: the cancelled turn's words went nowhere.
        host.Speech.Complete(SpeechTranscript.Heard("too late"));
        app.Find("[data-testid='notification-choice-revise']").Click();
        app.WaitForAssertion(() => Assert.Equal(string.Empty, Box(app, "notification-choice-text")));
    }

    [Fact]
    public void Leaving_the_tab_while_listening_turns_the_mic_off()
    {
        var (host, _, _) = Phone(TestNotifications.Question("What should the release note say?", Now.AddMinutes(-14), TestNotifications.ReleaseNote));
        using var disposing = host;
        host.Speech.Supported = true;
        var app = OpenCard(host);

        StartDictating(app, host, "notification-open-dictate");
        host.Navigation.NavigateTo("notes");

        app.WaitForAssertion(() =>
        {
            Assert.Empty(app.FindAll("[data-testid='notification-answer']"));
            Assert.Equal(1, host.Speech.StopCount);
        });
    }

    [Fact]
    public void Words_past_the_boxs_limit_are_cut_to_it_and_the_line_says_so()
    {
        var (host, service, _) = Phone(TestNotifications.Question("What should the release note say?", Now.AddMinutes(-14), TestNotifications.ReleaseNote));
        using var disposing = host;
        host.Speech.Supported = true;
        var app = OpenCard(host);
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='notification-text'] textarea")));
        var typed = new string('a', 195);
        app.Find("[data-testid='notification-text'] textarea").Input(typed);

        StartDictating(app, host, "notification-open-dictate");
        host.Speech.Complete(SpeechTranscript.Heard("and more words"));

        app.WaitForAssertion(() => Assert.Equal($"{typed} and ", Box(app, "notification-open-answer")));
        Assert.Equal(200, Box(app, "notification-open-answer").Length);
        Assert.Contains("Only the first 200 characters fit", app.Find("[data-testid='notification-speech-status']").TextContent, StringComparison.Ordinal);
        Assert.Empty(service.Replies);
    }
}
