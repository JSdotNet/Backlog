using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Tasks;

/// <summary>
/// <c>start_session</c>: the Start session action of a backlog entry (local ADR 0094 §1), for the
/// herdr mods' grant alone (<c>herdr:mods</c>, local ADR 0093 §11), decided by
/// <see cref="SessionStartRules"/> as the Tasks pane's offer is, and refused as not available
/// while <see cref="IEntrySessionRequests.IsOffered"/> is false.</summary>
/// <remarks>Rule: local ADR 0097 §14 (a plan is queued only as a whole).</remarks>
public static class StartEntrySession
{
    /// <param name="Repository">The <c>owner/name</c> to start in: one the entry names, required when it names several.</param>
    [OutsideUnitOfWork("Reads the entry and the roadmap's tags, then asks the Sessions queue, which keeps its own store.")]
    public sealed record Command(Guid Id, string? Repository = null);

    /// <summary>What <c>start_session</c> answers: the entry's open session request.</summary>
    /// <param name="Id">The request's id.</param>
    /// <param name="State">requested, claimed or started.</param>
    /// <param name="Repository">The repository it asks for, as <c>owner/name</c>.</param>
    /// <param name="RequestedAt">When it was asked for.</param>
    /// <param name="Position">Its place among the Requested requests, 0 for the one a dispatcher is
    /// handed next; null once claimed.</param>
    public sealed record Response(Guid Id, string State, string Repository, DateTimeOffset RequestedAt, int? Position)
    {
        internal static Response From(EntrySessionRequest request) =>
            new(request.Id, request.State.ToString().ToLowerInvariant(), request.Repository, request.RequestedAt, request.QueuePosition);
    }

    /// <param name="get">One task by its id, read for the entry.</param>
    /// <param name="repositories">Resolves an entry's <c>owner/name</c>; never registers (local ADR 0093 §4).</param>
    /// <param name="requests">The Start session action's port over the Sessions queue.</param>
    /// <param name="roadmap">The roadmap's plan tags, read for whether the entry's tag names a plan.</param>
    /// <param name="clones">The clones registered on this machine; null where the host composed none.</param>
    public sealed class Handler(
        IQueryHandler<GetTask.Query, TaskView?> get,
        IRepositoryDirectory repositories,
        IEntrySessionRequests requests,
        IRoadmapTagSource roadmap,
        IRegisteredClones? clones = null) : ICommandHandler<Command, Response>
    {
        public async Task<Response> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            if (!requests.IsOffered)
            {
                throw McpFailure.From(Error.Conflict(
                    "session_start.not_available",
                    "Starting a session is not available here: the session queue is switched off or not composed."));
            }

            var entry = await get.Handle(new GetTask.Query(command.Id), cancellationToken).ConfigureAwait(false)
                ?? throw McpFailure.From(Error.NotFound("item.not_found", $"No backlog entry has the id '{command.Id}'."));

            if (!SessionStartRules.Offers(entry.Type, persisted: true))
            {
                throw McpFailure.From(Error.Validation(
                    "session_start.not_a_prompt",
                    "Only a prompt entry starts a session: a task, a test or an idea is the person's own."));
            }

            if (SessionStartRules.PlanTagOf(entry.Tags) is not null
                && SessionStartRules.QueuedOnlyWithPlan(entry.Tags, await roadmap.TagsInUseAsync(cancellationToken).ConfigureAwait(false)) is { } plan)
            {
                throw McpFailure.From(Error.Conflict(
                    "session_start.plan_member",
                    $"This entry belongs to the plan {plan.Trim()}: {SessionStartRules.QueueThePlanAsAWhole}."));
            }

            var target = Choose(Targets(entry.RepoIds ?? []), command.Repository);

            var request = await requests.RequestAsync(entry.Id, target.Repository, target.CloneFolder!, cancellationToken).ConfigureAwait(false);

            return Response.From(request);
        }

        /// <summary>Every repository the entry names that resolves and is not archived, in its order,
        /// each with its clone folder on this machine or null.</summary>
        private List<(string Repository, string? CloneFolder)> Targets(IEnumerable<string> repoIds)
        {
            var registered = clones?.List() ?? [];

            return
            [
                .. repoIds
                    .Select(repositories.Resolve)
                    .OfType<TasksRepositoryRef>()
                    .Where(resolved => !resolved.IsArchived)
                    .DistinctBy(resolved => resolved.Id, StringComparer.OrdinalIgnoreCase)
                    .Select(resolved => (resolved.Id, registered
                        .FirstOrDefault(clone => string.Equals(clone.Repository, resolved.Id, StringComparison.OrdinalIgnoreCase)
                            && !string.IsNullOrWhiteSpace(clone.CloneDirectory))
                        ?.CloneDirectory))
            ];
        }

        private static (string Repository, string? CloneFolder) Choose(List<(string Repository, string? CloneFolder)> targets, string? asked)
        {
            if (targets.Count == 0)
            {
                throw McpFailure.From(Error.Validation("session_start.no_repository", SessionStartRules.NoRepository));
            }

            (string Repository, string? CloneFolder) chosen;

            if (!string.IsNullOrWhiteSpace(asked))
            {
                var named = targets.FindIndex(target => string.Equals(target.Repository, asked.Trim(), StringComparison.OrdinalIgnoreCase));
                if (named < 0)
                {
                    throw McpFailure.From(Error.Validation(
                        "session_start.repository_not_named",
                        $"This prompt does not name {asked.Trim()}. It names {Named(targets)}."));
                }

                chosen = targets[named];
            }
            else if (targets.Count > 1)
            {
                throw McpFailure.From(Error.Validation(
                    "session_start.choose_repository",
                    $"This prompt names several repositories: pass repository as one of {Named(targets)}."));
            }
            else
            {
                chosen = targets[0];
            }

            return string.IsNullOrWhiteSpace(chosen.CloneFolder)
                ? throw McpFailure.From(Error.Validation("session_start.no_clone_folder", SessionStartRules.NoCloneFolder([chosen.Repository])))
                : chosen;
        }

        private static string Named(List<(string Repository, string? CloneFolder)> targets) =>
            string.Join(", ", targets.Select(target => target.Repository));
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Command"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, Response> handler)
    {
        public const string Name = "start_session";

        [McpServerTool(Name = Name, Title = "Start a session for a prompt entry", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
        [Description(
            "Queues a session request for a saved prompt entry, as the Backlog app's Start session action does: a "
            + "dispatcher then starts a Claude session in the repository's clone folder on this machine. Only a prompt "
            + "entry; an entry of a plan is refused, since a plan is queued only as a whole. An entry naming several "
            + "repositories needs repository, one of those it names. Answers the request - the one already open for the "
            + "entry when there is one - with its id, state, repository and place in the queue.")]
        public Task<Response> StartSessionAsync(
            [Description("The entry's id, as a GUID. find_item is how you get one.")]
            Guid id,
            [Description("The repository to start in, as owner/name: one the entry names. Required when it names several.")]
            string? repository = null,
            [Description("Your session id, so this write joins your change set. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(id, repository), cancellationToken);
    }
}
