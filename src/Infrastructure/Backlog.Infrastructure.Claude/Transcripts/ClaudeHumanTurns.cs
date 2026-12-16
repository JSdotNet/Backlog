using System.Text.Json;

namespace Backlog.Infrastructure.Claude.Transcripts;

/// <summary>
/// Which conversation turns of a Claude transcript are
/// human turns
/// (<c>.devbook/domain/sessions/domain.md#human-turn</c>), folded a turn at a time. The one classification both <see cref="ClaudeTranscriptEvents"/> (the
/// instants) and <see cref="ClaudeTranscriptFactsParser"/> (the count) read, so the two
/// cannot disagree.
/// <para>
/// A user turn whose <c>origin.kind</c> is <c>human</c> is one, unless it is a scheduled
/// task's opening prompt, which the desktop app also marks <c>human</c>. So is the tool
/// result answering an earlier <c>AskUserQuestion</c> call, unless the tool refused it
/// before it reached the person (<c>&lt;tool_use_error&gt;</c>). Not
/// <c>promptSource</c>: the desktop app writes <c>sdk</c> on the person's own prompts.
/// </para>
/// <para>
/// The state is the ids of the questions asked so far, carried across reads because an
/// answer can arrive in lines appended after the read that saw the question.
/// </para>
/// </summary>
public sealed class ClaudeHumanTurns
{
    private readonly HashSet<string> _questions;

    public ClaudeHumanTurns() => _questions = new HashSet<string>(StringComparer.Ordinal);

    private ClaudeHumanTurns(ClaudeHumanTurns other) =>
        _questions = new HashSet<string>(other._questions, StringComparer.Ordinal);

    /// <summary>A copy to fold further turns into, leaving this one as it is.</summary>
    public ClaudeHumanTurns Clone() => new(this);

    /// <summary>
    /// Folds one conversation turn, the line's root object and its root <c>type</c>, and
    /// answers whether it is a human turn. An assistant turn is never one; its
    /// <c>AskUserQuestion</c> calls are remembered for the answer that follows.
    /// </summary>
    public bool Observe(JsonElement root, string? type)
    {
        if (type is "assistant")
        {
            Remember(root);

            return false;
        }

        return type is "user" && (IsByThePerson(root) || Answers(root));
    }

    private static bool IsByThePerson(JsonElement root) =>
        root.TryGetProperty("origin", out var origin)
        && origin.ValueKind is JsonValueKind.Object
        && origin.TryGetProperty("kind", out var kind)
        && kind.ValueKind is JsonValueKind.String
        && kind.GetString() is "human"
        && !IsScheduled(root);

    /// <summary>Whether a prompt is a scheduled task's: its text opens with the tag the
    /// scheduler wraps it in. The tag is read to decide and never kept.</summary>
    private static bool IsScheduled(JsonElement root)
    {
        if (!root.TryGetProperty("message", out var message)
            || message.ValueKind is not JsonValueKind.Object
            || !message.TryGetProperty("content", out var content))
        {
            return false;
        }

        var text = content.ValueKind is JsonValueKind.String
            ? content.GetString()
            : ContentOf(root)
                .Where(block => block.TryGetProperty("text", out var value) && value.ValueKind is JsonValueKind.String)
                .Select(block => block.GetProperty("text").GetString())
                .FirstOrDefault();

        return text is not null && text.AsSpan().TrimStart().StartsWith("<scheduled-task", StringComparison.Ordinal);
    }

    private void Remember(JsonElement root)
    {
        foreach (var block in ContentOf(root))
        {
            if (block.TryGetProperty("type", out var type)
                && type.ValueKind is JsonValueKind.String
                && type.GetString() is "tool_use"
                && block.TryGetProperty("name", out var name)
                && name.ValueKind is JsonValueKind.String
                && name.GetString() is "AskUserQuestion"
                && block.TryGetProperty("id", out var id)
                && id.ValueKind is JsonValueKind.String
                && id.GetString() is { Length: > 0 } call)
            {
                _questions.Add(call);
            }
        }
    }

    private bool Answers(JsonElement root)
    {
        if (_questions.Count == 0) return false;

        foreach (var block in ContentOf(root))
        {
            if (block.TryGetProperty("type", out var type)
                && type.ValueKind is JsonValueKind.String
                && type.GetString() is "tool_result"
                && block.TryGetProperty("tool_use_id", out var id)
                && id.ValueKind is JsonValueKind.String
                && id.GetString() is { } call
                && _questions.Contains(call)
                && !RefusedByTheTool(block))
            {
                return true;
            }
        }

        return false;
    }

    private static bool RefusedByTheTool(JsonElement result) =>
        result.TryGetProperty("content", out var content)
        && content.ValueKind is JsonValueKind.String
        && content.GetString() is { } text
        && text.StartsWith("<tool_use_error>", StringComparison.Ordinal);

    private static IEnumerable<JsonElement> ContentOf(JsonElement root)
    {
        if (!root.TryGetProperty("message", out var message)
            || message.ValueKind is not JsonValueKind.Object
            || !message.TryGetProperty("content", out var content)
            || content.ValueKind is not JsonValueKind.Array)
        {
            yield break;
        }

        foreach (var block in content.EnumerateArray())
        {
            if (block.ValueKind is JsonValueKind.Object) yield return block;
        }
    }
}
