using System.Security.Claims;
using System.Text.Json.Serialization;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Notifications.Contracts;
using Backlog.SharedKernel.Mcp;
using JSdotNet.Results;


namespace Backlog.Modules.Notifications.Mcp;

/// <summary>The questions waiting on the person, for the herdr mods' grant alone (<c>herdr:mods</c>,
/// local ADR 0093 §11): <c>list_needs_you</c> reads every open question, and
/// <c>answer_question</c> answers one through <see cref="AnswerNotification"/>.
/// Not the <c>notify:ask</c> tools: no delegated, tokenless or shared-token caller holds the scope.</summary>
internal static class NeedsYouTools
{
    internal const string ListNeedsYou = global::Backlog.Modules.Notifications.ListNeedsYou.Tool.Name;
    internal const string AnswerQuestion = global::Backlog.Modules.Notifications.AnswerQuestion.Tool.Name;

    /// <summary>Whether <paramref name="caller"/> is a project manager's grant: one bound to a
    /// repository (local ADR 0094 §16).</summary>
    internal static bool IsProjectManager(ClaimsPrincipal? caller) =>
        McpGrantClaims.BoundRepositoryOf(caller) is not null;

    /// <summary>Why a project manager's answer to a question Backlog does not hold for it is refused.</summary>
    internal static Error NotHeld() =>
        Error.Conflict(
            "relay.hold_ended",
            "This question is not held for the project manager: its hold has ended, or it was never held, and it has gone to the person, whose answer it waits on; pass it on to the person rather than answer it.");

}

/// <summary>What <c>list_needs_you</c> answers.</summary>
/// <param name="Questions">The open questions, newest first.</param>
public sealed record NeedsYouListPayload(IReadOnlyList<NeedsYouPayload> Questions);

/// <summary>One open question as <c>list_needs_you</c> answers it.</summary>
/// <param name="Id">The id <c>answer_question</c> takes.</param>
/// <param name="Title">Its one-line title.</param>
/// <param name="Summary">Its summary.</param>
/// <param name="BodyMarkdown">Its Markdown body, or empty; sent whatever <c>IsPrivate</c> says.</param>
/// <param name="Severity">Info, warning or critical, in lower case.</param>
/// <param name="Origin">Where it came from, in words a person reads, or null.</param>
/// <param name="SourceContext">The context that asked it.</param>
/// <param name="Subject">What it is about, or null.</param>
/// <param name="CreatedAt">When it was asked.</param>
/// <param name="Answer">How it may be answered, or null for a question without an answer spec.</param>
/// <param name="Held">Whether it is held for the project manager (local ADR 0094 §17).</param>
/// <param name="HeldUntil">When a held question is published to the person if still unanswered.</param>
/// <param name="Repository">The repository it belongs to, as <c>owner/name</c>, as the host places
/// it through <see cref="IQuestionRepositoryReader"/>; left out when the host knows none, composed
/// no reader, or could not read it — never guessed from the question's text.</param>
public sealed record NeedsYouPayload(
    Guid Id,
    string Title,
    string Summary,
    string BodyMarkdown,
    string Severity,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] NeedsYouOriginPayload? Origin,
    string SourceContext,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] NeedsYouSubjectPayload? Subject,
    DateTimeOffset CreatedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] NeedsYouAnswerSpecPayload? Answer,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Held = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? HeldUntil = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Repository = null)
{
    /// <summary>A question Backlog holds for a project manager, as the notification it becomes:
    /// a Claude session's question about itself, marked held until it is published.</summary>
    internal static NeedsYouPayload From(HeldQuestion question) =>
        new(
            question.Id,
            question.Title,
            question.Summary,
            question.BodyMarkdown,
            "info",
            question.Origin is { } origin ? new NeedsYouOriginPayload(origin.System, origin.Place) : null,
            question.Source.Context,
            question.Subject is { } subject ? new NeedsYouSubjectPayload(subject.Context, subject.Type, subject.Id) : null,
            question.AskedAt,
            NeedsYouAnswerSpecPayload.From(question.Answer),
            Held: true,
            HeldUntil: question.HeldUntil);

    internal static NeedsYouPayload From(NotificationView view) =>
        new(
            view.Id,
            view.Title,
            view.Summary,
            view.BodyMarkdown,
            view.Severity.ToString().ToLowerInvariant(),
            view.Origin is { } origin ? new NeedsYouOriginPayload(origin.System, origin.Place) : null,
            view.Source.Context,
            view.Subject is { } subject ? new NeedsYouSubjectPayload(subject.Context, subject.Type, subject.Id) : null,
            view.CreatedAt,
            view.AnswerSpec is { } spec ? NeedsYouAnswerSpecPayload.From(spec) : null);
}

/// <summary>Where a question came from, as the phone's card shows it.</summary>
/// <param name="System">The system that asked — "Claude Code", "Backlog".</param>
/// <param name="Place">Where in it — a repository, a session — or null.</param>
public sealed record NeedsYouOriginPayload(
    string System,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Place);

/// <summary>What a question is about.</summary>
/// <param name="Context">The context that owns the subject.</param>
/// <param name="Type">The subject's type in that context.</param>
/// <param name="Id">The subject's id.</param>
public sealed record NeedsYouSubjectPayload(string Context, string Type, string Id);

/// <summary>How a question may be answered.</summary>
/// <param name="Choices">Its set answers.</param>
/// <param name="AllowMultiple">Whether several may be picked.</param>
/// <param name="TakesText">Whether it takes an open answer in text.</param>
/// <param name="TakesNote">Whether it takes a note beside the answer.</param>
public sealed record NeedsYouAnswerSpecPayload(
    IReadOnlyList<NeedsYouChoicePayload> Choices,
    bool AllowMultiple,
    bool TakesText,
    bool TakesNote)
{
    internal static NeedsYouAnswerSpecPayload From(AnswerSpec spec) =>
        new(
            [.. spec.Choices.Select(choice => new NeedsYouChoicePayload(choice.Id, choice.Label, choice.TakesText))],
            spec.AllowMultiple,
            spec.Open is not null,
            spec.Note is not null);
}

/// <summary>One set answer a question offers.</summary>
/// <param name="Id">The id <c>answer_question</c> takes in <c>choiceIds</c>.</param>
/// <param name="Label">What the person reads on it.</param>
/// <param name="TakesText">Whether picking it also needs text.</param>
public sealed record NeedsYouChoicePayload(string Id, string Label, bool TakesText);

/// <summary>What <c>answer_question</c> answers: the answer the centre accepted.</summary>
/// <param name="Id">The question's id.</param>
/// <param name="Choices">The choice ids picked.</param>
/// <param name="Text">The text given, or null.</param>
/// <param name="Note">The note given, or null.</param>
/// <param name="AnsweredAt">When the answer was accepted.</param>
public sealed record NeedsYouAnswerPayload(
    Guid Id,
    IReadOnlyList<string> Choices,
    string? Text,
    string? Note,
    DateTimeOffset AnsweredAt);
