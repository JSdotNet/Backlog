using System.ComponentModel;
using System.Text.Json.Serialization;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Notifications.Abstractions;
using Backlog.SharedKernel.Results;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Notifications.Adapters.Mcp;

/// <summary>
/// The questions waiting on the person, and the answer to one, for the herdr mods' grant alone
/// (<c>herdr:mods</c>, local ADR 0058 §4): <c>list_needs_you</c> reads every open question the
/// notification centre holds, whoever asked it, and <c>answer_question</c> answers one the way
/// the app's own centre does — from this desktop's device, through
/// <see cref="INotificationCentre.AnswerAsync"/>, the one path every reply takes.
/// <para>
/// <b>Not the <c>notify:ask</c> tools.</b> <see cref="NotificationTools"/> reads and withdraws
/// only what its caller published; these answer the person's questions, so they sit under a
/// scope no delegated, tokenless or shared-token caller ever holds.
/// </para>
/// <para>
/// <b>An instance per call</b>, like every tool group: it holds nothing between calls.
/// </para>
/// </summary>
/// <param name="centre">The owner instance's notification centre, or null where the host composed
/// none — a viewer, or a host without notifications; both tools then refuse as not available.</param>
[McpServerToolType]
public sealed class NeedsYouTools(INotificationCentre? centre = null)
{
    internal const string ListNeedsYou = "list_needs_you";
    internal const string AnswerQuestion = "answer_question";

    [McpServerTool(Name = ListNeedsYou, Title = "List the questions waiting on the person", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description(
        "Every open question waiting on the person in the Backlog app, newest first: its id, title, summary, the "
        + "context that asked it, what it is about, when it was asked, and how it may be answered - its choices "
        + "with their ids and labels, whether several may be picked, and whether it takes text or a note. "
        + "Answer one with answer_question. Read-only.")]
    public async Task<NeedsYouListPayload> ListNeedsYouAsync(CancellationToken cancellationToken = default)
    {
        var listed = await Centre().ListAsync(cancellationToken).ConfigureAwait(false);

        return new NeedsYouListPayload([.. listed
            .Where(view => view.IsOpenQuestion)
            .OrderByDescending(view => view.CreatedAt)
            .Select(NeedsYouPayload.From)]);
    }

    [McpServerTool(Name = AnswerQuestion, Title = "Answer a question waiting on the person", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
    [Description(
        "Answers an open question from list_needs_you on the person's behalf, from this desktop, as the app's own "
        + "notification centre would: pick choiceIds, write text, or both where the question takes both, with an "
        + "optional note where it takes one. Refused with the centre's own error code when the question is already "
        + "settled, the choices do not fit it, or the text is missing or too long.")]
    public async Task<NeedsYouAnswerPayload> AnswerQuestionAsync(
        [Description("The question's id, as list_needs_you gave it.")]
        Guid notificationId,
        [Description("The ids of the choices picked, as list_needs_you gave them. Optional for a question answered in text alone.")]
        string[]? choiceIds = null,
        [Description("The open answer's text, or the text a picked choice takes. Optional.")]
        string? text = null,
        [Description("A note beside the answer, where the question takes one. Optional.")]
        string? note = null,
        [Description("Your session id, so this write joins your change set. Optional.")]
        string? sessionId = null,
        CancellationToken cancellationToken = default)
    {
        var answered = await Centre()
            .AnswerAsync(notificationId, choiceIds ?? [], text, note, cancellationToken)
            .ConfigureAwait(false);

        var answer = answered.ValueOrThrow();

        return new NeedsYouAnswerPayload(answer.NotificationId, answer.ChoiceIds, answer.Text, answer.Note, answer.AnsweredAt);
    }

    private INotificationCentre Centre() => centre ?? throw McpFailure.From(NotificationsErrors.NotAvailable());
}

/// <summary>What <c>list_needs_you</c> answers.</summary>
/// <param name="Questions">The open questions, newest first.</param>
public sealed record NeedsYouListPayload(IReadOnlyList<NeedsYouPayload> Questions);

/// <summary>One open question as <c>list_needs_you</c> answers it.</summary>
/// <param name="Id">The id <c>answer_question</c> takes.</param>
/// <param name="Title">Its one-line title.</param>
/// <param name="Summary">Its summary.</param>
/// <param name="SourceContext">The context that asked it.</param>
/// <param name="Subject">What it is about, or null.</param>
/// <param name="CreatedAt">When it was asked.</param>
/// <param name="Answer">How it may be answered, or null for a question without an answer spec.</param>
public sealed record NeedsYouPayload(
    Guid Id,
    string Title,
    string Summary,
    string SourceContext,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] NeedsYouSubjectPayload? Subject,
    DateTimeOffset CreatedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] NeedsYouAnswerSpecPayload? Answer)
{
    internal static NeedsYouPayload From(NotificationView view) =>
        new(
            view.Id,
            view.Title,
            view.Summary,
            view.Source.Context,
            view.Subject is { } subject ? new NeedsYouSubjectPayload(subject.Context, subject.Type, subject.Id) : null,
            view.CreatedAt,
            view.AnswerSpec is { } spec ? NeedsYouAnswerSpecPayload.From(spec) : null);
}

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
