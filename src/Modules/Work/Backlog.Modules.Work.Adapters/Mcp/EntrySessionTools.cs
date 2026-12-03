using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.SharedKernel.Results;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Adapters.Mcp;

/// <summary>
/// <c>start_session</c>: the Start session action of a backlog entry (local ADR 0038 §1), for the
/// herdr mods' grant alone (<c>herdr:mods</c>, local ADR 0058 §4). It queues a session request
/// on the same terms the Tasks pane's action does, and nothing a dispatcher could not have been
/// handed by a click.
/// <para>
/// <b>The action's rules are <see cref="SessionStartRules"/>'s</b>, the same functions the pane's
/// offer (<c>SessionStartOffer</c>) decides by: only a saved <c>prompt</c> entry starts a session;
/// an entry whose plan tag a roadmap item carries is refused, because a plan is queued only as a
/// whole (local ADR 0072 §4) — a <c>+tag</c> no roadmap item carries names no plan; the entry's
/// repositories are resolved through <see cref="IRepositoryDirectory"/>, an archived one left
/// out, and the session starts only in one whose clone folder this machine has
/// (<see cref="IRegisteredClones"/>); an entry naming several asks which, so a call without
/// <c>repository</c> is refused naming them.
/// </para>
/// <para>
/// <b>Behind <c>session-requests</c></b>, the key that gates the Start session action, and
/// refused as not available while <see cref="IEntrySessionRequests.IsOffered"/> is false — a host
/// that composed no queue.
/// </para>
/// <para>
/// <b>An instance per call</b>: <see cref="ITaskItems"/> is registered scoped, and the SDK builds
/// this class out of the request's own scope. Nothing here may be held on a singleton.
/// </para>
/// </summary>
/// <param name="entries">The Tasks port, read for the entry.</param>
/// <param name="repositories">Where an entry's <c>owner/name</c> becomes a repository this
/// product knows. Resolved, never registered (ADR 0012 §4).</param>
/// <param name="requests">The Start session action's port over the Sessions queue.</param>
/// <param name="roadmap">The roadmap's plan tags, read for whether the entry's plan tag names a
/// plan.</param>
/// <param name="clones">The clones registered on this machine, read for each repository's clone
/// folder; null where the host composed none, and then no repository has one.</param>
[McpServerToolType]
public sealed class EntrySessionTools(
    ITaskItems entries,
    IRepositoryDirectory repositories,
    IEntrySessionRequests requests,
    IRoadmapTagSource roadmap,
    IRegisteredClones? clones = null)
{
    internal const string StartSession = "start_session";

    [McpServerTool(Name = StartSession, Title = "Start a session for a prompt entry", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
    [Description(
        "Queues a session request for a saved prompt entry, as the Backlog app's Start session action does: a "
        + "dispatcher then starts a Claude session in the repository's clone folder on this machine. Only a prompt "
        + "entry; an entry of a plan is refused, since a plan is queued only as a whole. An entry naming several "
        + "repositories needs repository, one of those it names. Answers the request - the one already open for the "
        + "entry when there is one - with its id, state, repository and place in the queue.")]
    public async Task<EntrySessionRequestPayload> StartSessionAsync(
        [Description("The entry's id, as a GUID. find_item is how you get one.")]
        Guid id,
        [Description("The repository to start in, as owner/name: one the entry names. Required when it names several.")]
        string? repository = null,
        [Description("Your session id, so this write joins your change set. Optional.")]
        string? sessionId = null,
        CancellationToken cancellationToken = default)
    {
        if (!requests.IsOffered)
        {
            throw McpFailure.From(Error.Conflict(
                "session_start.not_available",
                "Starting a session is not available here: the session queue is switched off or not composed."));
        }

        var entry = await entries.GetAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw McpFailure.From(Error.NotFound("item.not_found", $"No backlog entry has the id '{id}'."));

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

        var target = Choose(Targets(entry.RepoIds ?? []), repository);

        var request = await requests.RequestAsync(entry.Id, target.Repository, target.CloneFolder!, cancellationToken).ConfigureAwait(false);

        return EntrySessionRequestPayload.From(request);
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

/// <summary>What <c>start_session</c> answers: the entry's open session request.</summary>
/// <param name="Id">The request's id.</param>
/// <param name="State">requested, claimed or started.</param>
/// <param name="Repository">The repository it asks for, as <c>owner/name</c>.</param>
/// <param name="RequestedAt">When it was asked for.</param>
/// <param name="Position">Its place among the Requested requests, 0 for the one a dispatcher is
/// handed next; null once claimed.</param>
public sealed record EntrySessionRequestPayload(Guid Id, string State, string Repository, DateTimeOffset RequestedAt, int? Position)
{
    internal static EntrySessionRequestPayload From(EntrySessionRequest request) =>
        new(request.Id, request.State.ToString().ToLowerInvariant(), request.Repository, request.RequestedAt, request.QueuePosition);
}
