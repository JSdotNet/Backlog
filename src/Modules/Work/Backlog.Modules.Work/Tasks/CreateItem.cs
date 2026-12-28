using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Tasks;

/// <summary>
/// <c>create_item</c>: files a new entry from a block of entry markdown; a block with no title
/// comes back as the module's own validation error. <see cref="Command.Repository"/> is a default,
/// not an override: it reaches only an entry whose own text names no <c>repo:</c>.
/// </summary>
/// <remarks>The text is the only shape of an entry, so no field parameters (local ADR 0096).</remarks>
public static class CreateItem
{
    [OutsideUnitOfWork("Counts the backlog, then saves the entry through the SaveTaskFromText handler, whose command runs in its own unit of work.")]
    public sealed record Command(string RawText, string? Repository = null);

    /// <param name="count">How many tasks the backlog holds: the new one is appended after them.</param>
    /// <param name="save">The text save, through which the write goes as entry text (local ADR 0096).</param>
    /// <param name="repositories">Resolves an <c>owner/name</c> to a known repository; never registers one (local ADR 0093 §4).</param>
    public sealed class Handler(
        IQueryHandler<CountTasks.Query, int> count,
        ICommandHandler<SaveTaskFromText.Command, Result<SaveTaskFromText.Response>> save,
        IRepositoryDirectory repositories) : ICommandHandler<Command, EntryRefPayload>
    {
        public async Task<EntryRefPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var text = command.RawText ?? string.Empty;

            // Refused before anything is resolved or counted, the way Import refuses
            // before resolution. The grammar reads a bare-token line as prose, so saving
            // it would file the entry without its plan tag, id or type and with no word
            // said; a session can retry in one step with the rewrite.
            if (EntryTextParser.BareMetadataLine(text) is { } rewrite)
            {
                throw McpFailure.From(Error.Validation(
                    TaskEntryErrorCodes.MetadataLineNotBackticked,
                    "The line after the title is a metadata line written without backticks, so it would be saved as "
                    + "prose and the entry would lose its type, status, plan tag and id. Wrap every token in its own "
                    + $"backticks and send it again: {rewrite}"));
            }

            var scope = string.IsNullOrWhiteSpace(command.Repository)
                ? null
                : RepositoryScope.Resolve(repositories, command.Repository).ValueOrThrow();

            var order = await count.Handle(new CountTasks.Query(), cancellationToken).ConfigureAwait(false);

            if (scope is not null && (EntryTextParser.Parse(text).RepoIds ?? []).Count == 0)
            {
                text = EntryTextParser.WithRepoIds(text, [scope.Id]);
            }

            // The count and not the highest order plus one. Order is a rank the pane
            // rewrites wholesale on a drag, so what "append" means is "after
            // everything currently listed" - and a new entry the person has not
            // ranked belongs at the bottom, not wherever an old gap in the numbering
            // happens to put it.
            var saved = await save
                .Handle(new SaveTaskFromText.Command(null, text, order), cancellationToken)
                .ConfigureAwait(false);

            return ToolSupport.Reference(saved.ValueOrThrow().Entry);
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Command"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, EntryRefPayload> handler)
    {
        public const string Name = "create_item";

        [McpServerTool(Name = Name, Title = "Create a backlog entry", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
        [Description(
            "Files a new backlog entry from a block of entry markdown - a `# Title` line, an optional metadata line of "
            + "`task` `*high` `!ready` tokens, prose, and `##` headings for steps. Every metadata token is wrapped in "
            + "its own backticks; a line of bare tokens is refused, since it would be saved as prose. A plan entry "
            + "carries its plan tag on the metadata line as `+plan` and names its plan item with `id:<slug>`. "
            + "A new step of a plan that is already imported goes through import_plan, with the whole document; a "
            + "follow-up to the plan is filed here with the plan's tag and no `id:`. "
            + "Appended to the end of the backlog. Not idempotent: calling it twice files two entries.")]
        public Task<EntryRefPayload> CreateItemAsync(
            [Description(
                "The entry as markdown, starting with a `# Title` line, then optionally a metadata line whose tokens are "
                + "each in backticks, e.g. `prompt` `!ready` `+plan` `id:<slug>` `effort:3` - the plan tag as `+plan`, "
                + "the plan item as `id:<slug>`.")]
            string rawText,
            [Description(
                "Optional. The repository in owner/name form to file it against, applied only when the text names no "
                + "`repo:` token of its own.")]
            string? repository = null,
            [Description(ToolSupport.SessionIdDescription)]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(rawText, repository), cancellationToken);
    }
}
