using System.ComponentModel;
using System.Text.Json.Nodes;

using Backlog.Modules.Factory.Mcp;
using Backlog.Modules.Factory.Sequencing;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Factory;

/// <summary>
/// <c>get_configuration</c> (<c>delivery.sequencer@1</c>): the factory configuration a repository commits, at a commit, with the person's level merged in.
/// A thin door onto the sequencer: a refusal there reaches the caller with its code.
/// </summary>
/// <remarks>Rule: local ADR 0094 §25 and §26</remarks>
public static class GetConfiguration
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    public sealed record Query(string Repository, string? Commit = null);

    /// <summary>Answers the query as the tool publishes it, or throws the refusal the tool reports.</summary>
    public sealed class Handler(FactorySequencing sequencing, SequencerRepositories repositories) : IQueryHandler<Query, JsonObject>
    {
        public Task<JsonObject> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            // The operation's optional entryId is not declared: the configuration is per repository
            // (local ADR 0094 §25), and an argument the schema does not name is left unbound.
            if (repositories.Resolve(query.Repository) is not { } resolved) return Task.FromResult(new JsonObject { ["none"] = true });

            return SequencerCalls.Guard(() => sequencing.GetConfigurationAsync(resolved.Alias, query.Commit, cancellationToken));
        }
    }

    /// <summary>The MCP tool: hands its arguments to the handler as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, JsonObject> handler)
    {
        public const string Name = "get_configuration";

        [McpServerTool(Name = Name, Title = "Read a repository's factory configuration", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
        [Description(
            "The factory configuration a repository commits in .devbook/factory.json at a commit (delivery.sequencer@1): the "
            + "file as committed — start, entry, lanes, ship, autonomy — with configuration: \".devbook/factory.json\", version: "
            + "the commit, and autonomy.level, the person's level, merged into the file's autonomy. Pass both to start_run. "
            + "{ none: true } where that commit holds no file, or Backlog cannot read it: the run follows the built-in order. "
            + "A file that trips a refusal of the contract is refused with its codes — a committed level is shape. The "
            + "configuration is per repository, so an entry never changes the answer. Read-only: nothing here changes a level.")]
        public Task<JsonObject> ReadConfiguration(
            [Description("The repository, as owner/name.")]
            string repository,
            [Description("Optional. The commit to read the file at, as a full or abbreviated sha — the run's worktree HEAD. Omitted, the tip Backlog reads: the clone's HEAD, else the default branch.")]
            string? commit = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(repository, commit), cancellationToken);
    }
}
