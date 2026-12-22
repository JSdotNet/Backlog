using System.Text.Json;
using System.Text.Json.Serialization;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Protocol;

namespace Backlog.Modules.Notifications.Mcp;

/// <summary>The tools a session tells or asks the person through (local ADR 0039): <c>notify</c>,
/// <c>ask</c>, <c>get_answer</c> and <c>close</c>, under the <c>mcp</c> source with a fresh key per
/// call, each seeing only what this server published. A relay <c>ask</c> goes through
/// <see cref="IQuestionRelay"/> (local ADR 0094 §8 and §9); images are checked by
/// <see cref="AgentImages"/> first (local ADR 0039 §8).</summary>
/// <remarks><c>ask</c> never blocks: a question has no deadline, so the session polls instead. This class
/// holds the constants and helpers the tools' use cases share: <see cref="NotifyPerson"/>,
/// <see cref="AskPerson"/>, <see cref="GetAgentAnswer"/> and <see cref="CloseForAgent"/>.</remarks>
internal static class NotificationTools
{
    internal const string Notify = global::Backlog.Modules.Notifications.NotifyPerson.Tool.Name;
    internal const string Ask = global::Backlog.Modules.Notifications.AskPerson.Tool.Name;
    internal const string GetAnswer = global::Backlog.Modules.Notifications.GetAgentAnswer.Tool.Name;
    internal const string Close = global::Backlog.Modules.Notifications.CloseForAgent.Tool.Name;

    /// <summary>The source context every notification published here names.</summary>
    internal const string SourceContext = "mcp";

    /// <summary>The subject type of a question no session was named for: the question itself.</summary>
    internal const string AskSubjectType = "ask";

    /// <summary>The Sessions context and the subject type a calling session is named by.</summary>
    internal const string SessionsContext = "sessions";

    internal const string SessionSubjectType = "session";

    /// <summary>The <c>get_answer</c> status tokens.</summary>
    internal const string Pending = "pending";
    internal const string Answered = "answered";
    internal const string Acknowledged = "acknowledged";
    internal const string Closed = "closed";

    /// <summary>The <c>get_answer</c> status of a waiting question nobody has answered yet.</summary>
    internal const string Open = "open";

    /// <summary>The <c>ask</c> kind of a question dialog, asked with its tool use id.</summary>
    internal const string DialogKind = "dialog";

    /// <summary>The <c>ask</c> kind of one question written in prose at the end of a turn.</summary>
    internal const string ProseKind = "prose";

    /// <summary>The <c>ask</c> routes: the question stays in the session for now, or was
    /// published at once.</summary>
    internal const string SessionRoute = "session";

    internal const string BacklogRoute = "backlog";

    /// <summary>The longest one <c>get_answer</c> holds, under Claude Code's two-minute
    /// background and five-minute idle limits for an MCP call (local ADR 0094 §8).</summary>
    internal const int MaxWaitSeconds = 55;

    /// <summary>The argument <c>notify</c> and <c>ask</c> take image paths in, which needs
    /// <c>runs:write</c> as well (<see cref="McpToolCatalog.ArgumentScopeOf"/>).</summary>
    internal const string ImagesArgument = "images";

    internal const string ImagesHelp =
        "images attaches files by full path: at most 6 png, jpeg or webp of at most 5 MB each, inside a registered clone "
        + "or one of its worktrees. It needs the scope runs:write as well, and one refused image refuses the whole call.";

    internal const string ImagesParameterHelp =
        "Full paths of images to show with it, in order: at most 6 png, jpeg or webp of at most 5 MB each, inside a "
        + "registered clone or one of its worktrees, through no link. Needs the scope runs:write. Optional.";

    /// <summary>The severity tokens a call names, as the wire carries them.</summary>
    internal static readonly IReadOnlyDictionary<string, NotificationSeverity> Severities =
        new Dictionary<string, NotificationSeverity>(StringComparer.OrdinalIgnoreCase)
        {
            ["info"] = NotificationSeverity.Info,
            ["warning"] = NotificationSeverity.Warning,
            ["critical"] = NotificationSeverity.Critical,
        };

