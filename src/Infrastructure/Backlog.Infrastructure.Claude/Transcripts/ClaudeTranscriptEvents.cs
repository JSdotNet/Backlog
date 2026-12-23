using System.Text.Json;

namespace Backlog.Infrastructure.Claude.Transcripts;

/// <summary>
/// One Claude transcript, reduced to the instants it records and which of them a
/// person caused.
/// </summary>
/// <remarks>
/// Folded a line at a time and the lines never held: a week of transcripts runs to
/// hundreds of MB. Only the events and the asked question ids are kept, for a resumed read.
/// </remarks>
public sealed class ClaudeTranscriptEvents
{
    private readonly List<ClaudeTranscriptEvent> _events;

    /// <summary>Which turns the person made, folded with the questions asked so far — the
    /// classification the transcript facts count with too.</summary>
    private readonly ClaudeHumanTurns _human;

    public ClaudeTranscriptEvents()
    {
        _events = [];
        _human = new ClaudeHumanTurns();
    }

    private ClaudeTranscriptEvents(ClaudeTranscriptEvents other)
    {
        _events = [.. other._events];
        _human = other._human.Clone();
    }

    public IReadOnlyList<ClaudeTranscriptEvent> Events => _events;

    public ClaudeTranscriptEvents Clone() => new ClaudeTranscriptEvents(this);

    public void Observe(string line)
    {
        // Four rules, all four measured against this machine's own 120,419 lines.
        // Every one of them is a rule somebody will otherwise "simplify" back into a
        // bug, and rule 1 already was one once.
        //
        // 1. ONLY A CONVERSATION TURN IS AN EVENT — `user`, `assistant`,
        //    `attachment`, and nothing else. This is the rule that looks like an
        //    arbitrary narrowing and is not, so here is what it costs to drop:
        //    admitting every timestamped line instead takes the waiting figure over a
        //    week from 105.8 hours to ZERO, and inflates agent-active from 90.5 to
        //    100.8. Not skewed — annihilated.
        //
        //    The mechanism is that the other timestamped types are bookkeeping that
        //    lands *between* turns: queue-operation (6,856 lines in a week), pr-link,
        //    frame-link, file-history-delta, system. A wait is a gap of more than
        //    IdleAfter that a prompt ended, so a single queue-operation sitting
        //    inside that gap splits it into two short ones, no gap is left to end in
        //    a prompt, and the silence it was measuring is booked as work instead.
        //    Every wait on this machine died that way, all 103 of them.
        //
        //    So the test is what an event says about *the agent*, not whether the
        //    line happens to carry a clock.
        //
        // 2. NO TIMESTAMP, NO EVENT. 23,219 lines — 19% — carry no `timestamp` at
        //    all: last-prompt, atis-latch, custom-title, mode, bridge-session,
        //    permission-mode, ai-title, agent-name. Every one of them is UI or
        //    session state rather than anything the agent did, and dating them off
        //    the file would be inventing the activity this whole class exists to
        //    stop inventing.
        //
        // 3. A PROMPT IS `promptSource` BEING PRESENT. Not absent, not a value —
        //    presence. Values seen: sdk (768), typed (41), system (37). Keying on
        //    the field's presence is what makes the rule survive a fourth value.
        //
        // 4. ABSENT DOES NOT MEAN TOOL RESULT. It usually does — 22,213 of them —
        //    but 259 lines with no promptSource carry text content: skill
        //    injections (isMeta), "[Request interrupted by user]", and
        //    slash-command plumbing. A conversation turn with a timestamp and no
        //    promptSource is simply activity; do not try to name it.
        //
        // 5. A REFUSAL IS `error` BEING "rate_limit". Not isApiErrorMessage, which
        //    a parse failure and "No response requested" carry too; not the text,
        //    which is prose and has already been reworded once ("session limit",
        //    "individual spend limit"). The 82 refusals on this machine all carry
        //    the field with that value and a 429 beside it. Which limit is
        //    `quotaLimits.rateLimitType`, kept raw beside the kind it maps to.
        //    The line is still a turn and still an event — rule 1 admitted it
        //    before it had a name, and giving it one must not move a figure.
        //
        // 6. A HUMAN TURN IS `origin.kind` BEING "human", OR THE ANSWER TO AN
        //    `AskUserQuestion` CALL (ADR 0096 §11). Not promptSource: the desktop app
        //    writes `sdk` on the person's own prompts. Every build on this machine
        //    since 2.1.229 writes `origin` — `human`, `task-notification`, `peer` —
        //    and the 466 prompts that carry promptSource and no origin at all were
        //    every one automation: headless probes and CI-monitor events. An answer
        //    carries no origin; it is the tool result whose `tool_use_id` names an
        //    earlier AskUserQuestion call, at the result's own timestamp. A result
        //    the tool refused before it reached the person — `<tool_use_error>`,
        //    written in the same millisecond as the call — is not an answer. Nor is
        //    a scheduled task's opening prompt, which the app also marks `human`.
        //    Like rule 5 this names an event and never adds or removes one.
        //    ClaudeHumanTurns holds the rule, shared with the turn count.
        if (line.Length == 0 || line[0] is not '{') return;

        try
        {
            using var document = JsonDocument.Parse(line);

            var root = document.RootElement;

            if (root.ValueKind is not JsonValueKind.Object) return;

            if (!root.TryGetProperty("type", out var kind)
                || kind.ValueKind is not JsonValueKind.String
                || !IsTurn(kind.GetString()))
            {
                return;
            }

            if (!root.TryGetProperty("timestamp", out var stamp)
                || stamp.ValueKind is not JsonValueKind.String
                || !stamp.TryGetDateTimeOffset(out var at))
            {
                return;
            }

            _events.Add(new ClaudeTranscriptEvent(
                at,
                root.TryGetProperty("promptSource", out _),
                LimitOf(root, at),
                _human.Observe(root, kind.GetString())));
        }
        catch (JsonException)
        {
            // A line its writer never finished, or a shape this version does not
            // know. One line, not the file: the same proportionate answer the session
            // readers give a half-written live file.
        }
    }

