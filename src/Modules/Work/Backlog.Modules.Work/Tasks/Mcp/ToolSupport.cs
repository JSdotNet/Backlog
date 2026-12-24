using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks.Mcp;

/// <summary>
/// What the handlers of the tracker's tool use cases share: one read of one entry, the read a
/// write is pinned to, the save of a rebuilt text, the status token, and an entry's Devbook
/// references resolved. Each answers a refusal as the <see cref="ModelContextProtocol.McpException"/>
/// a session reads, as the tools always did.
/// </summary>
internal static class ToolSupport
{
    /// <summary>
    /// What every write's <c>expectedUpdatedAt</c> says to a model. One wording for
    /// all of them, so the contract reads the same wherever a session meets it.
    /// </summary>
    internal const string ExpectedUpdatedAtDescription =
        "Optional. The updatedAt read_item answered, when your change is built on that read. If the entry was "
        + "saved since, nothing is written and the call is refused with tasks.stale_write: read the entry again "
        + "and redo the change on what you read. Omitted, the change applies to the entry as it stands when the "
        + "call reads it, and is still refused the same way if the entry is saved during the call.";

    /// <summary>What every write's optional <c>sessionId</c> says: the change set's filter reads it
    /// off the call's arguments, so no handler takes it.</summary>
    internal const string SessionIdDescription =
        "Your Claude session id, so this write joins your session's change set. Optional.";

    /// <summary>What a list tool's optional <c>status</c> filter says.</summary>
    internal const string StatusFilterDescription =
        "Optional filter. The statuses to keep: draft, ready, in-progress, done or archived. Omitted, every "
        + "entry comes back, finished ones included, which can be more than a session can read.";

    /// <summary>What a list tool's <c>includeBody</c> switch says.</summary>
    internal const string IncludeBodyDescription =
        "Whether each entry carries its body, the text under its title. Off by default, and the body is then "
        + "absent from the answer, not empty; read_item reads one entry's text.";

    /// <summary>The entry, or the refusal that names the id. One read of one entry
    /// for the tools that start with "the entry you mean is this one" - never the
    /// whole backlog, mapped, to find it.</summary>
    internal static async Task<TaskView> RequireAsync(
        this IQueryHandler<GetTask.Query, TaskView?> get,
        Guid id,
        CancellationToken cancellationToken) =>
        await get.Handle(new GetTask.Query(id), cancellationToken).ConfigureAwait(false) ?? throw NotFound(id);

    /// <summary>As the handler's <see cref="RequireAsync(IQueryHandler{GetTask.Query, TaskView?}, Guid, CancellationToken)"/>,
    /// for a query handler, which reads through the read port rather than another use case.</summary>
    internal static async Task<TaskView> RequireAsync(
        this ITaskReads reads,
        Guid id,
        CancellationToken cancellationToken) =>
        await reads.GetAsync(id, cancellationToken).ConfigureAwait(false) ?? throw NotFound(id);

    private static ModelContextProtocol.McpException NotFound(Guid id) =>
        McpFailure.From(Error.NotFound(
            "item.not_found",
            $"No backlog entry has the id '{id}'."));

    /// <summary>
    /// The entry a write is about to rebuild, and the version that write is pinned to: the caller's
    /// <paramref name="expectedUpdatedAt"/> when given, refused as stale once the entry has moved on;
    /// otherwise the version read here before the entry. Null only when the store holds no version,
    /// where the save is unpinned.
    /// </summary>
    /// <remarks>Rule: local ADR 0086 §12 (a save built on an older <c>updated_at</c> is refused).</remarks>
    internal static async Task<(TaskView Entry, DateTimeOffset? Version)> ReadPinnedAsync(
        this IQueryHandler<GetTaskVersion.Query, DateTimeOffset?> versions,
        IQueryHandler<GetTask.Query, TaskView?> get,
        Guid id,
        DateTimeOffset? expectedUpdatedAt,
        CancellationToken cancellationToken)
    {
        var current = await versions.Handle(new GetTaskVersion.Query(id), cancellationToken).ConfigureAwait(false);
        var entry = await get.RequireAsync(id, cancellationToken).ConfigureAwait(false);

        if (expectedUpdatedAt is { } expected && current != expected)
        {
            throw McpFailure.From(StaleTaskWrites.StaleWrite);
        }

        return (entry, expectedUpdatedAt ?? current);
    }

    /// <summary>Saves the text a tool rebuilt from <paramref name="entry"/>, pinned to
    /// <paramref name="version"/> when there is one (<see cref="ReadPinnedAsync"/>).</summary>
    internal static Task<Result<SaveTaskFromText.Response>> SavePinnedAsync(
        this ICommandHandler<SaveTaskFromText.Command, Result<SaveTaskFromText.Response>> save,
        TaskView entry,
        string rawText,
        DateTimeOffset? version,
        CancellationToken cancellationToken) =>
        save.Handle(new SaveTaskFromText.Command(entry.Id, rawText, entry.Order, ExpectedUpdatedAt: version), cancellationToken);

    /// <summary>The wire token as a status, or the refusal naming it. Deliberately
    /// this assembly's error rather than the <c>FormatException</c>
    /// <see cref="EnumMap.ParseStatus"/> throws: an exception that is not an
    /// <c>McpException</c> reaches the client as a generic failure with no code in
    /// it, and "unknown status" is precisely the sort of thing a model needs told
    /// in words it can act on.</summary>
    internal static EntryStatus ParseStatus(string status)
    {
        try
        {
            return EnumMap.ParseStatus(status);
        }
        catch (FormatException)
        {
            throw McpFailure.From(Error.Validation(
                "status.unknown",
                $"'{status}' is not a status. Use draft, ready, in-progress, done or archived."));
        }
    }

    /// <summary>The statuses named; empty when none was, which keeps every entry.</summary>
    internal static HashSet<EntryStatus> ParseStatuses(IReadOnlyList<string>? statuses) =>
        [.. (statuses ?? []).Select(ParseStatus)];

    /// <summary>One entry named: its id, title and wire status.</summary>
    internal static EntryRefPayload Reference(TaskView entry) =>
        new(entry.Id, entry.Title, EnumMap.ToWire(entry.Status));

    /// <summary>The entry's Devbook references, resolved in <paramref name="scope"/>'s devbook.</summary>
    internal static async Task<DevbookReferencesPayload> ResolvedAsync(
        this IDevbookReferenceResolver devbookReferences,
        TaskView entry,
        TasksRepositoryRef scope,
        CancellationToken cancellationToken)
    {
        var resolved = await devbookReferences
            .ResolveAsync(scope.Alias, entry.DevbookReferences, cancellationToken)
            .ConfigureAwait(false);

        return new DevbookReferencesPayload(entry.Id, scope.Id, [.. resolved.Select(Projections.DevbookReference)])
        {
            Acceptance = Projections.Acceptance(ScenarioAcceptance.From(resolved))
        };
    }
}
