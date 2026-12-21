using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.UnitTests.Plans.Mcp;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Goals.Mcp;
using Backlog.Modules.Work.Mcp;
using Backlog.Modules.Work.Plans.Mcp;
using Backlog.Modules.Work.Tasks.Mcp;
namespace Backlog.Modules.Work.UnitTests.Tasks.Mcp;

/// <summary>
/// The backlog, as the port offers it: one read, and the four writes the
/// tracker tools are allowed to make.
/// <para>
/// <b>The four are recorded; every other write still throws.</b> That split is
/// the assertion rather than a convenience. It used to be "every write throws",
/// which stated the MCP server's first read-only claim in the only place a test could
/// fail on it, and the tracker's tools made the blanket form false.
/// What survives is the part that was always the point: a tool reaching for
/// <c>DeleteAsync</c>, <c>ReorderAsync</c>, <c>ImportPlanAsync</c>
/// or either repository pass fails here rather than quietly passing — so the absence of a
/// delete tool is enforced by this double as well as by the catalog.
/// </para>
/// <para>
/// The read-only tools are still held to the old claim, and held to it by these
/// same recordings: <see cref="Saves"/>, <see cref="Links"/> and
/// <see cref="Usages"/> are empty after a read, which is what
/// <c>WorkToolsTests</c> and <c>TrackerToolsTests</c> assert about them. A
/// recorded write can be shown not to have happened; a thrown one could only be
/// shown not to have thrown.
/// </para>
/// </summary>
/// <param name="entries">The backlog this double answers with. A save replaces
/// the entry it names, so a tool that reads back what it wrote sees what it
/// wrote.</param>
// Differs from RecordingTaskItems: holds entries and applies the tracker tools' four writes.
internal sealed class FakeTaskItems(params TaskView[] entries) : TaskHandlersDouble
{
    private readonly List<TaskView> _entries = [.. entries];

    /// <summary>How many times the list was asked for. A tool that reads the
    /// whole backlog twice to answer one question is a tool worth noticing.</summary>
    public int Reads { get; private set; }

    /// <summary>Every id <c>GetAsync</c> was asked for, in order — the read a tool
    /// that already knows its entry makes instead of <see cref="Reads"/>.</summary>
    public List<Guid> Gets { get; } = [];

    /// <summary>How many times the count was asked for.</summary>
    public int Counts { get; private set; }

    /// <summary>Every <c>SaveFromTextAsync</c>, in order, exactly as it arrived —
    /// the raw text included, because the text <em>is</em> the entry and a test
    /// about what a write preserved has nowhere else to look.</summary>
    public List<SaveCall> Saves { get; } = [];

    /// <summary>Every <c>LinkToIssueAsync</c>, in order. The target type is
    /// recorded because getting it wrong is the failure that shows up on a screen
    /// rather than in a payload.</summary>
    public List<LinkCall> Links { get; } = [];

    /// <summary>Every <c>SetDevbookReferencesAsync</c>, in order, the list as it
    /// arrived.</summary>
    public List<DevbookReferencesCall> DevbookReferenceWrites { get; } = [];

    /// <summary>Every <c>RecordUsageAsync</c>, in order.</summary>
    public List<UsageCall> Usages { get; } = [];

    /// <summary>Every <c>ChangeStatusAsync</c> that moved an entry, in order. A refused move
    /// is not here: the task refused it and nothing was written.</summary>
    public List<StatusChangeCall> StatusChanges { get; } = [];

    /// <summary>When set, every text save, link and reference write answers with this error instead
    /// of writing — the way the real port answers a save the store refused, such as
    /// <c>tasks.stale_write</c>. Still recorded, so a test can see it was asked.</summary>
    public Error? RefuseWritesWith { get; set; }

    /// <summary>When set, every entry carries a version the way the module's store
    /// does: <see cref="GetUpdatedAtAsync"/> answers it, every write that lands moves
    /// it on, and a versioned write is refused as <c>tasks.stale_write</c> unless it
    /// names the version held. Off, the port keeps no versions, as before.</summary>
    public bool Versioned { get; init; }

    /// <summary>Runs after every <see cref="GetAsync"/>, so a test can land another
    /// writer's save between a tool's read and its write.</summary>
    public Action<Guid>? AfterGet { get; set; }

    /// <summary>The version every versioned write was pinned to, in order — what a
    /// tool handed the port as the version its change was built on.</summary>
    public List<DateTimeOffset> Pins { get; } = [];

