using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Tasks;

/// <summary>
/// <c>list_devbook_references</c>: the Devbook pages and chapters an entry points at, each resolved
/// against the repository's devbook as it stands now.
/// </summary>
public static class ListItemDevbookReferences
{
    public sealed record Query(Guid Id, string Repository);

    /// <param name="get">One task by its id.</param>
    /// <param name="repositories">Resolves an <c>owner/name</c> to a known repository; never registers one (local ADR 0093 §4).</param>
    /// <param name="devbookReferences">Resolves an entry's Devbook references in the repository the call names.</param>
    public sealed class Handler(IQueryHandler<GetTask.Query, TaskView?> get, IRepositoryDirectory repositories, IDevbookReferenceResolver devbookReferences)
        : IQueryHandler<Query, DevbookReferencesPayload>
    {
        public async Task<DevbookReferencesPayload> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            var scope = RepositoryScope.Resolve(repositories, query.Repository).ValueOrThrow();
            var entry = await get.RequireAsync(query.Id, cancellationToken).ConfigureAwait(false);

            return await devbookReferences.ResolvedAsync(entry, scope, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Query"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, DevbookReferencesPayload> handler)
    {
        public const string Name = "list_devbook_references";

        [McpServerTool(Name = Name, Title = "List the Devbook references of a backlog entry", ReadOnly = true, Idempotent = true, OpenWorld = true)]
        [Description(
            "The Devbook pages and chapters one backlog entry points at, each resolved against the repository's "
            + "devbook as it stands now: chapter or page when found, with its title and the chapter's status; "
            + "unknown-heading, unknown-page or outside-devbook when the link is broken - a chapter renamed since, "
            + "a page that is gone, a path under no devbook folder; unverified when the devbook could not be read. "
            + "A reference to a journey part (scenarios.md#<part>), a whole journey (scenarios.md#<journey>), a whole "
            + "scenarios file, or a requirement whose "
            + "Proved by: lines name parts carries parts: each part's run state (passed, failed, stale, never-run) and "
            + "last run; acceptance counts them and says proved when every part passed on a current signature. "
            + "Proved never changes the entry's status. A reference written #brain:<path>[#heading] is a note in the "
            + "person's own Brain, never looked up in the repository: it carries scope #brain and path, the note's path "
            + "from the Brain's root - read it with devbook_read_chapter, repository #brain and that path as chapterPath; "
            + "page or chapter when this device's Brain holds it, unknown-page or unknown-heading when it does not, "
            + "unverified where no Brain is readable here. Read-only.")]
        public Task<DevbookReferencesPayload> ListDevbookReferencesAsync(
            [Description("The entry's id, as a GUID.")]
            Guid id,
            [Description("The repository in owner/name form whose devbook the references are resolved in, e.g. JSdotNet/Backlog.")]
            string repository,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(id, repository), cancellationToken);
    }
}
