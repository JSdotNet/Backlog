using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Tasks;

/// <summary>
/// <c>comment</c>: appends a dated line to an entry's own prose, leaving its sub-items where they
/// are, and records a usage event on the entry once the save has succeeded.
/// </summary>
/// <remarks>Term: .devbook/domain/work/domain.task.md#usage-event</remarks>
public static class CommentOnItem
{
    /// <summary>
    /// What a comment records in the entry's usage history.
    /// <para>
    /// A constant rather than a literal at the call site, and the same shape
    /// <c>TasksCopilotCli.UsageAction</c> uses: usage actions are read back as a
    /// set, so a value spelled at its only call site is a value that becomes two
    /// values the day a second caller appears.
    /// </para>
    /// </summary>
    internal const string UsageAction = "mcp-comment";

    [OutsideUnitOfWork("Writes the comment and then its usage event through the Tasks port, each in its own unit of work.")]
    public sealed record Command(Guid Id, string Text, DateTimeOffset? ExpectedUpdatedAt = null);

    /// <summary>
    /// A note left on an entry, and the sub-items that survived it.
    /// </summary>
    /// <param name="SubItems">How many the entry has now. Reported because the
    /// failure this tool's construction guards against — rewriting the entry's own
    /// prose and taking its steps with it — is invisible in a success message, and
    /// a session that appended one line has a right to see that it cost nothing.</param>
    public sealed record Response(Guid Id, string Title, string Status, int SubItems);

    /// <param name="entries">The Tasks port and its one comment rule.</param>
    /// <param name="clock">Dates the comment; null for <see cref="TimeProvider.System"/>.</param>
    public sealed class Handler(ITaskItems entries, TimeProvider? clock = null) : ICommandHandler<Command, Response>
    {
        private readonly TimeProvider _clock = clock ?? TimeProvider.System;

        public async Task<Response> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            // Pinned to the version read before the comment rule reads the entry, so a
            // save landing in between refuses the comment rather than being rebuilt over.
            var version = command.ExpectedUpdatedAt
                ?? await entries.GetUpdatedAtAsync(command.Id, cancellationToken).ConfigureAwait(false);

            // Written through the one comment rule Tasks publishes.
            var commented = await entries
                .CommentAsync(command.Id, command.Text, DateOnly.FromDateTime(_clock.GetLocalNow().DateTime), UsageAction, version, cancellationToken)
                .ConfigureAwait(false);

            var result = commented.ValueOrThrow();

            return new Response(
                result.Id,
                result.Title,
                EnumMap.ToWire(result.Status),
                result.TotalSubItems);
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Command"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, Response> handler)
    {
        public const string Name = "comment";

        [McpServerTool(Name = Name, Title = "Comment on a backlog entry", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
        [Description(
            "Appends a dated line to one backlog entry's notes and records that the entry was used. Sub-items and "
            + "everything already written are kept. Calling it twice leaves two lines.")]
        public Task<Response> CommentAsync(
            [Description("The entry's id, as a GUID.")]
            Guid id,
            [Description(
                "What to record, as prose. It is dated for you. It may run to several lines, but no line may be a "
                + "markdown heading, a `- [ ]` checklist item or a ``` fence - those are how the entry's own structure "
                + "is written, and a comment carrying one is refused rather than allowed to rewrite the entry.")]
            string text,
            [Description(ToolSupport.SessionIdDescription)]
            string? sessionId = null,
            [Description(ToolSupport.ExpectedUpdatedAtDescription)]
            DateTimeOffset? expectedUpdatedAt = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(id, text, expectedUpdatedAt), cancellationToken);
    }
}
