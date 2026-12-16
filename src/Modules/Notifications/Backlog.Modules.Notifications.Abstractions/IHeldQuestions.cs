using Backlog.SharedKernel;

namespace Backlog.Modules.Notifications.Abstractions;

/// <summary>
/// PORT — the questions Backlog holds for a project manager first (local ADR 0080 §3): a
/// session's waiting question that is not yet published to the person, one per question of a
/// dialog. A project manager reads them beside the published ones through <c>list_needs_you</c>
/// narrowed to its repository, and answers one through <c>answer_question</c>; once published,
/// a question is the notification centre's and no longer held. The host answers it from the
/// Sessions context's question relay; a host without one holds nothing.
/// </summary>
public interface IHeldQuestions
{
    /// <summary>Every question held now, oldest first.</summary>
    Task<IReadOnlyList<HeldQuestion>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Answers the held question <paramref name="id"/>: picks <paramref name="choiceIds"/> or
    /// writes <paramref name="text"/>, as its answer spec takes. Null when no question with that
    /// id is held now — it was published, answered or never held — so the caller answers it in
    /// the notification centre instead; an error when the answer does not fit it.
    /// </summary>
    Task<Result<HeldAnswer>?> AnswerAsync(
        Guid id,
        IReadOnlyList<string> choiceIds,
        string? text,
        string? note = null,
        CancellationToken cancellationToken = default);
}

/// <summary>One question Backlog holds for a project manager, shaped as the notification it
/// becomes once the hold ends.</summary>
/// <param name="Id">The id <c>answer_question</c> takes.</param>
/// <param name="SessionId">The Claude session that asked, which names its repository.</param>
/// <param name="Title">Its one-line title.</param>
/// <param name="Summary">Its summary: the question.</param>
/// <param name="BodyMarkdown">Its Markdown body: its options and the full question.</param>
/// <param name="AskedAt">When the session asked it.</param>
/// <param name="HeldUntil">When it is published to the person if still unanswered.</param>
/// <param name="Answer">How it may be answered.</param>
/// <param name="Source">The source it is published under.</param>
/// <param name="Subject">What it is about: the session.</param>
/// <param name="Origin">Where it came from, in words a person reads, or null.</param>
public sealed record HeldQuestion(
    Guid Id,
    string SessionId,
    string Title,
    string Summary,
    string BodyMarkdown,
    DateTimeOffset AskedAt,
    DateTimeOffset HeldUntil,
    AnswerSpec Answer,
    NotificationSource Source,
    NotificationSubject? Subject,
    NotificationOrigin? Origin);

/// <summary>The answer a held question took.</summary>
/// <param name="Id">The question's id.</param>
/// <param name="ChoiceIds">The choice ids picked.</param>
/// <param name="Text">The text given, or null.</param>
/// <param name="Note">The note given, or null.</param>
/// <param name="AnsweredAt">When it was taken.</param>
public sealed record HeldAnswer(
    Guid Id,
    IReadOnlyList<string> ChoiceIds,
    string? Text,
    string? Note,
    DateTimeOffset AnsweredAt);
