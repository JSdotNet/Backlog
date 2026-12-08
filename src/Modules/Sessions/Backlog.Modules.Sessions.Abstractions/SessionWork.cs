namespace Backlog.Modules.Sessions.Abstractions;

/// <summary>
/// A pull request a session linked itself to — Claude writes a <c>pr-link</c> line into
/// the transcript when a session opens or adopts one.
/// </summary>
/// <param name="Repository"><c>owner/name</c>, as the line spelled it.</param>
/// <param name="Number">The pull request's number in that repository.</param>
/// <param name="Url">Where it lives.</param>
/// <param name="LinkedAt">When the session recorded the link, where the line dated it.</param>
public sealed record AgentPullRequest(string Repository, int Number, string Url, DateTimeOffset? LinkedAt);

/// <summary>
/// What a session spent on one model: the assistant's own token counts, summed over the
/// messages it answered with that model.
/// <para>
/// Summed once per message rather than once per line. Claude writes a message's content
/// blocks as separate lines that each repeat the message's usage, so a sum over lines
/// counts a three-block answer three times.
/// </para>
/// <para>
/// The session's own transcript only: the agents it spawned write theirs elsewhere, so
/// this is the owner session's spend and not the whole tree's.
/// </para>
/// </summary>
public sealed record AgentModelUsage(
    string Model,
    long InputTokens,
    long OutputTokens,
    long CacheCreationInputTokens,
    long CacheReadInputTokens);

/// <summary>
/// How full a session's context was, as its own transcript reports it: the last answer's
/// input, cache read and cache creation tokens — everything the model was sent for it —
/// the largest that sum got, and how often the context was compacted.
/// <para>
/// Tokens only. The transcript states no window limit, no auto-compact threshold and no
/// split by category, and the log never fills a gap the agent left, so none is guessed
/// here (<c>.devbook/domain/sessions/domain.invariants.md#invariant-the-log-never-fills-a-gap</c>).
/// </para>
/// <para>
/// Local-only: read off this machine's transcript, not on ADR 0005's sync whitelist, and
/// kept by no session record, so a recorded or replicated session has none.
/// </para>
/// </summary>
/// <param name="CurrentTokens">The context now: the last main-chain answer's, or — where a
/// compaction came after it — the size the compaction states it left, null where it states
/// none. Never the size before the compaction.</param>
/// <param name="PeakTokens">The largest context any main-chain answer reported.</param>
public sealed record AgentSessionContext(long? CurrentTokens, long PeakTokens)
{
    /// <summary>How many times the context was compacted; zero where the transcript
    /// records no compaction.</summary>
    public int Compactions { get; init; }

    /// <summary>What triggered the last compaction — <c>auto</c> or <c>manual</c> — or null
    /// where there was none or it named none.</summary>
    public string? LastCompactionTrigger { get; init; }

    /// <summary>The context's size just before the last compaction, or null where there
    /// was none or it stated none.</summary>
    public long? LastCompactionPreTokens { get; init; }
}
