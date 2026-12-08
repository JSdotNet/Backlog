namespace Backlog.Infrastructure.Claude.Transcripts;

/// <summary>
/// One conversation turn a Claude transcript recorded, as the transcript states it:
/// when, whether it carried a <c>promptSource</c>, the rate-limit refusal it recorded if
/// it was one, and whether the person made it (<see cref="ClaudeTranscriptEvents"/> says
/// how each is read). Claude's own model: what a context makes of it is that context's
/// adapter's business (local ADR 0074 §1).
/// </summary>
public readonly record struct ClaudeTranscriptEvent(
    DateTimeOffset At,
    bool IsPrompt,
    ClaudeRateLimitRefusal? Limit = null,
    bool IsHumanTurn = false);

/// <summary>
/// The usage-limit bucket a refusal names, in Claude Code's own vocabulary:
/// <c>five_hour</c>, <c>seven_day</c> and <c>seven_day_overage_included</c>; anything
/// else is <see cref="Other"/>.
/// </summary>
public enum ClaudeLimitBucket
{
    /// <summary><c>five_hour</c> — Claude Code's "session limit".</summary>
    FiveHour,

    /// <summary><c>seven_day</c> — the weekly limit across all models.</summary>
    Weekly,

    /// <summary><c>seven_day_overage_included</c> — Claude Code's "Fable limit".</summary>
    WeeklyFable,

    /// <summary>Any other bucket, or one the transcript did not name.</summary>
    Other
}

/// <summary>
/// A turn Claude refused for a usage limit (<c>error: "rate_limit"</c>), with what its
/// optional <c>quotaLimits</c> block said. <paramref name="RateLimitType"/> is the raw
/// <c>rateLimitType</c>, null when the transcript named none.
/// </summary>
public sealed record ClaudeRateLimitRefusal(DateTimeOffset At, ClaudeLimitBucket Bucket, string? RateLimitType)
{
    /// <summary><c>quotaLimits.resetsAt</c>.</summary>
    public DateTimeOffset? ResetsAt { get; init; }

    /// <summary><c>quotaLimits.overageStatus</c>.</summary>
    public string? OverageStatus { get; init; }

    /// <summary><c>quotaLimits.overageResetsAt</c>.</summary>
    public DateTimeOffset? OverageResetsAt { get; init; }

    /// <summary><c>quotaLimits.overageDisabledReason</c>.</summary>
    public string? OverageDisabledReason { get; init; }

    /// <summary><c>quotaLimits.isUsingOverage</c>.</summary>
    public bool? IsUsingOverage { get; init; }
}

/// <summary>A <c>pr-link</c> line: the pull request a session linked, first time seen.</summary>
public sealed record ClaudePullRequestLink(string Repository, int Number, string Url, DateTimeOffset? LinkedAt);

/// <summary>The tokens a transcript's assistant messages spent on one model, each message
/// counted once at its last usage.</summary>
public sealed record ClaudeModelUsage(
    string Model,
    long InputTokens,
    long OutputTokens,
    long CacheCreationInputTokens,
    long CacheReadInputTokens);

/// <summary>
/// How full the session's context was, as its own main-chain assistant messages report it:
/// each message's <c>input_tokens + cache_read_input_tokens + cache_creation_input_tokens</c>,
/// counted once at its last usage.
/// </summary>
/// <param name="CurrentTokens">The context now: the last main-chain message's sum, or —
/// where a compaction came after it — the size that compaction's <c>postTokens</c> states,
/// null where it states none.</param>
/// <param name="PeakTokens">The largest such sum any main-chain message reported.</param>
public sealed record ClaudeContextReading(long? CurrentTokens, long PeakTokens)
{
    /// <summary>How many <c>compact_boundary</c> lines the main chain holds.</summary>
    public int Compactions { get; init; }

    /// <summary>The last compaction's <c>compactMetadata.trigger</c> — <c>auto</c> or
    /// <c>manual</c> — or null where there was none or it named none.</summary>
    public string? LastCompactionTrigger { get; init; }

    /// <summary>The last compaction's <c>compactMetadata.preTokens</c>, or null where there
    /// was none or it stated none.</summary>
    public long? LastCompactionPreTokens { get; init; }
}

/// <summary>
/// What a Claude transcript states about its session: the folder and branch it ran in,
/// the turns the person took (null when there is nothing to count), its entry point, the
/// pull requests it linked and the tokens it spent per model.
/// </summary>
public sealed record ClaudeTranscriptFacts(string Folder, string? Branch, int? Turns)
{
    /// <summary>The transcript's <c>entrypoint</c>, when one was stated.</summary>
    public string? Entrypoint { get; init; }

    /// <summary>The linked pull requests, oldest link first.</summary>
    public IReadOnlyList<ClaudePullRequestLink> PullRequests { get; init; } = [];

    /// <summary>The tokens per model, by model name.</summary>
    public IReadOnlyList<ClaudeModelUsage> ModelUsage { get; init; } = [];

    /// <summary>How full the session's context was, or null where no main-chain message
    /// reported usage or the read was cut short.</summary>
    public ClaudeContextReading? Context { get; init; }
}
