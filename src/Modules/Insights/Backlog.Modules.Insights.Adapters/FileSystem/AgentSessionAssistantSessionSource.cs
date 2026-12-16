using Backlog.Modules.Insights.Abstractions.Insights;
using Backlog.Modules.Insights.Abstractions.Services;
using Backlog.Modules.Sessions.Abstractions;

namespace Backlog.Modules.Insights.Adapters.FileSystem;

/// <summary>
/// Insights' assistant-session facts, answered out of the Sessions context's own
/// port.
/// </summary>
/// <remarks>
/// <para>
/// A cross-context join in an adapter, since the Insights pane may not reference Sessions'
/// published surface (<c>ModuleBoundaryTests</c>). A mapping only: what a session is, and
/// what an assistant is called, stays Sessions'.
/// </para>
/// <para>
/// Always available: an agent never installed is a folder the catalog names as unreadable,
/// which the part says, rather than a source that cannot answer.
/// </para>
/// </remarks>
public sealed class AgentSessionAssistantSessionSource(IAgentSessionSource sessions) : IAssistantSessionSource
{
    public Task<InsightAvailability> GetAvailabilityAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(InsightAvailability.Available);

    /// <summary>
    /// A horizon reading, never the inventory's. <see cref="AgentSessionQuery.Newest"/> is
    /// the shape a list wants and the wrong one for a count: it stops at
    /// <see cref="AgentSessionLimits.PerAgent"/> per agent, and an Insights view that counted
    /// it showed 200 sessions on every machine. Asked <see cref="AgentSessionQuery.Since"/>
    /// the horizon instead, the catalog is everything inside it, and
    /// <see cref="AgentSessionCatalog.Capped"/> only when a source could not reach that
    /// far back — which is what Insights' own flag means.
    /// </summary>
    public async Task<AssistantSessionReport> GetSessionsAsync(DateTimeOffset since, CancellationToken cancellationToken = default)
    {
        var catalog = await sessions
            .GetSessionsAsync(AgentSessionQuery.Since(since), cancellationToken)
            .ConfigureAwait(false);

        return new AssistantSessionReport(
            [.. catalog.Sessions.Select(Map)],
            catalog.Unreadable,
            catalog.Capped);
    }

    /// <summary>
    /// One session, in Insights' words. The Sessions context calls it an
    /// Environment and Insights calls it a Machine; the rename happens here, at
    /// the seam, rather than either context giving up its own vocabulary.
    /// </summary>
    private static AssistantSession Map(AgentSession session) =>
        new(
            MachineId: session.EnvironmentId,
            MachineName: session.Environment,
            Assistant: AgentSessionGroups.Label(session.Kind),
            StartedAt: session.StartedAt,
            LastActivityAt: session.LastActivityAt)
        {
            // The agent's own identifier, carried across unchanged. It is what lets the
            // Insights view tell a session that left an activity record from one that left
            // none, and an id rewritten here would be a join that silently matches
            // nothing rather than one that fails.
            Id = session.Id,

            // The longest-sessions list names a session the way the Sessions pane does, so
            // a reader finds it there by the same words: the desktop app's sidebar name
            // where it gives one, else Sessions' own title, unchanged.
            Title = session.DesktopTitle ?? (string.IsNullOrWhiteSpace(session.Title) ? null : session.Title),

            // A turn is one prompt the person sent — that is how Sessions defines it,
            // and Insights says "prompts" because that is the word a reader has.
            // Null crosses as null: the source already refuses to write 0 for a
            // transcript with nothing to count, and the seam must not undo that.
            Prompts = session.TurnCount,

            // Recorded first, then the one Sessions placed the folder under. Both are
            // Sessions' own answers; the seam picks between them and derives nothing.
            // Without the second, every Claude session lands in the no-repository band.
            Repository = string.IsNullOrWhiteSpace(session.Repository) ? session.ResolvedRepository : session.Repository,

            // Null crosses as null for both — "could not say" is not "none".
            PullRequests = session.PullRequests?
                .Select(pr => new AssistantPullRequest(pr.Repository, pr.Number, pr.Url, pr.LinkedAt))
                .ToList(),
            ModelUsage = session.ModelUsage?
                .Select(usage => new AssistantModelUsage(
                    usage.Model,
                    usage.InputTokens,
                    usage.OutputTokens,
                    usage.CacheCreationInputTokens,
                    usage.CacheReadInputTokens))
                .ToList()
        };
}