    private readonly Dictionary<Guid, DateTimeOffset> _versions = [];
    private DateTimeOffset _clock = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Another writer saving <paramref name="id"/>: its version moves on and
    /// its text stays. Answers the new version.</summary>
    public DateTimeOffset SaveElsewhere(Guid id)
    {
        _clock = _clock.AddTicks(1);
        _versions[id] = _clock;
        return _clock;
    }

    public override Task<DateTimeOffset?> GetUpdatedAtAsync(Guid id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        DateTimeOffset? version = Versioned && _entries.Any(entry => entry.Id == id)
            ? _versions.TryGetValue(id, out var held) ? held : _clock
            : null;

        return Task.FromResult(version);
    }

    public override async Task<Result<SaveTaskFromText.Response>> SaveFromTextAsync(
        Guid id,
        string rawText,
        int order,
        DateTimeOffset expectedUpdatedAt,
        CancellationToken cancellationToken = default)
    {
        Pins.Add(expectedUpdatedAt);
        if (await IsStaleAsync(id, expectedUpdatedAt, cancellationToken)) return StaleTaskWrites.StaleWrite;
        return Landed(id, await SaveFromTextAsync(id, rawText, order, cancellationToken: cancellationToken));
    }

    public override async Task<Result<TaskView>> LinkToIssueAsync(
        Guid id,
        string repoId,
        string externalId,
        string targetType,
        DateTimeOffset expectedUpdatedAt,
        CancellationToken cancellationToken = default)
    {
        Pins.Add(expectedUpdatedAt);
        if (await IsStaleAsync(id, expectedUpdatedAt, cancellationToken)) return StaleTaskWrites.StaleWrite;
        return Landed(id, await LinkToIssueAsync(id, repoId, externalId, targetType, cancellationToken));
    }

    public override async Task<Result<TaskView>> SetDevbookReferencesAsync(
        Guid id,
        IReadOnlyList<string> references,
        DateTimeOffset expectedUpdatedAt,
        CancellationToken cancellationToken = default)
    {
        Pins.Add(expectedUpdatedAt);
        if (await IsStaleAsync(id, expectedUpdatedAt, cancellationToken)) return StaleTaskWrites.StaleWrite;
        return Landed(id, await SetDevbookReferencesAsync(id, references, cancellationToken));
    }

    /// <summary>
    /// Moves the entry through the real <see cref="TaskItem"/>, so the refusal a tool maps is
    /// the one the aggregate gives, rule id and all: the entry is rebuilt in its status, then
    /// asked to <c>ChangeStatus</c> with the module's own command as the spec.
    /// </summary>
    public override async Task<Result<TaskView>> ChangeStatusAsync(
        Guid id,
        EntryStatus to,
        DateTimeOffset? expectedUpdatedAt = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (expectedUpdatedAt is { } pinned)
        {
            Pins.Add(pinned);
            if (await IsStaleAsync(id, pinned, cancellationToken)) return StaleTaskWrites.StaleWrite;
        }

        if (RefuseWritesWith is { } refusal) return refusal;

        var existing = _entries.FirstOrDefault(entry => entry.Id == id);
        if (existing is null) return Error.NotFound("entry.not_found", "That entry no longer exists.");

        var task = new TaskItem(existing.Id, existing.Title, existing.Body, existing.Type, existing.Status, existing.Priority,
            repoIds: null, tags: null, sourceInboxId: null, createdAt: DateTimeOffset.UnixEpoch);

        if (task.ChangeStatus(new ChangeTaskStatus.Command(id, to), new DateOnly(2026, 11, 25)) is Failure refused) return refused;

        StatusChanges.Add(new StatusChangeCall(id, to));
        var moved = existing with { Status = task.Status };
        _entries[_entries.IndexOf(existing)] = moved;

        if (Versioned) SaveElsewhere(id);

        return moved;
    }

    private async Task<bool> IsStaleAsync(Guid id, DateTimeOffset expected, CancellationToken cancellationToken) =>
        await GetUpdatedAtAsync(id, cancellationToken) != expected;

    private Result<T> Landed<T>(Guid id, Result<T> written)
    {
        if (written is Ok<T>) SaveElsewhere(id);
        return written;
    }

    public override Task<IReadOnlyList<TaskView>> ListAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Reads++;

