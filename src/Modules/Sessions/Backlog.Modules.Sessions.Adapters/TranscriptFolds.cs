using Backlog.Infrastructure.Claude.Transcripts;
using Backlog.Infrastructure.Copilot;
using Backlog.Modules.Sessions.Abstractions;

namespace Backlog.Modules.Sessions.Adapters;

/// <summary>
/// A Claude transcript's events as the activity fold reads them: Claude's own
/// <see cref="ClaudeTranscriptEvents"/> underneath, each <see cref="ClaudeTranscriptEvent"/>
/// mapped onto an <see cref="ActivityEvent"/> and its refusal onto an
/// <see cref="AgentLimitHit"/> (local ADR 0074 §1: the reader returns Claude's model, the
/// adapter speaks the context's).
/// <para>
/// Events are only ever appended, so the mapped list is extended rather than rebuilt: a
/// resumed read maps the new lines' events and no others.
/// </para>
/// </summary>
internal sealed class ClaudeActivityFold : IActivityEventParser
{
    private readonly ClaudeTranscriptEvents _transcript;
    private readonly List<ActivityEvent> _mapped;

    internal ClaudeActivityFold()
    {
        _transcript = new ClaudeTranscriptEvents();
        _mapped = [];
    }

    private ClaudeActivityFold(ClaudeActivityFold other)
    {
        _transcript = other._transcript.Clone();
        _mapped = [.. other._mapped];
    }

    public IReadOnlyList<ActivityEvent> Events
    {
        get
        {
            var events = _transcript.Events;

            for (var index = _mapped.Count; index < events.Count; index++)
            {
                var recorded = events[index];
                _mapped.Add(new ActivityEvent(recorded.At, recorded.IsPrompt, LimitOf(recorded.Limit), recorded.IsHumanTurn));
            }

            return _mapped;
        }
    }

    public IActivityEventParser Clone() => new ClaudeActivityFold(this);

    public void Observe(string line) => _transcript.Observe(line);

    internal static AgentLimitHit? LimitOf(ClaudeRateLimitRefusal? refusal) =>
        refusal is null
            ? null
            : new AgentLimitHit(refusal.At, KindOf(refusal.Bucket), refusal.RateLimitType)
            {
                ResetsAt = refusal.ResetsAt,
                OverageStatus = refusal.OverageStatus,
                OverageResetsAt = refusal.OverageResetsAt,
                OverageDisabledReason = refusal.OverageDisabledReason,
                IsUsingOverage = refusal.IsUsingOverage
            };

    private static AgentLimitKind KindOf(ClaudeLimitBucket bucket) =>
        bucket switch
        {
            ClaudeLimitBucket.FiveHour => AgentLimitKind.FiveHour,
            ClaudeLimitBucket.Weekly => AgentLimitKind.Weekly,
            ClaudeLimitBucket.WeeklyFable => AgentLimitKind.WeeklyFable,
            ClaudeLimitBucket.Other => AgentLimitKind.Other,
            _ => AgentLimitKind.Other
        };
}

/// <summary>
/// A Copilot session's <c>events.jsonl</c> as the activity fold reads it: every
/// timestamp <see cref="CopilotEventStream"/> finds is an <see cref="ActivityEvent"/>,
/// and none is a prompt — Copilot writes no boundary that means a person had not yet
/// answered, so the waiting figure is Claude's alone.
/// </summary>
internal sealed class CopilotActivityFold : IActivityEventParser
{
    private readonly CopilotEventStream _stream;
    private readonly List<ActivityEvent> _mapped;

    internal CopilotActivityFold()
    {
        _stream = new CopilotEventStream();
        _mapped = [];
    }

    private CopilotActivityFold(CopilotActivityFold other)
    {
        _stream = other._stream.Clone();
        _mapped = [.. other._mapped];
    }

    public IReadOnlyList<ActivityEvent> Events
    {
        get
        {
            var stamps = _stream.Timestamps;

            for (var index = _mapped.Count; index < stamps.Count; index++)
            {
                _mapped.Add(new ActivityEvent(stamps[index], IsPrompt: false));
            }

            return _mapped;
        }
    }

    public IActivityEventParser Clone() => new CopilotActivityFold(this);

    public void Observe(string line) => _stream.Observe(line);
}

/// <summary>
/// What the session list reads out of a Claude transcript: Claude's own
/// <see cref="ClaudeTranscriptFactsParser"/> underneath, its
/// <see cref="ClaudeTranscriptFacts"/> mapped onto the <see cref="TranscriptFacts"/> the
/// facts cache keeps.
/// </summary>
internal sealed class ClaudeFactsFold : ILineFold<ClaudeFactsFold>
{
    private readonly ClaudeTranscriptFactsParser _parser;

    internal ClaudeFactsFold() => _parser = new ClaudeTranscriptFactsParser();

    private ClaudeFactsFold(ClaudeTranscriptFactsParser parser) => _parser = parser;

    public ClaudeFactsFold Clone() => new(_parser.Clone());

    public void Observe(string line) => _parser.Observe(line);

    /// <summary>What the lines folded so far establish (<see cref="ClaudeTranscriptFactsParser.Facts"/>).</summary>
    internal TranscriptFacts Facts() => Map(_parser.Facts());

    /// <summary>What a read cut short may still say (<see cref="ClaudeTranscriptFactsParser.Interrupted"/>).</summary>
    internal TranscriptFacts Interrupted() => Map(_parser.Interrupted());

    internal static TranscriptFacts Map(ClaudeTranscriptFacts facts) =>
        new(facts.Folder, facts.Branch, facts.Turns)
        {
            Entrypoint = facts.Entrypoint,
            PullRequests = [.. facts.PullRequests.Select(pull => new AgentPullRequest(pull.Repository, pull.Number, pull.Url, pull.LinkedAt))],
            ModelUsage =
            [
                .. facts.ModelUsage.Select(usage => new AgentModelUsage(
                    usage.Model,
                    usage.InputTokens,
                    usage.OutputTokens,
                    usage.CacheCreationInputTokens,
                    usage.CacheReadInputTokens))
            ],
            Context = facts.Context is { } context
                ? new AgentSessionContext(context.CurrentTokens, context.PeakTokens)
                {
                    Compactions = context.Compactions,
                    LastCompactionTrigger = context.LastCompactionTrigger,
                    LastCompactionPreTokens = context.LastCompactionPreTokens
                }
                : null
        };
}
