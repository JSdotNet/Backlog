using Backlog.Mobile.UI.Components.Notifications;
using Backlog.Mobile.UI.Notifications;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>
/// The phone draws the earlier stages of a run's approval question as steps a person opens
/// (<c>.devbook/domain/notifications/requirements.md#requirement-a-run-at-personal-validation-asks-to-be-approved</c>).
/// </summary>
public sealed class NotificationStagesCardTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    private readonly BunitContext _context = new();

    public NotificationStagesCardTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
        _context.Services.AddSingleton<ISpeechTranscriber>(new ScriptedSpeechTranscriber { Supported = true });
        _context.Services.AddSingleton<INotificationAttachmentSource>(
            new NotificationAttachmentSource((_, _, _) => Task.FromResult<byte[]?>(null)));
    }

    public void Dispose() => _context.Dispose();

    /// <summary>The card parses its body on every render, so a feed pull must not close a report
    /// the person is reading.</summary>
    [Fact]
    public void The_stages_are_steps_and_an_opened_report_stays_open_when_the_card_renders_again()
    {
        var question = TestNotifications.Question(
            "Raise notifications · Approve or revise",
            Now.AddMinutes(-5),
            body: "## Stages\n\n```run-stages\nReview · done: No findings.\nBuild & Test · blocked: 2 tests fail.\n```\n\n## Handoff");
        var card = _context.Render<PhoneNotificationCard>(parameters => parameters.Add(p => p.Notification, Seen(Now)));

        Assert.Equal(["false", "true"], Expanded());

        card.FindAll("[data-testid='notification-body'] [data-testid='flow-step-toggle']")[0].Click();
        card.Render(parameters => parameters.Add(p => p.Notification, Seen(Now.AddMinutes(1))));

        Assert.Equal(["true", "true"], Expanded());

        PhoneNotification Seen(DateTimeOffset at) =>
            new(question, "WORKSTATION-01", OwnerPresence.Online, at, NotificationStanding.Answerable, null, null);

        IEnumerable<string?> Expanded() =>
            card.FindAll("[data-testid='notification-body'] [data-testid='flow-step-toggle']").Select(step => step.GetAttribute("aria-expanded"));
    }
}
