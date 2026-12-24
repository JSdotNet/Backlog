using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Devbook.Mcp;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Devbook;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Devbook;

/// <summary>
/// <c>devbook_get_state</c> (<c>devbook.decision@1</c>): the workflow state Backlog keeps for one devbook subject.
/// </summary>
public static class GetDecisionState
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    public sealed record Query(string Repository, DevbookSubjectArgument Subject);

    /// <summary>Answers the query as the tool publishes it, or throws the failure the tool reports.</summary>
    public sealed class Handler(IDevbookSubjectStateStore subjects, IRepositoryDirectory repositories, IDevbookFolderSource folders) : IQueryHandler<Query, DevbookStatePayload>
    {
        public Task<DevbookStatePayload> Handle(Query query, CancellationToken cancellationToken = default) =>
            Task.FromResult(Answer(query));

        private DevbookStatePayload Answer(Query query)
        {
            ArgumentNullException.ThrowIfNull(query);

            var repository = query.Repository;
            var subject = query.Subject;
            var notes = new DecisionNotes(folders, repositories);

            var scope = notes.Scope(repository, writes: false);

            return notes.TryName(scope, subject, out var named, out var refused)
                ? DevbookStatePayload.Of(named, subjects.Get(scope.Alias, named))
                : refused;
        }
    }

    /// <summary>The MCP tool: hands its arguments to the handler as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, DevbookStatePayload> handler)
    {
        public const string Name = "devbook_get_state";

        // Closed: the state is Backlog's own store and nothing on this path can reach
        // GitHub.
        [McpServerTool(Name = Name, Title = "Read a devbook subject's workflow state", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description(
            "The workflow state Backlog keeps for one devbook subject (devbook.decision@1): { state }, null when none is "
            + "kept; for a proposal also approval and acceptance, each { by, at, fingerprint } or null. A decision whose "
            + "fingerprint differs from the change's current one has lapsed. A subject the contract cannot name answers "
            + "{ refused: bad-state, message }. Read-only.")]
        public Task<DevbookStatePayload> GetStateOf(
            [Description(DecisionNotes.RepositoryDescription)]
            string repository,
            [Description(DecisionNotes.SubjectDescription)]
            DevbookSubjectArgument subject,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(repository, subject), cancellationToken);
    }
}
