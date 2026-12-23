using System.Reflection;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Contracts.Rules;
using Backlog.Modules.Notifications.Domain.Rules;

namespace Backlog.Modules.Notifications.UnitTests;

/// <summary>
/// The one mapping from a refusal a rule made to the code the edges publish (local ADR 0079 §3):
/// every rule id, and each refusal a rule makes, answers with the code it always published, its
/// message and type unchanged.
/// </summary>
public sealed class NotificationsPublishedCodesTests
{
    private const string Ack = NotificationRuleIds.AcknowledgementSettlesOnlyAnOpenAlert;
    private const string Move = NotificationRuleIds.StateMovesOnceFromOpen;

    public static TheoryData<Error, string, string> Refusals => new()
    {
        { NotificationsErrors.NotOwner(), NotificationRuleIds.OnlyTheOwnerChangesIt, "notification.not_owner" },
        { NotificationsErrors.QuestionIncomplete(), NotificationRuleIds.QuestionHasAnswerSpecAndSubject, "notification.question_incomplete" },
        { NotificationsErrors.AlertWithAnswerSpec(), NotificationRuleIds.QuestionHasAnswerSpecAndSubject, "notification.alert_with_answer_spec" },
        { NotificationsErrors.UnknownKind(), NotificationRuleIds.KindAndSeverityAreKnown, "notification.unknown_kind" },
        { NotificationsErrors.UnknownSeverity(), NotificationRuleIds.KindAndSeverityAreKnown, "notification.unknown_severity" },
        { NotificationsErrors.AlreadySettled(NotificationState.Closed, Move), Move, "notification.already_settled" },
        { NotificationsErrors.AlreadySettled(NotificationState.Acknowledged, Ack), Ack, "notification.already_settled" },
        { NotificationsErrors.WrongKind(NotificationKind.Alert, Move), Move, "notification.wrong_kind" },
        { NotificationsErrors.WrongKind(NotificationKind.Question, Ack), Ack, "notification.wrong_kind" },
        { NotificationsErrors.AlreadyAnswered(), NotificationRuleIds.QuestionHasAtMostOneAnswer, "notification.already_answered" },
        { NotificationsErrors.ContentTooLong("title", 80, "characters", NotificationRuleIds.ContentStaysWithinBounds), NotificationRuleIds.ContentStaysWithinBounds, "notification.content_too_long" },
        { NotificationsErrors.ContentTooLong("origin's place", 120, "characters", NotificationRuleIds.OriginStaysWithinBounds), NotificationRuleIds.OriginStaysWithinBounds, "notification.content_too_long" },
        { NotificationsErrors.OriginInvalid("The origin's place is one line."), NotificationRuleIds.OriginStaysWithinBounds, "notification.origin_invalid" },
        { NotificationsErrors.ContentTooLong("action's label", 40, "characters", NotificationRuleIds.OnlyAnAlertCarriesActions), NotificationRuleIds.OnlyAnAlertCarriesActions, "notification.content_too_long" },
        { NotificationsErrors.ActionInvalid("An alert offers at most 3 actions."), NotificationRuleIds.OnlyAnAlertCarriesActions, "notification.action_invalid" },
        { NotificationsErrors.ImageInvalid("A screenshot weighs at most 5 MB.", NotificationRuleIds.AtMostSixScreenshots), NotificationRuleIds.AtMostSixScreenshots, "notification.image_invalid" },
        { NotificationsErrors.ReplyInvalid("The reply holds no answer.", NotificationRuleIds.FitsTheAnswerSpec), NotificationRuleIds.FitsTheAnswerSpec, "reply.invalid" },
        { NotificationsErrors.ReplyInvalid("“Revise” takes your words with it.", NotificationRuleIds.ChoiceThatTakesTextComesWithText), NotificationRuleIds.ChoiceThatTakesTextComesWithText, "reply.invalid" },
        { NotificationsErrors.ReplyClosed(), NotificationRuleIds.ClosedQuestionTakesNoReply, "reply.closed" },
        { NotificationsErrors.ReplyOwnerOnly(), NotificationRuleIds.OwnerOnlyQuestionTakesOwnersReply, "reply.owner_only" },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void A_refusal_a_rule_makes_carries_the_rule_id_and_publishes_its_code(Error refusal, string rule, string published)
    {
        Assert.Equal(rule, refusal.Code);

        var crossed = NotificationsPublishedCodes.Published(refusal);

        Assert.Equal(published, crossed.Code);
        Assert.Equal((refusal.Message, refusal.Type), (crossed.Message, crossed.Type));
    }

    [Fact]
    public void Every_rule_the_notification_declares_is_mapped()
    {
        var declared = Ids(typeof(NotificationDraftRules)).Concat(Ids(typeof(NotificationRules))).Concat(Ids(typeof(ReplyRules))).ToList();

        Assert.Equal(14, declared.Count);
        Assert.All(declared, id =>
        {
            var published = NotificationsPublishedCodes.For(id, string.Empty);
            Assert.NotEqual(id, published);
            Assert.DoesNotContain(published, Ids(typeof(NotificationRuleIds)));
        });
    }

    [Theory]
    [InlineData("notification.title_required")]
    [InlineData("notification.not_found")]
    [InlineData("reply.wrong_instance")]
    [InlineData("reply.foreign_owner")]
    [InlineData("reply.unpaired_device")]
    [InlineData("notifications.viewer_only")]
    [InlineData("notification.image_invalid")]
    [InlineData("reply.invalid")]
    public void A_code_no_rule_makes_is_published_as_it_is(string code)
    {
        Assert.Equal(code, NotificationsPublishedCodes.For(Error.Validation(code, "Whatever it says.")));
    }

    [Fact]
    public void A_result_crosses_with_its_value_or_its_published_refusal()
    {
        Assert.Equal(7, Assert.IsType<Ok<int>>(Result.Success(7).Published().Value).Value);
        Assert.IsType<Ok>(Result.Success().Published().Value);

        var refused = Assert.IsType<Failure>(Result.Failure<int>(NotificationsErrors.ReplyClosed()).Published().Value).Error;
        Assert.Equal("reply.closed", refused.Code);
        Assert.Equal("reply.closed", Assert.IsType<Failure>(Result.Failure(NotificationsErrors.ReplyClosed()).Published().Value).Error.Code);
    }

    private static IEnumerable<string> Ids(Type rules) =>
        rules.GetFields(BindingFlags.Public | BindingFlags.Static) switch
        {
            var fields when rules == typeof(NotificationRuleIds) => fields.Select(field => (string)field.GetRawConstantValue()!),
            var fields => fields.Where(field => !field.IsLiteral).Select(field => field.GetValue(null)!.ToString()!),
        };
}