    internal static string ToWire(NotificationState state) => state switch
    {
        NotificationState.Open => Pending,
        NotificationState.Answered => Answered,
        NotificationState.Acknowledged => Acknowledged,
        NotificationState.Closed => Closed,
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "A notification is open, acknowledged, answered or closed."),
    };

    /// <summary>The notification, when this server published it and — when it was published about a
    /// session — the caller names that session; otherwise the failure a missing one gets.</summary>
    internal static async Task<NotificationStatus> OwnStatusAsync(
        IQueryHandler<GetNotificationStatus.Query, Result<NotificationStatus>> statuses,
        Guid id,
        string? sessionId,
        CancellationToken cancellationToken)
    {
        var status = (await statuses.Handle(new GetNotificationStatus.Query(id), cancellationToken).ConfigureAwait(false)).ValueOrThrow();

        var published = string.Equals(status.Source.Context, SourceContext, StringComparison.Ordinal);
        var aboutASession = status.Subject is { Context: SessionsContext, Type: SessionSubjectType };
        var callers = !aboutASession || status.Subject == SessionSubject(sessionId);

        return published && callers ? status : throw McpFailure.From(NotificationsErrors.NotFound(id));
    }

    /// <summary>
    /// Where a <c>notify</c> or <c>ask</c> came from: the calling MCP client's title, else its
    /// name, via <paramref name="via"/>. Unnamed, a call naming a Claude session reads as Claude
    /// Code and any other as <see cref="UnnamedClient"/>.
    /// </summary>
    /// <remarks>The endpoint is stateless: only the 2026-07-28 protocol revision names the client per request.</remarks>
    internal static NotificationOrigin? Origin(Implementation? client, string? sessionId = null, string via = NotificationOrigins.McpAsk)
    {
        var system = ClientName(client)
            ?? (string.IsNullOrWhiteSpace(sessionId) ? UnnamedClient : NotificationOrigins.ClaudeCode);

        return NotificationOrigin.Fit(system, via: via);
    }

    /// <summary>
    /// Where a question about who made a change came from (<c>propose_restore</c>): the
    /// <paramref name="caller"/> the request's principal names — a grant as <c>name (id)</c> —
    /// else the client as it names itself, else <see cref="UnnamedClient"/>. Never
    /// <see cref="Origin"/>'s guess that a session id means Claude Code: the person decides
    /// on this question by who it names.
    /// </summary>
    internal static NotificationOrigin? CallerOrigin(string? caller, Implementation? client, string via = NotificationOrigins.McpAsk) =>
        NotificationOrigin.Fit(
            string.IsNullOrWhiteSpace(caller) ? ClientName(client) ?? UnnamedClient : caller.Trim(),
            via: via);

    /// <summary>The client as it names itself — its title, else its name, a known one in
    /// words — or null when it sent neither.</summary>
    private static string? ClientName(Implementation? client)
    {
        var title = client?.Title;
        var name = string.IsNullOrWhiteSpace(title) ? client?.Name : title;

        return string.IsNullOrWhiteSpace(name)
            ? null
            : KnownClients.TryGetValue(name.Trim(), out var known) ? known : name;
    }

    /// <summary>The system an MCP client that sent no name is shown as.</summary>
    internal const string UnnamedClient = "MCP client";

    /// <summary>Client names that read better in words, matched case-insensitively.</summary>
    private static readonly IReadOnlyDictionary<string, string> KnownClients =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["claude-code"] = NotificationOrigins.ClaudeCode,
            ["claude-ai"] = "Claude",
        };

    /// <summary>The <c>get_answer</c> status of a waiting question.</summary>
    internal static string ToWire(WaitingQuestionState state) => state switch
    {
        WaitingQuestionState.InSession or WaitingQuestionState.Notified => Open,
        WaitingQuestionState.Answered => Answered,
        WaitingQuestionState.Closed => Closed,
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "A waiting question is open, answered or closed."),
    };

    /// <summary>
    /// The answers of an answered waiting question as Claude's question dialog takes them: keyed
    /// by question text, the picked labels comma-joined, or the open text.
    /// </summary>
    internal static IReadOnlyDictionary<string, string> DialogAnswers(WaitingQuestion question)
    {
        var answers = new Dictionary<string, string>(StringComparer.Ordinal);

        for (var i = 0; i < question.Questions.Count; i++)
        {
            if (question.Answers.ElementAtOrDefault(i) is { } given) answers[question.Questions[i].Question] = given.Display;
        }

        return answers;
    }

    /// <summary>
    /// The picked labels of each answered multi-select of an answered waiting question, keyed by
    /// question text, each as an array, so a label holding a comma reaches a caller of
    /// <c>get_answer</c> intact. Null when no multi-select was answered with labels — the comma-joined
    /// <see cref="DialogAnswers"/> then says all there is.
    /// </summary>
    internal static IReadOnlyDictionary<string, IReadOnlyList<string>>? DialogSelections(WaitingQuestion question)
    {
        Dictionary<string, IReadOnlyList<string>>? selections = null;

        for (var i = 0; i < question.Questions.Count; i++)
        {
            if (question.Questions[i].MultiSelect && question.Answers.ElementAtOrDefault(i) is { Choices.Count: > 0 } given)
            {
                selections ??= new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
                selections[question.Questions[i].Question] = [.. given.Choices];
            }
        }

        return selections;
    }

    /// <summary>
    /// One answer given in the session, as <c>close</c> receives it — a string, or an array of
    /// picked labels — read against its question. Null for an empty answer, or a value that is
    /// neither.
    /// <para>
    /// An array is the picked labels when every item names one of the question's — refused as
    /// <c>relay.answers_invalid</c> when there are several and the question is a single choice;
    /// a single item that does not is read as a string, and several are the person's own text joined.
    /// </para>
    /// </summary>
    internal static RelayAnswer? ReadAnswer(RelayQuestion question, JsonElement answer)
    {
        switch (answer.ValueKind)
        {
            case JsonValueKind.String:
                return answer.GetString() is { } text && !string.IsNullOrWhiteSpace(text) ? ReadAnswer(question, text) : null;

            case JsonValueKind.Array:
                var items = answer.EnumerateArray()
                    .Where(item => item.ValueKind == JsonValueKind.String)
                    .Select(item => item.GetString()!.Trim())
                    .Where(item => item.Length > 0)
                    .ToList();

                if (items.Count == 0) return null;
                if (items.Count == 1) return ReadAnswer(question, items[0]);

                var labels = Labels(question);

                if (!items.All(item => labels.Contains(item, StringComparer.Ordinal))) return RelayAnswer.Open(string.Join(", ", items));

                // Several labels answer a multi-select only; a single choice given them is an
                // invalid answer, refused like any other rather than recorded as picked.
                if (!question.MultiSelect)
                {
                    throw McpFailure.From(Error.Validation(
                        "relay.answers_invalid", $"'{question.Question}' is a single choice and takes one label, not {items.Count}."));
                }

                return new RelayAnswer(items);

            default:
                return null;
        }
    }

    /// <summary>
    /// One answer given in the session as text, read against its question: the option label when
    /// the whole text names one; for a multi-select, the labels when the text is the question's
    /// own labels joined with commas — matched against those labels, longest first, so a label
    /// holding a comma is one label, never two; otherwise the open text.
    /// </summary>
    internal static RelayAnswer ReadAnswer(RelayQuestion question, string answer)
    {
        var text = answer.Trim();
        var labels = Labels(question);

        if (labels.Contains(text, StringComparer.Ordinal)) return new RelayAnswer([text]);

        return question.MultiSelect && Segment(text, 0, [.. labels.OrderByDescending(label => label.Length)]) is { Count: > 0 } picked
            ? new RelayAnswer(picked)
            : RelayAnswer.Open(text);
    }

    private static List<string> Labels(RelayQuestion question) =>
        [.. question.Choices.Select(option => option.Label.Trim()).Where(label => label.Length > 0)];

    /// <summary>The labels <paramref name="text"/> is joined from, from <paramref name="at"/> on,
    /// each followed by the end or a comma and spaces; null when it is not such a join. Tries the
    /// longest label first and backs off, so "A, B" beside "A" and "B, C" still reads "A, B, C".</summary>
    private static List<string>? Segment(string text, int at, IReadOnlyList<string> labels)
    {
        foreach (var label in labels)
        {
            if (at + label.Length > text.Length || string.CompareOrdinal(text, at, label, 0, label.Length) != 0) continue;

            var next = at + label.Length;
            if (next == text.Length) return [label];
            if (text[next] != ',') continue;

            next++;
            while (next < text.Length && char.IsWhiteSpace(text[next])) next++;

            if (next < text.Length && Segment(text, next, labels) is { } rest)
            {
                rest.Insert(0, label);
                return rest;
            }
        }

        return null;
    }

    /// <summary>The <c>waitSeconds</c> a <c>get_answer</c> holds for: none when omitted, refused
    /// below one second, and capped at <see cref="MaxWaitSeconds"/>.</summary>
    internal static TimeSpan ReadWait(int? waitSeconds) => waitSeconds switch
    {
        null => TimeSpan.Zero,
        < 1 => throw McpFailure.From(Error.Validation(
            "relay.wait_invalid", $"waitSeconds is 1 to {MaxWaitSeconds} seconds.")),
        _ => TimeSpan.FromSeconds(Math.Min(waitSeconds.Value, MaxWaitSeconds)),
    };

    internal static async Task<NotificationPublishedPayload> RelayAskAsync(
        IQuestionRelay? relay,
        string? sessionId,
        string? toolUseId,
        AskQuestion[]? questions,
        string? kind,
        CancellationToken cancellationToken)
    {
        if (relay is null) throw McpFailure.From(NotificationsErrors.NotAvailable());

        if (string.IsNullOrWhiteSpace(sessionId))
            throw McpFailure.From(Error.Validation("relay.session_required", "A session's question needs its sessionId."));

        var dialog = !string.IsNullOrWhiteSpace(toolUseId);

        switch ((kind ?? (dialog ? DialogKind : ProseKind)).Trim().ToLowerInvariant())
        {
            case DialogKind when !dialog:
                throw McpFailure.From(Error.Validation("relay.tool_use_required", "A dialog question needs its toolUseId."));
            case ProseKind when dialog:
                throw McpFailure.From(Error.Validation("relay.kind_invalid", "A prose question has no toolUseId."));
            case DialogKind or ProseKind:
                break;
            default:
                throw McpFailure.From(Error.Validation("relay.kind_invalid", $"'{kind}' is not a kind. Use dialog or prose."));
        }

        var asked = (questions ?? []).Select(question => question?.ToRelay()!).ToList();

        var result = await relay.AskAsync(sessionId.Trim(), dialog ? toolUseId!.Trim() : null, asked, cancellationToken).ConfigureAwait(false);
        var waiting = Succeeded(result);

        return new NotificationPublishedPayload(
            waiting.Id,
            waiting.Route == WaitingQuestionRoute.Backlog ? BacklogRoute : SessionRoute);
    }

    internal static async Task<NotificationAnswerPayload> RelayCloseAsync(
        IQuestionRelay relay,
        WaitingQuestion waiting,
        string? reason,
        Dictionary<string, JsonElement>? answers,
        CancellationToken cancellationToken)
    {
        if (WaitingQuestions.ParseReason(reason) is not { } because)
        {
            throw McpFailure.From(Error.Validation(
                "relay.reason_invalid",
                $"'{reason}' is not a reason a waiting question closes with. Use answered-in-session, timed-out or session-ended."));
        }

        IReadOnlyList<RelayAnswer>? given = null;

        if (because == WaitingQuestionCloseReason.AnsweredInSession)
        {
            var read = new List<RelayAnswer>(waiting.Questions.Count);

            foreach (var question in waiting.Questions)
            {
                if (answers is not null && answers.TryGetValue(question.Question, out var answer) && ReadAnswer(question, answer) is { } answered)
                    read.Add(answered);
            }

            given = read;
        }

        var result = await relay.CloseAsync(waiting.Id, because, given, cancellationToken).ConfigureAwait(false);

        return NotificationAnswerPayload.From(Succeeded(result));
    }

    /// <summary>The waiting question with <paramref name="id"/>, when a relay is composed and holds
    /// one; null for a notification id. One the caller did not ask, naming its own session, is
    /// not found.</summary>
    internal static async Task<WaitingQuestion?> OwnWaitingQuestionAsync(IQuestionRelay? relay, Guid id, string? sessionId, CancellationToken cancellationToken)
    {
        if (relay is null || await relay.FindAsync(id, cancellationToken).ConfigureAwait(false) is not { } waiting) return null;

        return string.Equals(waiting.SessionId, sessionId?.Trim(), StringComparison.Ordinal)
            ? waiting
            : throw McpFailure.From(NotificationsErrors.NotFound(id));
    }

    private static WaitingQuestion Succeeded(QuestionRelayResult result) =>
        result is { Succeeded: true, Question: { } question }
            ? question
            : throw McpFailure.From(Relayed(result));

    /// <summary>The relay's refusal as the tool publishes it: a notification the relay published
    /// or closed may have been refused by one of its rules, whose id is answered under the code
    /// the tool has always answered with.</summary>
    private static Error Relayed(QuestionRelayResult result)
    {
        var message = result.Message ?? "The question relay refused the call.";
        return Error.Validation(result.Code is { } code ? NotificationsPublishedCodes.For(code, message) : "relay.failed", message);
    }

    internal static ModelContextProtocol.McpException InvalidChoices(string reason) =>
        McpFailure.From(NotificationsErrors.InvalidAnswerSpec(reason));

    internal static string NewKey() => Guid.NewGuid().ToString("D");

    internal static NotificationSubject? SessionSubject(string? sessionId) =>
        string.IsNullOrWhiteSpace(sessionId) ? null : new NotificationSubject(SessionsContext, SessionSubjectType, sessionId.Trim());

    internal static NotificationSeverity ReadSeverity(string? severity)
    {
        if (string.IsNullOrWhiteSpace(severity)) return NotificationSeverity.Info;
        if (Severities.TryGetValue(severity.Trim(), out var read)) return read;

        throw McpFailure.From(Error.Validation(
            "notification.unknown_severity",
            $"'{severity}' is not a severity. Use info, warning or critical."));
    }
}

