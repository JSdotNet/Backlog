using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Tasks;

/// <summary>
/// <c>find_item</c>: the one entry matching exactly one selector, optionally narrowed by status,
/// repository or tag. Never the first of several: two matches are a refusal that lists them.
/// </summary>
/// <remarks>Rules: .devbook/domain/work/context.md#over-mcp</remarks>
public static class FindItem
{
    /// <param name="Id">Selector: the entry's own id.</param>
    /// <param name="RepoId">Selector, with <paramref name="ExternalId"/>: the repository a projection recorded.</param>
    /// <param name="ExternalId">Selector, with <paramref name="RepoId"/>: the linked object's number or key.</param>
    /// <param name="Title">Selector: the entry's whole title.</param>
    /// <param name="Status">Filter: a status token.</param>
    /// <param name="Repository">Filter: an <c>owner/name</c> the entry is filed against.</param>
    /// <param name="Tag">Filter: a tag the entry carries, without its sigil.</param>
    public sealed record Query(
        Guid? Id = null,
        string? RepoId = null,
        string? ExternalId = null,
        string? Title = null,
        string? Status = null,
        string? Repository = null,
        string? Tag = null);

    /// <param name="list">The backlog in rank order, read once.</param>
    /// <param name="repositories">Resolves an <c>owner/name</c> to a known repository; never registers one (local ADR 0093 §4).</param>
    public sealed class Handler(IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>> list, IRepositoryDirectory repositories) : IQueryHandler<Query, EntryRefPayload>
    {
        public async Task<EntryRefPayload> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            var selector = Selector(query.Id, query.RepoId, query.ExternalId, query.Title);
            var wanted = query.Status is null ? null : (EntryStatus?)ToolSupport.ParseStatus(query.Status);

            // Resolved before the backlog is read, so an owner/name nobody registered
            // is the same refusal here as in every other tool rather than an empty
            // list that reads as "no such entry".
            var scope = string.IsNullOrWhiteSpace(query.Repository)
                ? null
                : RepositoryScope.Resolve(repositories, query.Repository).ValueOrThrow();

            var all = await list.Handle(new ListTasks.Query(), cancellationToken).ConfigureAwait(false);

            var matched = all
                .Where(selector)
                .Where(entry => wanted is null || entry.Status == wanted)
                .Where(entry => scope is null
                    || (entry.RepoIds is { } ids && ids.Contains(scope.Id, StringComparer.OrdinalIgnoreCase)))
                .Where(entry => string.IsNullOrWhiteSpace(query.Tag)
                    || entry.Tags.Any(carried => string.Equals(carried.Trim(), query.Tag.Trim(), StringComparison.OrdinalIgnoreCase)))
                .OrderBy(entry => entry.Order)
                .ToList();

            if (matched.Count == 0)
            {
                throw McpFailure.From(Error.NotFound(
                    "item.not_found",
                    "No backlog entry matches that selector and those filters."));
            }

            // Never the first of several. A session asking to move "the entry called
            // Fix the parser" when there are two of them has not said which piece of
            // work it means, and picking one is a guess whose consequence is a status
            // change on somebody else's entry. The candidates come back so the next
            // call can be made by id, which is the one selector that cannot be
            // ambiguous.
            if (matched.Count > 1)
            {
                var candidates = string.Join("; ", matched.Select(entry => $"{entry.Id} {entry.Title}"));

                throw McpFailure.From(Error.Conflict(
                    "item.ambiguous",
                    $"{matched.Count} backlog entries match. Ask again with one of these ids: {candidates}."));
            }

            return ToolSupport.Reference(matched[0]);
        }

        /// <summary>
        /// Exactly one selector, as a predicate over the backlog; a request naming none or two is
        /// refused with the rule spelled out, never resolved by precedence.
        /// </summary>
        /// <remarks>
        /// <paramref name="repoId"/> is compared with the coordinate the projection stored, not resolved
        /// through the directory, so an entry naming a repository the registry has forgotten is still found.
        /// </remarks>
        private static Func<TaskView, bool> Selector(Guid? id, string? repoId, string? externalId, string? title)
        {
            var byId = id is not null;
            var byLink = !string.IsNullOrWhiteSpace(repoId) || !string.IsNullOrWhiteSpace(externalId);
            var byTitle = !string.IsNullOrWhiteSpace(title);

            if (new[] { byId, byLink, byTitle }.Count(given => given) != 1)
            {
                throw McpFailure.From(Error.Validation(
                    "selector.required",
                    "Name exactly one selector: id, or repoId and externalId together, or title."));
            }

            if (byId) return entry => entry.Id == id;

            if (byLink)
            {
                if (string.IsNullOrWhiteSpace(repoId) || string.IsNullOrWhiteSpace(externalId))
                {
                    throw McpFailure.From(Error.Validation(
                        "selector.incomplete",
                        "repoId and externalId are one selector and have to be given together."));
                }

                // Both fields, on one projection. Matching them against the entry
                // separately would find an entry linked to issue 42 in one repository
                // and to something else in the one asked about, and call it a hit.
                return entry => entry.Projections.Any(projection =>
                    string.Equals(projection.RepoId, repoId.Trim(), StringComparison.OrdinalIgnoreCase)
                    && string.Equals(projection.ExternalId, externalId.Trim(), StringComparison.OrdinalIgnoreCase));
            }

            // The whole title, never a substring. A substring that happens to return
            // one row today returns two the day somebody files a longer entry with
            // the same words in it, and the one it would have picked is whichever
            // sorted first. Trimmed and case-insensitive because those are typing,
            // not identity.
            return entry => string.Equals(entry.Title.Trim(), title!.Trim(), StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Query"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, EntryRefPayload> handler)
    {
        public const string Name = "find_item";

        [McpServerTool(Name = Name, Title = "Find one backlog entry", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description(
            "The one backlog entry matching exactly one selector - its id, the repository and number of an external "
            + "object linked to it, or its whole title - optionally narrowed by status, repository or tag. Answers with "
            + "one entry or refuses; it never chooses between two matches. Read-only.")]
        public Task<EntryRefPayload> FindItemAsync(
            [Description("Selector. The entry's own id, as a GUID.")]
            Guid? id = null,
            [Description(
                "Selector, with externalId. The repository an external object was linked under, in owner/name form, "
                + "exactly as the link recorded it.")]
            string? repoId = null,
            [Description("Selector, with repoId. The number or key of the linked object, e.g. an issue number.")]
            string? externalId = null,
            [Description(
                "Selector. The entry's whole title. Matched trimmed and without regard to case, never as a substring.")]
            string? title = null,
            [Description("Optional filter. A status token: draft, ready, in-progress, done or archived.")]
            string? status = null,
            [Description("Optional filter. The repository in owner/name form, e.g. JSdotNet/Backlog.")]
            string? repository = null,
            [Description("Optional filter. A tag the entry carries, without its # sigil.")]
            string? tag = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(id, repoId, externalId, title, status, repository, tag), cancellationToken);
    }
}
