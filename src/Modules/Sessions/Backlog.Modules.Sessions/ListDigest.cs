using System.ComponentModel;

using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

using static Backlog.Modules.Sessions.Mcp.DigestTools;

namespace Backlog.Modules.Sessions;

/// <summary>
/// <c>list_digest</c>: the project managers' digest read back, oldest first (local ADR 0094 §16
/// step 9) — by the project manager and, for the last merge order, by the orchestrator (§6).
/// </summary>
public static class ListDigest
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    public sealed record Query(string? Repository = null, string? Kind = null, string? Since = null);

    /// <summary>Reads the digest's lines in the window asked for.</summary>
    /// <param name="digest">The digest; null where the host composed none, and then the tool refuses.</param>
    /// <param name="clock">What "now" is; optional so a test can pin it.</param>
    public sealed class Handler(IProjectManagerDigest? digest = null, TimeProvider? clock = null) : IQueryHandler<Query, DigestPayload>
    {
        private readonly TimeProvider _clock = clock ?? TimeProvider.System;

        /// <summary>The zone "today" is read in: the person's, as the dispatcher's count reads it.</summary>
        internal TimeZoneInfo Zone { get; init; } = TimeZoneInfo.Local;

        public async Task<DigestPayload> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);
            var (repository, kind, since) = query;

            var store = Store(digest);
            var named = string.IsNullOrWhiteSpace(repository) ? null : RepositoryOrRefuse(repository);
            var only = string.IsNullOrWhiteSpace(kind)
                ? (ProjectManagerDigestKind?)null
                : ProjectManagers.KindOf(kind) ?? throw Refused(
                    "digest.kind",
                    $"kind must be 'answer', 'gate-decision', 'steer', 'verdict', 'gate-to-person' or 'follow-up', not '{kind}'.");

            var now = _clock.GetUtcNow();
            var (from, until) = string.IsNullOrWhiteSpace(since)
                ? ProjectManagers.DayBounds(ProjectManagers.DayOf(now, Zone), Zone)
                : (InstantOrRefuse(since), now.AddMinutes(1));

            var entries = (await store.ListAsync(named, from, until, cancellationToken).ConfigureAwait(false))
                .Where(entry => only is null || entry.Kind == only)
                .ToList();

            return new DigestPayload(
                named,
                from,
                until,
                [.. entries.Select(DigestEntryPayload.From)],
                ProjectManagers.LastMergeOrder(entries));
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Query"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, DigestPayload> handler)
    {
        public const string Name = "list_digest";

        [McpServerTool(Name = Name, Title = "Read a project manager's digest", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description(
            "The project managers' digest, oldest first: every answer, gate decided or passed to the person, steer, review "
            + "verdict and follow-up, each with what settled it. By default the person's today, in this machine's local time; "
            + "since (an ISO instant) reads from then to now. repository narrows it to one project manager's — a project "
            + "manager's grant must name its own; kind to one kind. mergeOrder is the merge order the newest verdict listed "
            + "carried, or null. Read-only.")]
        public Task<DigestPayload> ListDigestAsync(
            [Description("Optional. The repository in owner/name form; every repository's when left out.")]
            string? repository = null,
            [Description("Optional. Only this kind: 'answer', 'gate-decision', 'steer', 'verdict', 'gate-to-person' or 'follow-up'.")]
            string? kind = null,
            [Description("Optional. An ISO 8601 instant to read from, up to now; today, local time, when left out.")]
            string? since = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(repository, kind, since), cancellationToken);
    }
}