        return Task.FromResult<IReadOnlyList<TaskView>>([.. _entries]);
    }

    public override Task<TaskView?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Gets.Add(id);

        var entry = _entries.FirstOrDefault(entry => entry.Id == id);
        AfterGet?.Invoke(id);

        return Task.FromResult(entry);
    }

    public override Task<int> CountAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Counts++;

        return Task.FromResult(_entries.Count);
    }

    /// <summary>
    /// Records the save and answers with the entry the text describes.
    /// <para>
    /// The answer is parsed out of the raw text rather than echoed from the
    /// entry that was there, because that is what the real save does and it is
    /// what the tools read back: a transition that returned the old status would
    /// let a tool claiming to have moved something pass without having moved it.
    /// <c>EntryTextParser</c> is the module's own reader, so the double and the
    /// production path cannot disagree about what a block of text says.
    /// </para>
    /// </summary>
    public override Task<Result<SaveTaskFromText.Response>> SaveFromTextAsync(
        Guid? id,
        string rawText,
        int order,
        string? sourceInboxId = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Saves.Add(new SaveCall(id, rawText, order));

        if (RefuseWritesWith is { } refusal) return Task.FromResult<Result<SaveTaskFromText.Response>>(refusal);

        var parsed = EntryTextParser.Parse(rawText);

        if (string.IsNullOrWhiteSpace(parsed.Title))
        {
            return Task.FromResult<Result<SaveTaskFromText.Response>>(
                Error.Validation("entry.title_required", "An entry needs a title."));
        }

        var existing = id is { } known ? _entries.FirstOrDefault(entry => entry.Id == known) : null;

        var saved = new TaskView(
            existing?.Id ?? id ?? Guid.NewGuid(),
            parsed.Title,
            parsed.Body,
            parsed.Type ?? EntryType.Task,
            parsed.Priority ?? Priority.Medium,
            parsed.Status ?? EntryStatus.Draft,
            parsed.Area,
            parsed.Tags,
            order,
            parsed.SubItems.Count,
            parsed.SubItems.Count(subItem => subItem.Done),
            existing?.Projections ?? [],
            RepoIds: parsed.RepoIds,
            BlockedSince: parsed.BlockedSince,
            WaitingFor: parsed.WaitingFor);

        if (existing is not null) _entries[_entries.IndexOf(existing)] = saved;
        else _entries.Add(saved);

        return Task.FromResult<Result<SaveTaskFromText.Response>>(new SaveTaskFromText.Response(saved));
    }

    public override Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default) => throw Written(nameof(DeleteAsync));

    public override Task<Result> ReorderAsync(IReadOnlyList<Guid> idsInOrder, CancellationToken cancellationToken = default) =>
        throw Written(nameof(ReorderAsync));

    public override Task<Result<TaskView>> LinkToIssueAsync(
        Guid id,
        string repoId,
        string externalId,
        string targetType,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Links.Add(new LinkCall(id, repoId, externalId, targetType));

        if (RefuseWritesWith is { } refusal) return Task.FromResult<Result<TaskView>>(refusal);

        var existing = _entries.FirstOrDefault(entry => entry.Id == id);

        if (existing is null)
        {
            // The module's own code for a missing entry, so a tool leaning on the
            // port to refuse rather than pre-reading is exercised against the
            // refusal it will actually meet.
            return Task.FromResult<Result<TaskView>>(
                Error.NotFound("entry.not_found", "That entry no longer exists."));
        }

        var linked = existing with
        {
            Projections = [.. existing.Projections, new EntryProjectionDto(repoId, externalId, targetType)]
        };

        _entries[_entries.IndexOf(existing)] = linked;

        return Task.FromResult<Result<TaskView>>(linked);
    }

    /// <summary>No tool unlinks yet, so a call here is a tool writing that should not.</summary>
    public override Task<Result<TaskView>> UnlinkFromIssueAsync(
        Guid id,
        string repoId,
        string externalId,
        string targetType,
        CancellationToken cancellationToken = default) =>
        throw Written(nameof(UnlinkFromIssueAsync));

    /// <summary>
    /// Records the write and replaces the entry's list, refusing a value that
    /// names no page with the module's own code — a path with neither a folder
    /// nor a <c>.md</c> ending — so a tool mapping that refusal is exercised
    /// against the one it will actually meet. Order is kept and repeats dropped,
    /// as the aggregate does.
    /// </summary>
    public override Task<Result<TaskView>> SetDevbookReferencesAsync(Guid id, IReadOnlyList<string> references, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        DevbookReferenceWrites.Add(new DevbookReferencesCall(id, [.. references]));

        if (RefuseWritesWith is { } refusal) return Task.FromResult<Result<TaskView>>(refusal);

        var existing = _entries.FirstOrDefault(entry => entry.Id == id);

        if (existing is null)
        {
            return Task.FromResult<Result<TaskView>>(
                Error.NotFound("entry.not_found", "That entry no longer exists."));
        }

        var trimmed = references.Select(reference => (reference ?? string.Empty).Trim()).ToList();

        if (trimmed.FirstOrDefault(reference =>
                !reference.Split('#')[0].Contains('/', StringComparison.Ordinal)
                && !reference.Split('#')[0].EndsWith(".md", StringComparison.OrdinalIgnoreCase)) is { } invalid)
        {
            return Task.FromResult<Result<TaskView>>(
                Error.Validation("entry.invalid_devbook_reference", $"'{invalid}' is not a Devbook reference."));
        }

        var updated = existing with { DevbookReferences = [.. trimmed.Distinct(StringComparer.Ordinal)] };
        _entries[_entries.IndexOf(existing)] = updated;

        return Task.FromResult<Result<TaskView>>(updated);
    }

    public override Task RecordUsageAsync(Guid id, string action, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Usages.Add(new UsageCall(id, action));

        return Task.CompletedTask;
    }

    public override Task<Result<int>> ReconcileRepositoryIdsAsync(CancellationToken cancellationToken = default) =>
        throw Written(nameof(ReconcileRepositoryIdsAsync));

    public override Task<Result<int>> RenameRepositoryAsync(string oldId, string newId, CancellationToken cancellationToken = default) =>
        throw Written(nameof(RenameRepositoryAsync));

    public override Task<Result<int>> RefileRepositoryTasksAsync(string repositoryId, string? moveToId, bool drop, CancellationToken cancellationToken = default) =>
        throw Written(nameof(RefileRepositoryTasksAsync));

    public override Task<Result<ImportPlan.Response>> ImportPlanAsync(
        string rawText,
        string? defaultRepo = null,
        IReadOnlyDictionary<string, string>? repoMatches = null,
        string? sourceInboxId = null,
        IReadOnlyDictionary<string, string>? sourceInboxIds = null,
        bool layOutOnRoadmap = false,
        CancellationToken cancellationToken = default) => throw Written(nameof(ImportPlanAsync));

    private static InvalidOperationException Written(string member) =>
        new($"An MCP tool called TaskHandlersDouble.{member}, which no tool in this assembly may.");

    /// <summary>One save, as it arrived.</summary>
    internal sealed record SaveCall(Guid? Id, string RawText, int Order);

    /// <summary>One link, as it arrived.</summary>
    internal sealed record LinkCall(Guid Id, string RepoId, string ExternalId, string TargetType);

    /// <summary>One reference list, as it arrived.</summary>
    internal sealed record DevbookReferencesCall(Guid Id, IReadOnlyList<string> References);

    /// <summary>One usage event, as it arrived.</summary>
    internal sealed record UsageCall(Guid Id, string Action);

    /// <summary>One status change that moved an entry.</summary>
    internal sealed record StatusChangeCall(Guid Id, EntryStatus To);
}

