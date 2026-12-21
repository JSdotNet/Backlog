using System.ComponentModel;

using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Repositories;

/// <summary>
/// <c>list_repositories</c>: Backlog's repositories for the herdr New session view (local ADR 0093
/// §11) — each configured repository's owner/name, alias, local clone folder and archived flag, in
/// the registry's order, and never a token or an account, which the grant that reads it must not
/// see.
/// </summary>
public static class ListRepositories
{
    /// <summary>Every configured repository; the tool takes no argument.</summary>
    public sealed record Query;

    /// <summary>The answer of <c>list_repositories</c>.</summary>
    /// <param name="Repositories">Every configured repository, in the registry's order.</param>
    public sealed record Response(IReadOnlyList<Repository> Repositories);

    /// <summary>One configured repository, as <c>list_repositories</c> answers it: these four fields
    /// and nothing else.</summary>
    /// <param name="FullName">The repository as owner/name.</param>
    /// <param name="Alias">The short name Backlog shows it under.</param>
    /// <param name="CloneDirectory">The local clone folder, or null when none is set.</param>
    /// <param name="Archived">Whether the repository is archived in Backlog.</param>
    public sealed record Repository(string FullName, string Alias, string? CloneDirectory, bool Archived);

    /// <summary>Reads the registry's rows through <see cref="IRepositoryReads"/>.</summary>
    internal sealed class Handler(IRepositoryReads reads) : IQueryHandler<Query, Response>
    {
        public Task<Response> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);
            return Task.FromResult(new Response(reads.ListRepositories()));
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Query"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, Response> handler)
    {
        public const string Name = "list_repositories";

        [McpServerTool(Name = Name, Title = "List Backlog's repositories", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description(
            "The repositories configured in Backlog, in the order Settings lists them: each one's owner/name, its alias, "
            + "the local clone folder (null when none is set) and whether it is archived. Read-only.")]
        public Task<Response> ListRepositoriesAsync(CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(), cancellationToken);
    }
}
