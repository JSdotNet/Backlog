using System.ComponentModel;
using System.Security.Claims;
using System.Text.Json.Serialization;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Notifications.Abstractions;
using Backlog.SharedKernel.Mcp;
using JSdotNet.Domain.Results;

using ModelContextProtocol.Protocol;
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
/// <param name="repositories">Which repository a question belongs to: named on each question
/// <c>list_needs_you</c> answers, and what a list narrowed to one repository keeps (local ADR 0080
/// §2); null where the host composed none, and then no question names one and a narrowed list holds
/// nothing rather than every repository's questions.</param>
/// <param name="held">The questions Backlog holds for a project manager first (local ADR 0080 §3):
/// a list narrowed to one repository holds its sessions' held questions too, and
/// <c>answer_question</c> answers a held one before the centre is asked. Null where the host
/// holds none.</param>
[McpServerToolType]
public sealed class NeedsYouTools(INotificationCentre? centre = null, IQuestionRepositoryReader? repositories = null, IHeldQuestions? held = null)
{
    internal const string ListNeedsYou = "list_needs_you";
    internal const string AnswerQuestion = "answer_question";

    [McpServerTool(Name = ListNeedsYou, Title = "List the questions waiting on the person", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description(
        "Every open question waiting on the person in the Backlog app, newest first: its id, title, summary, "
        + "its Markdown body (the evidence the asker gave), severity, where it came from, the context that asked it, what it is about, when it was asked, the repository it belongs to (owner/name, left out when none is known), and how it may be answered - its choices "
        + "with their ids and labels, whether several may be picked, and whether it takes text or a note. "
        + "Answer one with answer_question. Optionally only the questions of one repository's sessions: under a "
        + "project manager's grant that list also holds, marked held with heldUntil, the questions Backlog holds for "
        + "it before the person sees them. Read-only.")]
    public Task<NeedsYouListPayload> ListNeedsYouAsync(
        [Description("Optional. The repository in owner/name form, e.g. JSdotNet/Backlog: only the questions its sessions asked. "
            + "Omit it for every open question. A project manager's grant must name its own.")]
        string? repository = null,
        CancellationToken cancellationToken = default,
        RequestContext<CallToolRequestParams>? request = null) =>
        ListForAsync(repository, request?.User, cancellationToken);

    /// <summary><c>list_needs_you</c> as <paramref name="caller"/> asks it: the held questions
    /// only for a project manager's grant (local ADR 0080 §3), whose repository the host already
    /// holds the call to.</summary>
    internal async Task<NeedsYouListPayload> ListForAsync(string? repository, ClaimsPrincipal? caller, CancellationToken cancellationToken)
    {
        var listed = await Centre().ListAsync(cancellationToken).ConfigureAwait(false);
        var open = listed.Where(view => view.IsOpenQuestion).OrderByDescending(view => view.CreatedAt).ToList();

        // Each question says which repository it belongs to, so a caller can group them; one the
        // host cannot place, or whose read fails, carries none.
        var placed = new List<NeedsYouPayload>(open.Count);

        foreach (var view in open)
        {
            var belongs = await ReadAsync(() => repositories!.RepositoryOfAsync(view, cancellationToken)).ConfigureAwait(false);

            placed.Add(NeedsYouPayload.From(view) with { Repository = belongs });
        }

        if (!string.IsNullOrWhiteSpace(repository))
        {
            var kept = placed.Where(question => string.Equals(question.Repository, repository.Trim(), StringComparison.OrdinalIgnoreCase));

            // The questions Backlog still holds from the person go to the project manager first
            // (local ADR 0080 §3): listed beside the published ones, oldest held first.
            var holding = IsProjectManager(caller)
                ? await HeldOfAsync(repository.Trim(), cancellationToken).ConfigureAwait(false)
                : [];

            return new NeedsYouListPayload([.. holding, .. kept]);
        }

        return new NeedsYouListPayload(placed);
    }

    /// <summary>A repository read through the host's reader: null where the host composed none,
    /// named none, or the read failed — one question that cannot be placed never fails the list.</summary>
    private async Task<string?> ReadAsync(Func<Task<string?>> read)
    {
        if (repositories is null) return null;

        try
        {
            var belongs = await read().ConfigureAwait(false);

            return string.IsNullOrWhiteSpace(belongs) ? null : belongs.Trim();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    [McpServerTool(Name = AnswerQuestion, Title = "Answer a question waiting on the person", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
    [Description(
        "Answers an open question from list_needs_you on the person's behalf, from this desktop, as the app's own "
        + "notification centre would: pick choiceIds, write text, or both where the question takes both, with an "
        + "optional note where it takes one. Refused with the centre's own error code when the question is already "
        + "settled, the choices do not fit it, or the text is missing or too long. Under a project manager's grant "
        + "it answers only a question Backlog holds for it; any other — its hold ended, or it was never held — has "
        + "gone to the person and is refused (relay.hold_ended): pass it on to the person instead.")]
    public Task<NeedsYouAnswerPayload> AnswerQuestionAsync(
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
        CancellationToken cancellationToken = default,
        RequestContext<CallToolRequestParams>? request = null,
        [Description("A project manager's only: the line of the entry, plan or chapter that settled the answer, kept in its digest beside it and never sent to the session. Optional.")]
        string? settledBy = null) =>
        AnswerForAsync(notificationId, choiceIds, text, note, request?.User, cancellationToken);

    /// <summary><c>answer_question</c> as <paramref name="caller"/> gives it: a project manager's
    /// grant answers only a question Backlog holds for it, and is refused with
    /// <c>relay.hold_ended</c> for any other — one whose hold ended, or that was never held, has
    /// gone to the person (local ADR 0080 §3); every other caller answers through the centre alone,
    /// as before.</summary>
    internal async Task<NeedsYouAnswerPayload> AnswerForAsync(
        Guid notificationId,
        string[]? choiceIds,
        string? text,
        string? note,
        ClaimsPrincipal? caller,
        CancellationToken cancellationToken)
    {
        if (IsProjectManager(caller))
        {
            // A question Backlog still holds for a project manager is answered there, before it is
            // ever published (local ADR 0080 §3).
            if (held is not null
                && await held.AnswerAsync(notificationId, choiceIds ?? [], text, note, cancellationToken).ConfigureAwait(false) is { } heldAnswer)
            {
                var taken = heldAnswer.ValueOrThrow();

                return new NeedsYouAnswerPayload(taken.Id, taken.ChoiceIds, taken.Text, taken.Note, taken.AnsweredAt);
            }

            // Everything else waits on the person, and the first answer wins.
            throw McpFailure.From(NotHeld());
        }

        var answered = await Centre()
            .AnswerAsync(notificationId, choiceIds ?? [], text, note, cancellationToken)
            .ConfigureAwait(false);

        var answer = answered.Published().ValueOrThrow();

        return new NeedsYouAnswerPayload(answer.NotificationId, answer.ChoiceIds, answer.Text, answer.Note, answer.AnsweredAt);
    }

    /// <summary>The held questions of <paramref name="repository"/>'s sessions; none where the
    /// host holds none or cannot place a session.</summary>
    private async Task<IReadOnlyList<NeedsYouPayload>> HeldOfAsync(string repository, CancellationToken cancellationToken)
    {
        if (held is null || repositories is null) return [];

        var kept = new List<NeedsYouPayload>();

        foreach (var question in await held.ListAsync(cancellationToken).ConfigureAwait(false))
        {
            var belongs = await ReadAsync(() => repositories.RepositoryOfSessionAsync(question.SessionId, cancellationToken)).ConfigureAwait(false);

            if (string.Equals(belongs, repository, StringComparison.OrdinalIgnoreCase)) kept.Add(NeedsYouPayload.From(question) with { Repository = belongs });
        }

        return kept;
    }

    /// <summary>Whether <paramref name="caller"/> is a project manager's grant: one bound to a
    /// repository (local ADR 0080 §2).</summary>
    internal static bool IsProjectManager(ClaimsPrincipal? caller) =>
        McpGrantClaims.BoundRepositoryOf(caller) is not null;

    /// <summary>Why a project manager's answer to a question Backlog does not hold for it is refused.</summary>
    internal static Error NotHeld() =>
        Error.Conflict(
            "relay.hold_ended",
            "This question is not held for the project manager: its hold has ended, or it was never held, and it has gone to the person, whose answer it waits on; pass it on to the person rather than answer it.");

    private INotificationCentre Centre() => centre ?? throw McpFailure.From(NotificationsErrors.NotAvailable());
}

/// <summary>What <c>list_needs_you</c> answers.</summary>
/// <param name="Questions">The open questions, newest first.</param>
public sealed record NeedsYouListPayload(IReadOnlyList<NeedsYouPayload> Questions);

/// <summary>One open question as <c>list_needs_you</c> answers it.</summary>
/// <param name="Id">The id <c>answer_question</c> takes.</param>
/// <param name="Title">Its one-line title.</param>
/// <param name="Summary">Its summary.</param>
/// <param name="BodyMarkdown">Its Markdown body: the evidence the asker gave, or empty. Sent whatever
/// <c>IsPrivate</c> says, as the summary already is: both callers act for the owner on this desktop.</param>
/// <param name="Severity">Info, warning or critical, in lower case.</param>
/// <param name="Origin">Where it came from, in words a person reads, or null.</param>
/// <param name="SourceContext">The context that asked it.</param>
/// <param name="Subject">What it is about, or null.</param>
/// <param name="CreatedAt">When it was asked.</param>
/// <param name="Answer">How it may be answered, or null for a question without an answer spec.</param>
/// <param name="Held">Whether Backlog holds it for the repository's project manager, published to
/// nobody yet (local ADR 0080 §3).</param>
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
