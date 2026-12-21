using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Mcp;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Tasks;

/// <summary>
/// <c>link_session</c>: records the AI session that is working on an entry, so the entry can open
/// it. Idempotent: a session the entry already names is answered with <c>AlreadyLinked</c>, not
/// written again; two different sessions on one entry are two links.
/// </summary>
public static class LinkSession
{
    /// <param name="SessionId">The host's id for the session, or a Claude desktop app id of it.</param>
    [OutsideUnitOfWork("Links the entry through the LinkTaskToIssue handler, then tells the Sessions request queue, each in its own unit of work.")]
    public sealed record Command(Guid Id, string Repository, string SessionId, DateTimeOffset? ExpectedUpdatedAt = null);

    /// <summary>
    /// The AI session recorded against an entry.
    /// </summary>
    /// <param name="AlreadyLinked">True when the entry already named this session and
    /// nothing was written, so a session that records itself again learns it was a
    /// no-op rather than wondering whether it now appears twice.</param>
    public sealed record Response(Guid Id, string Repository, string SessionId, bool AlreadyLinked);

    /// <param name="get">One task by its id.</param>
    /// <param name="versions">The version the store holds of a task, which the link is pinned to.</param>
    /// <param name="link">The screens' link use case, which records the session against the entry.</param>
    /// <param name="repositories">Resolves an <c>owner/name</c> to a known repository; never registers one (local ADR 0093 §4).</param>
    /// <param name="sessionRequests">The session request queue (local ADR 0094 §3) the link tells; null skips telling it.</param>
    /// <param name="features">The feature switches; the queue is told only while <c>session-requests</c> is on. Null reads as on.</param>
    /// <param name="sessions">The session list a Claude desktop app id is resolved through; null keeps every id as given.</param>
    public sealed class Handler(
        IQueryHandler<GetTask.Query, TaskView?> get,
        IQueryHandler<GetTaskVersion.Query, DateTimeOffset?> versions,
        ICommandHandler<LinkTaskToIssue.Command, Result<LinkTaskToIssue.Response>> link,
        IRepositoryDirectory repositories,
        ISessionRequestStore? sessionRequests = null,
        IAppFeatureSettings? features = null,
        IAgentSessionSource? sessions = null) : ICommandHandler<Command, Response>
    {
        public async Task<Response> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var scope = RepositoryScope.Resolve(repositories, command.Repository).ValueOrThrow();
            var given = (command.SessionId ?? string.Empty).Trim();

            if (given.Length == 0)
            {
                throw McpFailure.From(Error.Validation(
                    "session.required",
                    "A session id is required."));
            }

            // The transcript id is the key; a Claude desktop app id is an alias of it.
            var aliases = await new DesktopSessionIds(sessions).AliasesAsync(given, cancellationToken).ConfigureAwait(false);
            var session = aliases[0];

            var (existing, version) = await versions.ReadPinnedAsync(get, command.Id, command.ExpectedUpdatedAt, cancellationToken).ConfigureAwait(false);

            if (existing.Projections.Any(p =>
                    string.Equals(p.TargetType, EntryProjectionDto.SessionTargetType, StringComparison.OrdinalIgnoreCase)
                    && aliases.Contains((p.ExternalId ?? string.Empty).Trim(), StringComparer.OrdinalIgnoreCase)))
            {
                await LinkSessionRequestsAsync(existing, aliases, cancellationToken).ConfigureAwait(false);

                return new Response(existing.Id, scope.Id, session, AlreadyLinked: true);
            }

            var linked = await link
                .Handle(
                    new LinkTaskToIssue.Command(command.Id, scope.Id, session, EntryProjectionDto.SessionTargetType, version),
                    cancellationToken)
                .ConfigureAwait(false);

            var entry = linked.ValueOrThrow().Entry;

            await LinkSessionRequestsAsync(entry, aliases, cancellationToken).ConfigureAwait(false);

            return new Response(entry.Id, scope.Id, session, AlreadyLinked: false);
        }

        /// <summary>
        /// Moves the session request this link answers to Linked (local ADR 0094 §3): an entry request on
        /// this entry, or a plan request for a plan it belongs to, reported Started with this session. A
        /// link already recorded still tells the queue, since the request may have been reported later.
        /// The queue is told under every id the session is known by, the canonical transcript id first.
        /// </summary>
        private async Task LinkSessionRequestsAsync(TaskView entry, IReadOnlyList<string> aliases, CancellationToken cancellationToken)
        {
            if (sessionRequests is null) return;
            if (features is not null && !features.IsEnabled(SessionFeatures.SessionRequests)) return;

            // The plan an entry belongs to is its import plan and any `+plan` tag it
            // carries; an ordinary tag names no plan.
            IReadOnlyCollection<string> plans =
            [
                .. entry.Tags.Where(tag => tag.StartsWith('+'))
                    .Append(entry.ImportPlanId ?? string.Empty)
                    .Where(tag => !string.IsNullOrWhiteSpace(tag))
            ];

            foreach (var alias in aliases)
                await sessionRequests.LinkAsync(entry.Id, plans, alias, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Command"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, Response> handler)
    {
        public const string Name = "link_session";

        [McpServerTool(Name = Name, Title = "Link an AI session to a backlog entry", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
        [Description(
            "Records the AI session working on one backlog entry, so the entry can open that session. Call it once "
            + "the work starts. Idempotent: a session the entry already names is not recorded twice.")]
        public Task<Response> LinkSessionAsync(
            [Description("The entry's id, as a GUID.")]
            Guid id,
            [Description("The repository in owner/name form, e.g. JSdotNet/Backlog.")]
            string repository,
            [Description("The host's id for this session - for Claude Code, the session id its transcript is named after.")]
            string sessionId,
            [Description(ToolSupport.ExpectedUpdatedAtDescription)]
            DateTimeOffset? expectedUpdatedAt = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(id, repository, sessionId, expectedUpdatedAt), cancellationToken);
    }
}