/// <summary>What <c>notify</c> and <c>ask</c> answer: the id <c>get_answer</c> and <c>close</c> take.</summary>
/// <param name="Id">The notification's id, or for a session's relayed question the waiting question's id.</param>
/// <param name="Route">For a relayed question: <c>session</c> when it stays in the session for now,
/// <c>backlog</c> when it was published at once. Absent otherwise.</param>
public sealed record NotificationPublishedPayload(
    Guid Id,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Route = null);

/// <summary>One question of a question dialog, in the shape <c>AskUserQuestion</c> takes it.</summary>
/// <param name="Question">The question.</param>
/// <param name="Header">The dialog's short header, or null.</param>
/// <param name="Options">The options, 2 to 4; none for an open question.</param>
/// <param name="MultiSelect">Whether several options may be picked.</param>
public sealed record AskQuestion(string Question, string? Header = null, AskOption[]? Options = null, bool MultiSelect = false)
{
    internal RelayQuestion ToRelay() =>
        new(Question ?? string.Empty, Header, [.. (Options ?? []).Select(option => new RelayOption(option?.Label ?? string.Empty, option?.Description))], MultiSelect);
}

/// <summary>One option of a dialog question.</summary>
/// <param name="Label">What the person picks.</param>
/// <param name="Description">What picking it means, or null.</param>
public sealed record AskOption(string Label, string? Description = null);