/// <summary>
/// Entries with the fields these tests are about and defaults for the rest.
/// <para>
/// A builder rather than twenty-three positional arguments at each call site:
/// the DTO carries an attachment, a recurrence rule and a reminder, and a test
/// about <c>repo_ids</c> should not have to say anything about any of them.
/// </para>
/// </summary>
internal static class Entries
{
    internal static TaskView Entry(
        string title,
        int order = 0,
        IReadOnlyList<string>? repoIds = null,
        string? importPlanId = null,
        string? importItemId = null,
        EntryStatus status = EntryStatus.Ready,
        Priority priority = Priority.Medium,
        Guid? id = null,
        string body = "",
        IReadOnlyList<string>? tags = null,
        IReadOnlyList<EntryProjectionDto>? projections = null,
        int totalSubItems = 0,
        IReadOnlyList<string>? devbookReferences = null,
        DateOnly? blockedSince = null) =>
        new(
            id ?? Guid.NewGuid(),
            title,
            body,
            EntryType.Task,
            priority,
            status,
            Area: null,
            Tags: tags ?? [],
            order,
            totalSubItems,
            CompletedSubItems: 0,
            Projections: projections ?? [],
            RepoIds: repoIds,
            ImportPlanId: importPlanId,
            ImportItemId: importItemId,
            DevbookReferences: devbookReferences,
            BlockedSince: blockedSince);
}
