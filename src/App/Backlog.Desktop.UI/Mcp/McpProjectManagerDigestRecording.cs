using System.Text.Json;
using System.Text.Json.Nodes;

using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Sessions.Abstractions;

using ModelContextProtocol.Protocol;

namespace Backlog.Desktop.UI.Mcp;

/// <summary>
/// Records in the project managers' digest (local ADR 0094 §16 step 10, §17) what a project
/// manager's grant did through a call that carries it: each question it answered through
/// <c>answer_question</c>, with the <c>settledBy</c> line it gave, and each gate it decided,
/// delegated, through <c>decide_gate</c>. The rest of its tick — steers, verdicts, gates passed to
/// the person, follow-ups — it records itself through <c>record_digest</c>. Read before the call — the question's title
/// and choices are gone once it is answered — and written only once the call succeeded. A digest
/// that cannot be read or written never fails the call it records.
/// </summary>
public static class McpProjectManagerDigestRecording
{
    /// <summary>What the digest records for a call of <paramref name="toolName"/> with
    /// <paramref name="arguments"/> by the project manager of <paramref name="repository"/>, read
    /// now; null for a call it records nothing of.</summary>
    public static async Task<ProjectManagerDigestEntry?> PrepareAsync(
        string repository,
        string? toolName,
        IDictionary<string, JsonElement>? arguments,
        IHeldQuestions? held,
        NotificationScreen? centre,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repository);

        switch (toolName)
        {
            case "decide_gate":
            {
                var gate = Text(arguments, "gate") ?? "a gate";
                var run = Text(arguments, "runId") ?? "a run";
                var decision = Text(arguments, "decision") ?? "decided";

                return new ProjectManagerDigestEntry(
                    Guid.NewGuid(), repository, ProjectManagerDigestKind.GateDecision, now,
                    $"{gate} of run {run}", $"{decision}, under your queue approval", Text(arguments, "note"));
            }

            case "answer_question":
            {
                if (!Guid.TryParse(Text(arguments, "notificationId"), out var id)) return null;

                var (title, choices) = await QuestionAsync(id, held, centre, cancellationToken).ConfigureAwait(false);
                var picked = Strings(arguments, "choiceIds")
                    .Select(choice => choices.TryGetValue(choice, out var label) ? label : choice)
                    .ToList();
                var written = Text(arguments, "text");
                var answer = string.Join(" · ", picked.Concat(written is null ? [] : [written]));

                // The line that settled it, when the call names one, else the note sent with it.
                return new ProjectManagerDigestEntry(
                    Guid.NewGuid(), repository, ProjectManagerDigestKind.Answer, now,
                    title ?? $"question {id:D}", answer.Length == 0 ? "answered" : answer,
                    Text(arguments, "settledBy") ?? Text(arguments, "note"));
            }

            default:
                return null;
        }
    }

    /// <summary>
    /// What the digest keeps of <paramref name="entry"/> once its call answered
    /// <paramref name="result"/>: nothing for an error; for a gate decision, only one the call
    /// recorded as the project manager's (<c>delegated.to: project-manager</c>), with the decision it
    /// recorded — <c>decide_gate</c> answers a gate already decided with that earlier answer, the
    /// person's or the session's, which the project manager never took.
    /// </summary>
    public static ProjectManagerDigestEntry? Confirmed(ProjectManagerDigestEntry entry, CallToolResult result)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(result);

        if (result.IsError == true) return null;
        if (entry.Kind != ProjectManagerDigestKind.GateDecision) return entry;

        foreach (var block in result.Content.OfType<TextContentBlock>())
        {
            JsonObject? answer;

            try
            {
                answer = JsonNode.Parse(block.Text) as JsonObject;
            }
            catch (JsonException)
            {
                continue;
            }

            if (answer?["delegated"]?["to"]?.GetValue<string>() is not "project-manager") continue;

            return answer["decision"]?.GetValue<string>() is { Length: > 0 } decision
                ? entry with { Decision = $"{decision}, under your queue approval" }
                : entry;
        }

        return null;
    }

    /// <summary>Appends <paramref name="entry"/>; a digest that cannot be written is let go.</summary>
    public static async Task RecordAsync(IProjectManagerDigest? digest, ProjectManagerDigestEntry entry, CancellationToken cancellationToken = default)
    {
        if (digest is null) return;

        try
        {
            await digest.AppendAsync(entry, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The answer or decision stands; only its line in the digest is missing.
        }
    }

    /// <summary>The question's title and its choices' labels by id, held or published; nothing
    /// for one neither holds.</summary>
    private static async Task<(string? Title, IReadOnlyDictionary<string, string> Choices)> QuestionAsync(
        Guid id,
        IHeldQuestions? held,
        NotificationScreen? centre,
        CancellationToken cancellationToken)
    {
        try
        {
            if (held is not null
                && (await held.ListAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(question => question.Id == id) is { } waiting)
            {
                return (waiting.Summary, Labels(waiting.Answer));
            }

            if (centre is not null
                && (await centre.List.Handle(new ListNotifications.Query(), cancellationToken).ConfigureAwait(false)).FirstOrDefault(view => view.Id == id) is { } published)
            {
                return (published.Summary, Labels(published.AnswerSpec));
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Recorded by its id instead.
        }

        return (null, new Dictionary<string, string>());
    }

    private static Dictionary<string, string> Labels(AnswerSpec? spec) =>
        spec?.Choices.ToDictionary(choice => choice.Id, choice => choice.Label, StringComparer.Ordinal) ?? [];

    private static string? Text(IDictionary<string, JsonElement>? arguments, string name) =>
        arguments is not null && arguments.TryGetValue(name, out var value) && value.ValueKind == JsonValueKind.String
        && value.GetString() is { } text && !string.IsNullOrWhiteSpace(text)
            ? text.Trim()
            : null;

    private static IEnumerable<string> Strings(IDictionary<string, JsonElement>? arguments, string name) =>
        arguments is not null && arguments.TryGetValue(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()!)
            : [];
}
