using Backlog.Modules.Insights.Abstractions.Insights;

namespace Backlog.Modules.Insights.Abstractions.Services;

/// <summary>
/// One assistant session, reduced to what a productivity figure is worked out from.
/// </summary>
/// <param name="MachineId">Which machine it ran on — the stable id, which is what
/// <see cref="InsightsScope.MachineId"/> is matched against.</param>
/// <param name="MachineName">What that machine was called when the session ran, for a
/// breakdown row.</param>
/// <param name="Assistant">Claude, Copilot — whatever the source calls the tool; a
/// string because this module does not own the list of assistants.</param>
/// <param name="StartedAt">Null where the source could not date the start; not a
/// zero-length session.</param>
/// <param name="LastActivityAt">Always known — at worst a file's own timestamp.</param>
/// <remarks>Carries no liveness: no figure this feeds depends on whether a session is
/// still running.</remarks>
public sealed record AssistantSession(
    string MachineId,
    string MachineName,
    string Assistant,
    DateTimeOffset? StartedAt,
    DateTimeOffset LastActivityAt)
{
    /// <summary>
    /// The session's own identifier, as the assistant that wrote it calls it, so that a
    /// session row and an activity record are the same session by identity. Empty where
    /// the source has none, which reads as "no activity record".
    /// <para>
    /// An init property, not a constructor parameter: fixtures and adapters construct this
    /// record positionally, and the same holds for every init property below.
    /// </para>
    /// </summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>
    /// How many human turns the person took in this session, where the source could count
    /// them, and null where it could not, never 0. Anything that averages these skips the
    /// nulls and says how many it skipped.
    /// </summary>
    /// <remarks>Term: .devbook/domain/sessions/domain.md#human-turn</remarks>
    public int? Prompts { get; init; }

    /// <summary>
    /// <c>owner/name</c> as the assistant recorded it, else as the Sessions context placed
    /// the working folder inside a registered clone; null where neither says. The recorded
    /// one wins where both exist.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-a-resolved-repository-sits-beside-the-recorded-one</remarks>
    public string? Repository { get; init; }

    /// <summary>
    /// The pull requests the session linked itself to, or null where the source cannot
    /// say — Copilot records none, and an unreadable transcript says nothing. Empty is
    /// a reading that found none. Anything that counts these skips the nulls and says
    /// the figure is partial, on <see cref="Prompts"/>' rule.
    /// </summary>
    public IReadOnlyList<AssistantPullRequest>? PullRequests { get; init; }

    /// <summary>
    /// What the session spent per model, on <see cref="PullRequests"/>' null-and-empty
    /// terms. The owner session's own spend: the agents it spawned are not in it.
    /// </summary>
    public IReadOnlyList<AssistantModelUsage>? ModelUsage { get; init; }

    /// <summary>
    /// What the session is called in a list — the Sessions context's own title, carried
    /// across so the longest-sessions list can name a session the reader recognises.
    /// Null where the source has none to offer.
    /// </summary>
    public string? Title { get; init; }
}

/// <summary>A pull request a session linked itself to, in Insights' words.</summary>
/// <param name="Repository"><c>owner/name</c>, as the assistant spelled it.</param>
/// <param name="Number">The number in that repository.</param>
/// <param name="Url">Where it lives — and what makes two sessions' links one pull
/// request, so a pull request several sessions linked is counted once.</param>
/// <param name="LinkedAt">When the session linked it, where that was dated.</param>
public sealed record AssistantPullRequest(string Repository, int Number, string Url, DateTimeOffset? LinkedAt);

/// <summary>What one session spent on one model, in tokens.</summary>
public sealed record AssistantModelUsage(
    string Model,
    long InputTokens,
    long OutputTokens,
    long CacheCreationInputTokens,
    long CacheReadInputTokens);

/// <summary>
/// Everything one read of the assistant sessions produced, including what it could not
/// read and what it had to leave out.
/// </summary>
/// <param name="Sessions">The sessions the source will describe.</param>
/// <param name="Unreadable">The sources that could not be read, by name.</param>
/// <param name="Capped">True when the source could not reach as far back as it was
/// asked, so every figure derived from it is a floor rather than a total.</param>
public sealed record AssistantSessionReport(
    IReadOnlyList<AssistantSession> Sessions,
    IReadOnlyList<string> Unreadable,
    bool Capped)
{
    public static AssistantSessionReport Empty { get; } = new([], [], false);
}

/// <summary>
/// PORT — the assistant sessions this installation can account for. A horizon and no
/// machine in the signature: the machine filter and period are scoped over one report,
/// so moving them costs no read. Names no Sessions type; only the adapter sees both.
/// </summary>
/// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-a-reading-since-a-horizon-is-never-capped-by-the-session-limit</remarks>
public interface IAssistantSessionSource
{
    /// <summary>Whether this source can answer, and why not when it cannot.</summary>
    Task<InsightAvailability> GetAvailabilityAsync(CancellationToken cancellationToken = default);

    /// <summary>Every session whose last activity is at or after <paramref name="since"/>,
    /// in one read. Uncapped inside the horizon; <see cref="AssistantSessionReport.Capped"/>
    /// says when the source could not reach that far.</summary>
    Task<AssistantSessionReport> GetSessionsAsync(DateTimeOffset since, CancellationToken cancellationToken = default);
}
