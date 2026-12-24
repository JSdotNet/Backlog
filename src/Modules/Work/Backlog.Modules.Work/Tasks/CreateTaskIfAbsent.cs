using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The handler of <c>CreateTaskIfAbsent</c>, whose request and response <c>Work.Contracts</c> publishes (local ADR 0085 §6, §7). Answers <see langword="true"/> when this call created the task, and
/// <see langword="false"/> when a task with the id was already held, live or deleted, and nothing
/// was written. The text is refused on the terms an ordinary create refuses it.</summary>
public sealed class CreateTaskIfAbsentHandler(ITaskRepository entries, IRepositoryDirectory repositories, TimeProvider? clock = null)
    : ICommandHandler<CreateTaskIfAbsent.Command, Result<CreateTaskIfAbsent.Response>>
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    /// <summary>The refusal of an ordinary create with no title, by the same code.</summary>
    public static readonly Error NeedsTitle = Error.Validation(
        "entry.needs_title",
        "An entry needs a title line before it can be saved.");

    /// <summary>The refusal of an ordinary create of a <c>plan</c> entry, by the same code: a
    /// roadmap item comes in through Import alone (ADR 0096 §4).</summary>
    public static readonly Error PlanBelongsToImport = Error.Validation(
        TaskEntryErrorCodes.PlanBelongsToImport,
        "A `plan` entry is a roadmap item, not a task — bring it in through Import.");

    public Task<Result<CreateTaskIfAbsent.Response>> Handle(CreateTaskIfAbsent.Command command, CancellationToken cancellationToken = default) =>
        StaleWriteRefusal.Run(() => HandleCore(command, cancellationToken));

    private async Task<Result<CreateTaskIfAbsent.Response>> HandleCore(CreateTaskIfAbsent.Command command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var parsed = EntryTextParser.Parse(command.RawText);
        if (parsed.Kind == EntryKind.Plan) return PlanBelongsToImport;
        if (string.IsNullOrWhiteSpace(parsed.Title)) return NeedsTitle;

        // The read that sees a tombstone: a deleted task under the id is held, not absent.
        if (await entries.GetIncludingDeletedAsync(command.Id, cancellationToken).ConfigureAwait(false) is not null) return new CreateTaskIfAbsent.Response(Created: false);

        // Resolved and never registered, as an ordinary text save does it.
        if ((parsed.RepoIds?.Count ?? 0) > 0)
            parsed = parsed with { RepoIds = new RepositoryIdResolver(repositories).Resolve(parsed.RepoIds) };

        var entry = TaskEntryFields.CreateFrom(parsed, command.Order, _clock, id: command.Id);
        await entries.SaveAsync(entry, cancellationToken).ConfigureAwait(false);

        return new CreateTaskIfAbsent.Response(Created: true);
    }
}
