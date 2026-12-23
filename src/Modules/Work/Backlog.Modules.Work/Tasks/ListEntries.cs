using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Tasks;

/// <summary>
/// <c>list_entries</c>: the backlog entries filed against one repository, in rank order. Every
/// narrowing happens in memory: the read port's list is the one read, in rank order.
/// </summary>
public static class ListEntries
{
    /// <param name="Repository">The <c>owner/name</c> to list.</param>
    /// <param name="Statuses">The statuses to keep, in any spelling the wire accepts; null or empty keeps every entry.</param>
    /// <param name="IncludeBody">Whether each entry carries its body.</param>
    public sealed record Query(string Repository, IReadOnlyList<string>? Statuses = null, bool IncludeBody = false);

    /// <summary>The entries filed against one repository, in rank order.</summary>
    public sealed record Response(string Repository, string RepositoryAlias, int Count, IReadOnlyList<EntryPayload> Entries);

    /// <param name="reads">The backlog in rank order.</param>
    /// <param name="repositories">Resolves an <c>owner/name</c> to a known repository; never registers one (local ADR 0093 §4).</param>
    public sealed class Handler(ITaskReads reads, IRepositoryDirectory repositories) : IQueryHandler<Query, Response>
    {
        public async Task<Response> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            var scope = RepositoryScope.Resolve(repositories, query.Repository).ValueOrThrow();

            var wanted = ToolSupport.ParseStatuses(query.Statuses);

            var all = await reads.ListAsync(cancellationToken).ConfigureAwait(false);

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
                .Select(entry => Projections.Entry(entry, query.IncludeBody))
                .ToList();

            return new Response(scope.Id, scope.Alias, filtered.Count, filtered);
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Query"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, Response> handler)
    {
        public const string Name = "list_entries";

        [McpServerTool(Name = Name, Title = "List backlog entries", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description("The backlog entries filed against one repository, in rank order, without their bodies unless includeBody asks. Read-only.")]
        public Task<Response> ListEntriesAsync(
            [Description("The repository in owner/name form, e.g. JSdotNet/Backlog — the git remote of the checkout you are working in.")]
            string repository,
            [Description(ToolSupport.StatusFilterDescription)]
            string[]? status = null,
            [Description(ToolSupport.IncludeBodyDescription)]
            bool includeBody = false,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(repository, status, includeBody), cancellationToken);
    }
}
