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
/// <c>set_devbook_references</c>: replaces the Devbook pages and chapters an entry points at, and
/// answers them resolved. The list sent is the whole list the entry keeps; an empty one clears it.
/// </summary>
/// <remarks>
/// Existence is not checked on write, since a reference outlives a rename of its chapter; a broken
/// reference comes back marked as one in the same answer.
/// </remarks>
public static class SetItemDevbookReferences
{
    [OutsideUnitOfWork("Sets the references through the SetDevbookReferences handler, whose command runs in its own unit of work, then reads the devbook.")]
    public sealed record Command(Guid Id, string Repository, IReadOnlyList<string> References, DateTimeOffset? ExpectedUpdatedAt = null);

    /// <param name="setReferences">The screens' use case that replaces a task's Devbook references.</param>
    /// <param name="repositories">Resolves an <c>owner/name</c> to a known repository; never registers one (local ADR 0093 §4).</param>
    /// <param name="devbookReferences">Resolves an entry's Devbook references in the repository the call names.</param>
    public sealed class Handler(
        ICommandHandler<SetDevbookReferences.Command, Result<SetDevbookReferences.Response>> setReferences,
        IRepositoryDirectory repositories, IDevbookReferenceResolver devbookReferences)
        : ICommandHandler<Command, DevbookReferencesPayload>
    {
        public async Task<DevbookReferencesPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            // Before the write, so an owner/name nobody registered changes nothing.
            var scope = RepositoryScope.Resolve(repositories, command.Repository).ValueOrThrow();

            var saved = await setReferences
                .Handle(new SetDevbookReferences.Command(command.Id, command.References ?? [], command.ExpectedUpdatedAt), cancellationToken)
                .ConfigureAwait(false);

            // What the entry kept, not what was sent: the module drops repeats and
            // normalises spellings, and the answer has to describe the entry.
            return await devbookReferences.ResolvedAsync(saved.ValueOrThrow().Entry, scope, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Command"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, DevbookReferencesPayload> handler)
    {
        public const string Name = "set_devbook_references";

        [McpServerTool(Name = Name, Title = "Set the Devbook references of a backlog entry", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = true)]
        [Description(
            "Replaces the whole list of Devbook pages and chapters one backlog entry points at, and answers the list "
            + "resolved. Send every reference the entry should keep - an empty list clears them; to add one, send the "
            + "current list (list_devbook_references) with it appended. Existence is not checked on write: a reference "
            + "to a page or heading that is not there is kept and comes back with a broken state. A part of a journey "
            + "is referenced as <context>/scenarios.md#<part> and comes back with its run state, as list_devbook_references "
            + "answers it. A note in the person's own Brain is referenced as #brain:<path from the Brain's root>[#heading] "
            + "and comes back with scope #brain.")]
        public Task<DevbookReferencesPayload> SetDevbookReferencesAsync(
            [Description("The entry's id, as a GUID.")]
            Guid id,
            [Description("The repository in owner/name form whose devbook the references are resolved in, e.g. JSdotNet/Backlog.")]
            string repository,
            [Description(
                "Every reference the entry should keep, in order: a repository-relative page path, optionally followed "
                + "by #heading-slug for one chapter, e.g. .devbook/domain/work/domain.task.md#task, or a Brain note as "
                + "#brain:<path>[#heading-slug], e.g. #brain:projects/sync.md. Repeats are dropped; a value with neither a "
                + "folder nor a .md ending, and a #brain: value naming no note, is refused.")]
            string[] references,
            [Description(ToolSupport.SessionIdDescription)]
            string? sessionId = null,
            [Description(ToolSupport.ExpectedUpdatedAtDescription)]
            DateTimeOffset? expectedUpdatedAt = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(id, repository, references ?? [], expectedUpdatedAt), cancellationToken);
    }
}
