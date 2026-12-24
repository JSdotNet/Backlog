using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Brain.Contracts;
using Backlog.Modules.Brain.Mcp;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Brain;

/// <summary>
/// <c>capture_note</c>: a new note in the Brain's inbox area through <see cref="IBrainNoteWriter"/>, which never
/// opens an existing file (local ADR 0100 §6).
/// </summary>
/// <remarks>Rule: .devbook/domain/brain/features.md#mcp-brain-scope. Always listed: the Brain has no switch of its own.</remarks>
public static class CaptureNote
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    [OutsideUnitOfWork(BrainUseCases.AFileNoTransactionHolds)]
    public sealed record Command(string Title, string? Body = null, string? SessionId = null);

    /// <summary>Writes the note and answers its path, or refuses in the writer's own words.</summary>
    /// <param name="writer">The note writer; null where the host composed no Brain, and then the tool refuses.</param>
    public sealed class Handler(IBrainNoteWriter? writer = null) : ICommandHandler<Command, CapturedNotePayload>
    {
        public async Task<CapturedNotePayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            if (writer is null)
            {
                throw McpFailure.From(Error.NotFound("brain.unavailable", BrainMcpTools.NoBrainHere));
            }

            // Manual: BrainNoteSource names the pane's Capture and an assistant's
            // capture tool as one source, because both are somebody deciding to write
            // a note rather than a note arriving from somewhere else.
            var written = await BrainNoteFiles
                .WriteNowAsync(
                    nameof(CaptureNote),
                    token => writer.WriteAsync(new BrainNoteDraft(command.Title, command.Body, BrainNoteSource.Manual), token),
                    cancellationToken)
                .ConfigureAwait(false);

            // In the writer's own words: a blank title, no Brain set, a folder that
            // cannot be written are each something the person can fix, and the
            // writer already says how. Checked here rather than before the call, so
            // the guard on the text stays the one the pane's Capture meets.
            if (written.RelativePath is not { } path)
            {
                throw McpFailure.From(Error.Validation(
                    "brain.capture_refused",
                    written.Error ?? "The note was not written."));
            }

            return new CapturedNotePayload(path, BrainNoteText.TitleOf(command.Title) ?? command.Title);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, CapturedNotePayload> handler)
    {
        public const string Name = "capture_note";

        // A write, and neither idempotent nor destructive. Not idempotent because a
        // second call with the same title is a second note — the writer never
        // overwrites, it takes the next free name — so a client must not retry one
        // that may have landed. Not destructive for the same reason: nothing that was
        // there is changed. Closed, because the Brain is a folder on this machine and
        // nothing on this path can reach GitHub.
        [McpServerTool(
            Name = Name,
            Title = "Capture a note into the Brain",
            ReadOnly = false,
            Idempotent = false,
            Destructive = false,
            OpenWorld = false)]
        [Description(
            "Writes a new note into the Brain's inbox area — the person's own notes outside every repository — with the "
            + "title as its heading and the body below it, as the app's own Capture does. Never overwrites: a title whose "
            + "file name is taken gets the next free one, so calling this twice writes two notes. Answers the note's path "
            + "from the Brain's root, which devbook_read_chapter takes under " + BrainNoteAddress.Scope + ". For an action "
            + "the person still has to clarify, use the Inbox's capture_to_inbox instead.")]
        public Task<CapturedNotePayload> CaptureNoteAsync(
            [Description("The note's title: one line, which is also what its file name is made from.")]
            string title,
            [Description("The note's body, in Markdown. Optional. A line that would become a heading or a fence is kept as text.")]
            string? body = null,
            [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(title, body, sessionId), cancellationToken);
    }
}
