using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Domain.Rules;
using Backlog.Modules.Work.Tasks.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Tasks;

/// <summary>
/// <c>transition</c>: an agent moves an entry along the lifecycle through the task itself, or
/// learns why it stayed. A refusal comes back as a <see cref="Response"/> with the status kept, the
/// legal moves and the refusing rule's id, not as an <see cref="ModelContextProtocol.McpException"/>.
/// </summary>
/// <remarks>Rule: .devbook/domain/work/domain.task.invariants.md#invariant-status-changes-follow-the-lifecycle (local ADR 0093 §5)</remarks>
public static class TransitionItem
{
    /// <param name="Status">The status token asked for.</param>
    /// <param name="ExpectedUpdatedAt">The version the caller read the entry at, or null.</param>
    [OutsideUnitOfWork("Moves the entry through the ChangeTaskStatus handler, whose command runs in its own unit of work.")]
    public sealed record Command(Guid Id, string Status, DateTimeOffset? ExpectedUpdatedAt = null);

    /// <summary>What a requested status change did, or did not do.</summary>
    /// <param name="Status">Where the entry stands now: on a refusal, the status it kept, never the
    /// one asked for.</param>
    /// <param name="Changed">Whether the entry moved; false for a refused move and for a move to the
    /// status it already had, which <paramref name="Refusal"/> tells apart.</param>
    /// <param name="Refusal">Why the move was refused, in words, or null when nothing was refused.</param>
    /// <param name="NextStatuses">Where the entry may go from <paramref name="Status"/>, off the
    /// module's own graph; on every answer, not only a refusal.</param>
    public sealed record Response(
        Guid Id,
        string Status,
        bool Changed,
        string? Refusal,
        IReadOnlyList<string> NextStatuses)
    {
        /// <summary>The id of the rule that refused the move — <c>work.task.status-lifecycle</c> — or
        /// null when nothing was refused.</summary>
        public string? Rule { get; init; }
    }

    /// <param name="versions">The version the store holds of a task, which the move is pinned to.</param>
    /// <param name="get">One task by its id.</param>
    /// <param name="changeStatus">The screens' status move, which moves the task through its aggregate.</param>
    public sealed class Handler(
        IQueryHandler<GetTaskVersion.Query, DateTimeOffset?> versions,
        IQueryHandler<GetTask.Query, TaskView?> get,
        ICommandHandler<ChangeTaskStatus.Command, Result<ChangeTaskStatus.Response>> changeStatus) : ICommandHandler<Command, Response>
    {
        public async Task<Response> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var (entry, version) = await versions.ReadPinnedAsync(get, command.Id, command.ExpectedUpdatedAt, cancellationToken).ConfigureAwait(false);
            var target = ToolSupport.ParseStatus(command.Status);

            // Already there, answered without a call to the task. A repeated request is an answer rather than an error, and
            // the honest answer is "nothing happened": saving would restamp the entry,
            // which is a change every other device would pull, for an edit nobody
            // made. This is what makes the tool idempotent in the sense the hint
            // claims - the second call is a read.
            if (entry.Status == target) return Standing(entry.Id, entry.Status, changed: false, refusal: null);

            // The task decides, not this use case: a move the lifecycle does not draw is
            // refused by the aggregate with the rule's id. The sub-items are left alone.
            // The pane cascades when a person ticks the entry itself; a session moving
            // an entry is saying where the work is, not which steps are done.
            var moved = await changeStatus.Handle(new ChangeTaskStatus.Command(entry.Id, target, version), cancellationToken).ConfigureAwait(false);

            return moved switch
            {
                Ok<ChangeTaskStatus.Response>({ Entry: var result }) => Standing(result.Id, result.Status, changed: true, refusal: null),
                Failure { Error: var error } when error.Code == TaskRules.StatusLifecycle.Id =>
                    Standing(entry.Id, entry.Status, changed: false, error.Message) with { Rule = error.Code },
                Failure { Error: var error } => throw McpFailure.From(error),
            };
        }

        /// <summary>Where an entry stands and where it may go, as the one shape both
        /// halves of the move answer in — so a refusal and a move are the same record
        /// with different values rather than two shapes a caller has to tell apart.</summary>
        private static Response Standing(Guid id, EntryStatus status, bool changed, string? refusal) =>
            new(
                id,
                EnumMap.ToWire(status),
                changed,
                refusal,
                [.. EntryStatusFlow.NextFrom(status).Select(EnumMap.ToWire)]);
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Command"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, Response> handler)
    {
        public const string Name = "transition";

        [McpServerTool(Name = Name, Title = "Move a backlog entry along its lifecycle", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
        [Description(
            "Moves one backlog entry to a status the lifecycle allows from where it stands. A move the lifecycle does "
            + "not draw changes nothing and comes back with the status the entry kept, the moves that were legal and "
            + "the id of the rule that refused it. Sub-items are left alone.")]
        public Task<Response> TransitionAsync(
            [Description("The entry's id, as a GUID.")]
            Guid id,
            [Description("The status to move to: draft, ready, in-progress, done or archived.")]
            string status,
            [Description(ToolSupport.SessionIdDescription)]
            string? sessionId = null,
            [Description(ToolSupport.ExpectedUpdatedAtDescription)]
            DateTimeOffset? expectedUpdatedAt = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(id, status, expectedUpdatedAt), cancellationToken);
    }
}
