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
/// <c>devbook_list_contexts</c>: the devbook folders one repository has configured, and whether each is readable now; for the Brain, its one folder.
/// </summary>
public static class ListContexts
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    public sealed record Query(string Repository);

    /// <summary>Answers the query as the tool publishes it, or throws the failure the tool reports.</summary>
    /// <param name="brain">The Brain's folder; null where the host composed no Brain, which then answers unavailable.</param>
    public sealed class Handler(IDevbookFolderSource folders, IRepositoryDirectory repositories, IDevbookPersonalSource? brain = null) : IQueryHandler<Query, KnowledgeContextsPayload>
    {
        public Task<KnowledgeContextsPayload> Handle(Query query, CancellationToken cancellationToken = default) =>
            Task.FromResult(Answer(query));

        private KnowledgeContextsPayload Answer(Query query)
        {
            ArgumentNullException.ThrowIfNull(query);

            var repository = query.Repository;

            if (PersonalScope.Is(repository)) return ChapterAnswers.BrainContexts(brain);

            var scope = RepositoryScope.Resolve(repositories, repository, acceptsBrain: true).ValueOrThrow();

            // Resolve rather than Prepare: this is a catalog, and a call that fetched
            // a branch snapshot per folder would put GitHub in front of the question
            // "what is configured here". An unfetched branch answers unavailable with
            // Pending set, which is news rather than an error.
            var contexts = folders.Folders(scope.Alias)
                .Where(folder => folder.Enabled)
                .Select(folder => Projections.KnowledgeContext(folder, folders.Resolve(folder.Key, scope.Alias)))
                .ToList();

            // The review folders after the sections, as the menu draws their tabs (local
            // ADR 0089 §4), each marked so a session reads it as no area.
            foreach (var path in folders.ReviewFolders(scope.Alias))
            {
                var key = DevbookReviewFolders.Key(path);
                contexts.Add(Projections.KnowledgeContext(DevbookReviewFolders.Setting(path), folders.Resolve(key, scope.Alias), reviewFolder: true));
            }

            return new KnowledgeContextsPayload(scope.Id, scope.Alias, contexts);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the handler as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, KnowledgeContextsPayload> handler)
    {
        public const string Name = "devbook_list_contexts";

        // OpenWorld, unlike every tool outside this class. A repository whose devbook
        // is read from a branch snapshot (local ADR 0089 §3) has no clone to resolve
        // against, and resolving one asks DevbookSnapshotAutoFetch to make sure the
        // branch has been fetched — so this answer depends on GitHub and can set a
        // download going. It never waits on one, which is why it is still Idempotent
        // and ReadOnly; what it is not is closed.
        [McpServerTool(Name = Name, Title = "List a repository's devbook folders", ReadOnly = true, Idempotent = true, OpenWorld = true)]
        [Description(
            "The devbook folders configured for one repository — architecture, domain, technology, design, AI "
            + "adoption, instructions — and whether each one is readable right now. For " + PersonalScope.Value
            + ", the Brain's one folder. Read-only. Formerly list_knowledge_contexts.")]
        public Task<KnowledgeContextsPayload> ListContextsFor(
            [Description(ChapterAnswers.RepositoryDescription)]
            string repository,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(repository), cancellationToken);
    }
}
