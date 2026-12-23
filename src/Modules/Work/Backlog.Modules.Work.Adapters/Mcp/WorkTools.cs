using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.Services;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Adapters.Mcp;

/// <summary>
/// The work a session asks about: the backlog, and the items one import plan produced. Both
/// read-only; the writes are <see cref="TrackerTools"/>'s.
/// </summary>
/// <remarks>
/// An instance per call: <c>ITaskItems</c> is registered scoped and the SDK constructs this class
/// out of the request's own scope, so the host leaves <c>McpServerOptions.ScopeRequests</c> alone.
/// Every narrowing happens in memory: <see cref="ITaskItems"/> has one read, in rank order.
/// </remarks>
[McpServerToolType]
public sealed class WorkTools(ITaskItems entries, IRepositoryDirectory repositories)
{
    internal const string ListEntries = "list_entries";
    internal const string GetPlanItems = "get_plan_items";

    private const string StatusDescription =
        "Optional filter. The statuses to keep: draft, ready, in-progress, done or archived. Omitted, every "
        + "entry comes back, finished ones included, which can be more than a session can read.";

    private const string IncludeBodyDescription =
        "Whether each entry carries its body, the text under its title. Off by default, and the body is then "
        + "absent from the answer, not empty; read_item reads one entry's text.";

    [McpServerTool(Name = ListEntries, Title = "List backlog entries", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("The backlog entries filed against one repository, in rank order, without their bodies unless includeBody asks. Read-only.")]
    public async Task<EntryListPayload> ListEntriesAsync(
        [Description("The repository in owner/name form, e.g. JSdotNet/Backlog — the git remote of the checkout you are working in.")]
        string repository,
        [Description(StatusDescription)]
        string[]? status = null,
        [Description(IncludeBodyDescription)]
        bool includeBody = false,
        CancellationToken cancellationToken = default)
    {
        var scope = RepositoryScope.Resolve(repositories, repository).ValueOrThrow();
        var wanted = Statuses(status);

        var all = await entries.ListAsync(cancellationToken).ConfigureAwait(false);

        // RepoIds hold `owner/name` ids and not aliases — the value an entry has
        // stored since the alias became a renameable label — so this matches the
        // resolved Id. Matched without regard to case for the same reason the
        // directory resolves that way: GitHub is case-preserving, not
        // case-sensitive, and an entry filed before a casing change is the same
        // entry.
        var filtered = all
            .Where(entry => entry.RepoIds is { } ids
                && ids.Contains(scope.Id, StringComparer.OrdinalIgnoreCase))
            .Where(entry => wanted.Count == 0 || wanted.Contains(entry.Status))
            .OrderBy(entry => entry.Order)
            .Select(entry => Projections.Entry(entry, includeBody))
            .ToList();

        return new EntryListPayload(scope.Id, scope.Alias, filtered.Count, filtered);
    }

    [McpServerTool(Name = GetPlanItems, Title = "Get the items of an import plan", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("The backlog entries of one import plan, in rank order, whichever repository they are filed against: the ones the import produced and the ones filed under the plan tag since. Without their bodies unless includeBody asks. Read-only.")]
    public async Task<PlanItemsPayload> GetPlanItemsAsync(
        [Description("The plan tag exactly as the entries carry it, sigil included, e.g. +backlog-mcp-server.")]
        string planId,
        [Description(StatusDescription)]
        string[]? status = null,
        [Description(IncludeBodyDescription)]
        bool includeBody = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(planId))
        {
            throw McpFailure.From(Error.Validation(
                "plan.required",
                "A plan id is required — the plan tag the entries carry, sigil and all."));
        }

        var wanted = Statuses(status);

        var all = await entries.ListAsync(cancellationToken).ConfigureAwait(false);

        // Ordinal, and the caller's value used exactly as it arrived. The stored
        // value carries the plan tag's `+` sigil (ImportPlanCommand.SharedTag),
        // so a tool that stripped or added one would answer for a plan nobody
        // named — and a case-insensitive match would merge two tags the grammar
        // keeps apart.
        //
        // An entry with no plan id belongs to the plan whose tag it carries: only
        // an import sets the id, so a follow-up filed under the tag by create_item
        // or typed in the pane has none and is the plan's all the same. Read here
        // rather than written there, so the entries filed before this need no
        // backfill. An entry an import filed under another plan stays that plan's.
        var filtered = all
            .Where(entry => entry.ImportPlanId is { } owner
                ? string.Equals(owner, planId, StringComparison.Ordinal)
                : entry.Tags.Contains(planId, StringComparer.Ordinal))
            .Where(entry => wanted.Count == 0 || wanted.Contains(entry.Status))
            .OrderBy(entry => entry.Order)
            .Select(entry => Projections.Entry(entry, includeBody))
            .ToList();

        return new PlanItemsPayload(planId, filtered.Count, filtered);
    }

    /// <summary>The statuses named; empty when none was, which keeps every entry.</summary>
    private static HashSet<EntryStatus> Statuses(string[]? status) =>
        [.. (status ?? []).Select(TrackerTools.ParseStatus)];
}
