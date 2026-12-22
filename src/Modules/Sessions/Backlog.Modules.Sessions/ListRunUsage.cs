using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

using static Backlog.Modules.Sessions.Mcp.UsageTools;

namespace Backlog.Modules.Sessions;

/// <summary>
/// <c>list_run_usage</c>: what the delivery runs on this machine spent, measured — the figures
/// <c>get_run</c> leaves out on purpose, so a flow never quotes them in its own run's summary.
/// <para>
/// Every run on the machine started in the window, each placed in a repository by its own
/// <c>repo</c>, else its session, else its linked work; null where nothing places it. A figure
/// nothing recorded is null, never zero.
/// </para>
/// </summary>
/// <remarks>Rule: .devbook/domain/sessions/features.md#what-every-run-spent-for-a-report</remarks>
public static class ListRunUsage
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    public sealed record Query(int? Days = null, DateOnly? From = null, DateOnly? To = null);

    /// <summary>Reads the runs in the window, the sessions that drove them and the requests Claude Code reported.</summary>
    /// <param name="clock">Where "now" comes from — for a window counted back in days, and for
    /// the end of a run still under way. Optional so a test can pin it.</param>
    public sealed class Handler(
        IDeliveryRunSource runs,
        IAgentSessionSource sessions,
        IClaudeApiRequestStore requests,
        TimeProvider? clock = null) : IQueryHandler<Query, UsagePayload>
    {
        public async Task<UsagePayload> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);
            var (days, from, to) = query;
            var now = (clock ?? TimeProvider.System).GetUtcNow();
            var (start, end) = Window(days, from, to, now).ValueOrThrow();

            var catalog = await runs.GetRunsAsync(cancellationToken).ConfigureAwait(false);

            var inside = catalog.Runs
                .Where(run => PlacedAt(run) >= start && PlacedAt(run) < end)
                .ToList();

            // The session that drove each run, where the list holds it: the same join the
            // pane makes, so a run is placed here in the repository its row shows there.
            var owners = new Dictionary<DeliveryRun, AgentSession>(ReferenceEqualityComparer.Instance);

            if (inside.Count > 0)
            {
                var known = await sessions.GetSessionsAsync(cancellationToken).ConfigureAwait(false);

                foreach (var row in SessionRows.Of(known.Sessions, inside))
                {
                    if (row.Session is not { } session) continue;

                    foreach (var run in row.Runs) owners[run] = session;
                }
            }

            var reported = new Dictionary<string, IReadOnlyList<ClaudeApiRequest>>(StringComparer.Ordinal);
            var answered = new List<UsageRunPayload>(inside.Count);

            // A request is one run's, never two: the latest-started run whose span holds it
            // takes it, so a session that drove several runs is not counted once per run.
            var claimed = new HashSet<string>(StringComparer.Ordinal);

            foreach (var run in inside.OrderByDescending(PlacedAt))
            {
                var owner = owners.GetValueOrDefault(run);
                var sessionIds = run.SessionIds.Count > 0 ? run.SessionIds : owner is null ? [] : [owner.Id];
                var (opened, closed) = Span(run, sessionIds, catalog.Runs, now);
                var during = new List<ClaudeApiRequest>();

                foreach (var sessionId in sessionIds.Distinct(StringComparer.Ordinal))
                {
                    if (!reported.TryGetValue(sessionId, out var ofSession))
                    {
                        reported[sessionId] = ofSession =
                            await requests.ListAsync(sessionId, cancellationToken).ConfigureAwait(false);
                    }

                    during.AddRange(ofSession.Where(request =>
                        request.Timestamp >= opened
                        && request.Timestamp <= closed
                        && claimed.Add(request.RequestId)));
                }

                answered.Add(RunUsage.Of(run, RepositoryOf(run, owner), during));
            }

            var ordered = answered
                .OrderBy(run => run.Repository is null)
                .ThenBy(run => run.Repository, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(run => run.StartedAt ?? run.UpdatedAt)
                .ToList();

            return new UsagePayload(start, end, ordered.Count, catalog.Unreadable, RunUsage.ByRepository(ordered), ordered);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Query"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, UsagePayload> handler)
    {
        public const string Name = "list_run_usage";

        [McpServerTool(Name = Name, Title = "List the token usage of delivery runs", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description(
            "Every delivery run this machine recorded whose start falls in a window, across every repository, with "
            + "its measured token usage: totals and uncached totals, per stage, per sub-agent, and per model where "
            + "Claude Code reported its requests; the context peak and compactions; and a total per repository. "
            + "Uncached is input plus cache writes plus output - the prompt cache's reads left out. A figure nothing "
            + "recorded is null, never zero. Read-only.")]
        public Task<UsagePayload> ListRunUsageAsync(
            [Description("Optional. How many days back from now the window reaches; 7 when omitted. Ignored when from is given.")]
            int? days = null,
            [Description("Optional. The window's first day, yyyy-MM-dd, in UTC. With it, the window runs through to.")]
            DateOnly? from = null,
            [Description("Optional, with from. The window's last day, inclusive, yyyy-MM-dd, in UTC; today when omitted.")]
            DateOnly? to = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(days, from, to), cancellationToken);
    }
}
