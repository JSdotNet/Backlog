using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Contracts.Rules;
using Backlog.Modules.Notifications.Extensions;
using JSdotNet.Domain.Testing;
using JSdotNet.Validation;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Notifications.UnitTests.Rules;

/// <summary>
/// The boundary proof for each <c>[Rule&lt;T&gt;]</c> on a published draft (local ADRs 0079 and 0085 §12):
/// the command is validated by <see cref="CommandValidator"/> over the services <c>AddNotificationsModule()</c>
/// registers, the step the handler pipeline runs before the handler. With the rule knocked out the
/// command passes, so the test fails.
/// </summary>
public sealed class NotificationCommandRuleProofs
{
    private static NotificationDraft Alert() => new(
        new NotificationSource("sessions", "run-58"),
        Subject: null,
        NotificationKind.Alert,
        NotificationSeverity.Info,
        "Run finished",
        "The run is done.",
        string.Empty);

    private static async Task IsRefusedAsync(string rule, string message, params object[] commands)
    {
        await using var services = new ServiceCollection().AddNotificationsModule().BuildServiceProvider();

        foreach (var command in commands)
        {
            var result = await CommandValidator.ValidateAsync(command, services, TestContext.Current.CancellationToken);

            var refused = Assert.IsType<Failure>(result.Value);
            Assert.Equal([(rule, message)], refused.Errors.Select(error => (error.Code, error.Message)));
        }
    }

    [ProofFact(NotificationRuleIds.KindAndSeverityAreKnown, Adapter = typeof(DraftKindAndSeverityAreKnown))]
    public Task A_severity_nobody_knows_is_refused() =>
        IsRefusedAsync(
            NotificationRuleIds.KindAndSeverityAreKnown,
            "A notification's severity is info, warning or critical.",
            new PublishNotification.Command(Alert() with { Severity = (NotificationSeverity)42 }));

    [ProofFact(NotificationRuleIds.ContentStaysWithinBounds, Adapter = typeof(DraftContentStaysWithinBounds))]
    public Task A_title_past_its_bound_is_refused() =>
        IsRefusedAsync(
            NotificationRuleIds.ContentStaysWithinBounds,
            "The title holds at most 80 characters.",
            new PublishNotification.Command(Alert() with { Title = new string('t', NotificationDraftRules.MaxTitleLength + 1) }));

    [ProofFact(NotificationRuleIds.QuestionHasAnswerSpecAndSubject, Adapter = typeof(DraftQuestionHasAnswerSpecAndSubject))]
    public Task A_question_without_an_answer_spec_is_refused() =>
        IsRefusedAsync(
            NotificationRuleIds.QuestionHasAnswerSpecAndSubject,
            "A question needs an answer spec and a subject.",
            new PublishNotification.Command(Alert() with { Kind = NotificationKind.Question }));

    [ProofFact(NotificationRuleIds.OriginStaysWithinBounds, Adapter = typeof(DraftOriginStaysWithinBounds))]
    public Task An_origin_over_two_lines_is_refused() =>
        IsRefusedAsync(
            NotificationRuleIds.OriginStaysWithinBounds,
            "The origin's place is one line.",
            new PublishNotification.Command(Alert() with { Origin = new NotificationOrigin("Backlog", "Pairing\nsecond line") }));

    [ProofFact(NotificationRuleIds.OnlyAnAlertCarriesActions, Adapter = typeof(DraftOnlyAnAlertCarriesActions))]
    public Task An_action_that_opens_no_window_is_refused() =>
        IsRefusedAsync(
            NotificationRuleIds.OnlyAnAlertCarriesActions,
            "An action's link is a backlog://window/ link.",
            new PublishNotification.Command(Alert() with { Actions = [new NotificationAction("Open run", "https://example.com")] }));

    [ProofFact(NotificationRuleIds.AtMostSixScreenshots, Adapter = typeof(DraftNamesAtMostSixScreenshots))]
    public Task A_seventh_screenshot_is_refused() =>
        IsRefusedAsync(
            NotificationRuleIds.AtMostSixScreenshots,
            "A notification opens with at most 6 screenshots.",
            new PublishNotification.Command(Alert() with { Images = [.. Enumerable.Range(1, 7).Select(n => new NotificationImage($"shot-{n}.png", "image/png", 10, $"C:/shots/{n}.png"))] }));
}