    /// <summary>
    /// Whether a line is a turn in the conversation rather than something written beside
    /// it. See rule 1 above for what admitting the rest costs.
    /// </summary>
    /// <remarks>
    /// A closed list on purpose: an unknown turn type left out understates a floor, while
    /// an unknown bookkeeping type let in would silently delete waits.
    /// </remarks>
    private static bool IsTurn(string? type) =>
        type is "user" or "assistant" or "attachment";

    /// <summary>
    /// The refusal a line records, or null for the overwhelming majority that record
    /// none. See rule 5 above for what marks one.
    /// </summary>
    private static ClaudeRateLimitRefusal? LimitOf(JsonElement root, DateTimeOffset at)
    {
        if (!root.TryGetProperty("error", out var error)
            || error.ValueKind is not JsonValueKind.String
            || error.GetString() is not "rate_limit")
        {
            return null;
        }

        // The bucket is nested and optional: 2.1.229 wrote refusals with no quotaLimits
        // block at all — 37 of the 119 on this machine. Those name the limit only in
        // their prose, so the prose is read when the field is absent and never when it
        // is present: the field is what Claude Code itself keys on, and a spend-limit
        // refusal's text says "session limit resets" under a seven_day field. The raw
        // type stays null either way the field is missing, because the transcript
        // named no bucket and the record must not say it did.
        var type = root.TryGetProperty("quotaLimits", out var quota)
            && quota.ValueKind is JsonValueKind.Object
            && quota.TryGetProperty("rateLimitType", out var name)
            && name.ValueKind is JsonValueKind.String
                ? name.GetString()
                : null;

        var block = root.TryGetProperty("quotaLimits", out var limits) && limits.ValueKind is JsonValueKind.Object
            ? limits
            : (JsonElement?)null;

        // The reset instant and the overage half, from the same optional block. Absent
        // or malformed reads as null rather than as a value nothing wrote down.
        return new ClaudeRateLimitRefusal(at, type is null ? KindOf(TextOf(root)) : KindOf(type), type)
        {
            ResetsAt = InstantOf(block, "resetsAt"),
            OverageStatus = StringOf(block, "overageStatus"),
            OverageResetsAt = InstantOf(block, "overageResetsAt"),
            OverageDisabledReason = StringOf(block, "overageDisabledReason"),
            IsUsingOverage = block is { } held
                && held.TryGetProperty("isUsingOverage", out var overage)
                && overage.ValueKind is JsonValueKind.True or JsonValueKind.False
                    ? overage.GetBoolean()
                    : null
        };
    }

    /// <summary>A Unix-seconds field of the quota block as an instant, or null.</summary>
    private static DateTimeOffset? InstantOf(JsonElement? block, string name) =>
        block is { } held
        && held.TryGetProperty(name, out var value)
        && value.ValueKind is JsonValueKind.Number
        && value.TryGetInt64(out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;

    /// <summary>A string field of the quota block, or null.</summary>
    private static string? StringOf(JsonElement? block, string name) =>
        block is { } held
        && held.TryGetProperty(name, out var value)
        && value.ValueKind is JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>The refusal's own sentence — the first text block of the message, or
    /// null where there is none.</summary>
    private static string? TextOf(JsonElement root)
    {
        if (!root.TryGetProperty("message", out var message)
            || message.ValueKind is not JsonValueKind.Object
            || !message.TryGetProperty("content", out var content)
            || content.ValueKind is not JsonValueKind.Array)
        {
            return null;
        }

        foreach (var block in content.EnumerateArray())
        {
            if (block.ValueKind is JsonValueKind.Object
                && block.TryGetProperty("text", out var text)
                && text.ValueKind is JsonValueKind.String)
            {
                return text.GetString();
            }
        }

        return null;
    }

    /// <summary>
    /// Maps Claude Code's bucket names (<c>five_hour</c>, <c>seven_day</c>,
    /// <c>seven_day_overage_included</c>) and the two prose phrases of refusals that
    /// carry no field ("session limit", "weekly limit") onto <see cref="ClaudeLimitBucket"/>.
    /// </summary>
    /// <remarks>
    /// <c>seven_day_opus</c>, <c>seven_day_sonnet</c> and <c>overage</c> are Other on
    /// purpose: the buckets this maps onto are not per model.
    /// </remarks>
    private static ClaudeLimitBucket KindOf(string? rateLimitTypeOrText) =>
        rateLimitTypeOrText switch
        {
            "five_hour" => ClaudeLimitBucket.FiveHour,
            "seven_day" => ClaudeLimitBucket.Weekly,
            "seven_day_overage_included" => ClaudeLimitBucket.WeeklyFable,
            { } text when text.Contains("session limit", StringComparison.Ordinal) => ClaudeLimitBucket.FiveHour,
            { } text when text.Contains("weekly limit", StringComparison.Ordinal) => ClaudeLimitBucket.Weekly,
            _ => ClaudeLimitBucket.Other
        };
}