/// <summary>Where a notification stands, as <c>get_answer</c> and <c>close</c> answer it.</summary>
/// <param name="Id">The notification's id.</param>
/// <param name="Status">pending, answered, acknowledged or closed.</param>
/// <param name="Choices">The chosen choice ids — the labels <c>ask</c> was given — when answered; otherwise empty.</param>
/// <param name="Text">The open answer's text, or null.</param>
/// <param name="AnsweredAt">When the answer was accepted, or null.</param>
/// <param name="Reason">Why it was closed, or null; a waiting question's is answered-in-session, timed-out or session-ended.</param>
/// <param name="Answers">A waiting question's answers by question text, several labels comma-joined; else absent.</param>
/// <param name="Selections">A waiting question's multi-select labels as arrays by question text, commas kept; else absent.</param>
/// <param name="Note">The note the person wrote beside the answer, or null.</param>
public sealed record NotificationAnswerPayload(
    Guid Id,
    string Status,
    IReadOnlyList<string> Choices,
    string? Text,
    DateTimeOffset? AnsweredAt,
    string? Reason,
    string? Note = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, string>? Answers = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, IReadOnlyList<string>>? Selections = null)
{
    internal static NotificationAnswerPayload From(WaitingQuestion question) =>
        new(
            question.Id,
            NotificationTools.ToWire(question.State),
            [],
            null,
            question.State == WaitingQuestionState.Answered ? question.EndedAt : null,
            question.CloseReason is { } reason ? WaitingQuestions.Spelling(reason) : null,
            Answers: question.State == WaitingQuestionState.Answered ? NotificationTools.DialogAnswers(question) : null,
            Selections: question.State == WaitingQuestionState.Answered ? NotificationTools.DialogSelections(question) : null);

    internal static NotificationAnswerPayload From(NotificationStatus status) =>
        new(
            status.Id,
            NotificationTools.ToWire(status.State),
            status.Answer?.ChoiceIds ?? [],
            status.Answer?.Text,
            status.Answer?.AnsweredAt,
            status.State == NotificationState.Closed ? status.CloseReason : null,
            status.Answer?.Note);
}
