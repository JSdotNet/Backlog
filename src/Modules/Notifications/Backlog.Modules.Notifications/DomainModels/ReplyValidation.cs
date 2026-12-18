using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Notifications.DomainModels.Rules;

namespace Backlog.Modules.Notifications.DomainModels;

/// <summary>
/// Whether a reply fits the question's <see cref="AnswerSpec"/>: choices, text and note within
/// what the spec offers. A reply that does not fit is refused with its reason, coded by
/// <see cref="ReplyRules.FitsTheAnswerSpec"/> or <see cref="ReplyRules.ChoiceThatTakesTextComesWithText"/>
/// and published as <c>reply.invalid</c>.
/// </summary>
/// <remarks>
/// Invariant: .devbook/domain/notifications/domain.invariants.md#invariant-a-reply-fits-the-answer-spec
/// Invariant: .devbook/domain/notifications/domain.invariants.md#invariant-a-choice-that-takes-text-comes-with-text
/// </remarks>
internal static class ReplyValidation
{
    public static Result Validate(AnswerSpec spec, IReadOnlyList<string>? choiceIds, string? text, string? note = null)
    {
        ArgumentNullException.ThrowIfNull(spec);

        if (!string.IsNullOrWhiteSpace(note))
        {
            if (spec.Note is null) return Invalid("This question takes no note.");
            if (note.Trim().Length > spec.Note.MaxLength)
                return Invalid($"The note is too long: at most {spec.Note.MaxLength} characters.");
        }

        var ids = choiceIds ?? [];
        var words = string.IsNullOrWhiteSpace(text) ? null : text;
        var choices = spec.Choices ?? [];

        if (ids.Count == 0)
        {
            if (words is not null)
            {
                if (spec.Open is null) return Invalid("This question takes no open answer.");

                return TooLong(words, spec.Open.MaxLength) ?? Result.Success();
            }

            var min = spec.AllowMultiple ? spec.MinChoices ?? 1 : 1;
            return min == 0 ? Result.Success() : Invalid("The reply holds no answer.");
        }

        var picked = new List<AnswerChoice>(ids.Count);
        foreach (var id in ids)
        {
            var choice = choices.FirstOrDefault(choice => string.Equals(choice.Id, id, StringComparison.Ordinal));
            if (choice is null) return Invalid("The reply picks a choice the question does not offer.");
            picked.Add(choice);
        }

        if (ids.Distinct(StringComparer.Ordinal).Count() != ids.Count)
            return Invalid("The reply picks the same choice twice.");

        var takesText = picked.Find(choice => choice.TakesText);

        if (takesText is not null)
        {
            if (!ReplyRules.ChoiceThatTakesTextComesWithText.Check(words))
                return Result.Failure(NotificationsErrors.ReplyInvalid($"“{takesText.Label}” takes your words with it.", ReplyRules.ChoiceThatTakesTextComesWithText.Id));

            if (words is not null && TooLong(words, spec.Open?.MaxLength ?? OpenAnswer.DefaultMaxLength) is { } tooLong) return tooLong;
        }
        else if (words is not null)
        {
            return Invalid("A reply picks a choice or gives an open answer, not both.");
        }

        if (!spec.AllowMultiple)
        {
            return ids.Count == 1 ? Result.Success() : Invalid("The question takes exactly one choice.");
        }

        var least = spec.MinChoices ?? 1;
        var most = spec.MaxChoices ?? choices.Count;

        return ids.Count < least || ids.Count > most
            ? Invalid($"The question takes {least} to {most} choices.")
            : Result.Success();
    }

    private static Result? TooLong(string words, int maxLength) =>
        words.Length > maxLength ? Invalid($"The answer is too long: at most {maxLength} characters.") : default(Result?);

    private static Result Invalid(string reason) => Result.Failure(NotificationsErrors.ReplyInvalid(reason, ReplyRules.FitsTheAnswerSpec.Id));
}
