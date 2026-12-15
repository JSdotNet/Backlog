using System.Text;
using System.Text.RegularExpressions;

using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Inbox.Services;
using Backlog.Modules.Work.Abstractions.Plans;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Tasks.Services;

namespace Backlog.Modules.Inbox.Adapters.FileSystem;

/// <summary>
/// Answers the Inbox's <see cref="IInboxBacklogTarget"/> port over Work's
/// published <see cref="ITaskItems"/>: saves, imports, comments and undoes what an
/// inbox item routed to the backlog becomes.
/// <para>
/// The Inbox's own join (local ADR 0074 §2): it references Work's published surface
/// only, and Tasks does not know the Inbox exists. What the entry text says is the
/// Inbox module's <see cref="InboxEntryText"/> (local ADR 0074 §3); this adapter only
/// hands it to Tasks. The <c>repo:</c> token it writes carries the registry id
/// verbatim, and the ordinary save path resolves it without registering, exactly as
/// a typed token is treated.
/// </para>
/// </summary>
internal sealed partial class InboxBacklogTarget(
    ITaskItems tasks,
    IRepositoryDirectory repositories,
    TimeProvider? clock = null,
    IRoadmapPlanning? roadmap = null) : IInboxBacklogTarget
{
    /// <summary>The usage a merge records on the task, beside the MCP
    /// <c>comment</c> tool's own: usage actions are read back as a set, so the
    /// two writers of a comment stay told apart.</summary>
    internal const string MergeUsageAction = "inbox-merge";

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public async Task<Result<IReadOnlyList<Guid>>> CreateTasksAsync(
        InboxRouteRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Appended after everything the person has ranked, the way a fresh row
        // typed at the bottom of the pane is.
        var order = (await tasks.ListAsync(cancellationToken).ConfigureAwait(false)).Count;

        IReadOnlyList<string?> targets = request.RepoIds.Count == 0 ? [null] : [.. request.RepoIds];
        var created = new List<Guid>(targets.Count);

        foreach (var repo in targets)
        {
            var saved = await tasks
                .SaveFromTextAsync(null, InboxEntryText.Compose(request, repo, request.PlanTag), order++, request.InboxItemId.ToString("D"), cancellationToken)
                .ConfigureAwait(false);

            Error? failure = saved switch
            {
                Ok<SavedTaskDto>(var savedTask) => Created(savedTask.Entry.Id),
                Error refused => Named(refused),
                Failure { Error: var refused } => Named(refused),
            };
            if (failure is { } failed) return Result.Failure<IReadOnlyList<Guid>>(failed);
        }

        return created;

        // Null once the entry is counted, so the loop goes on.
        Error? Created(Guid id)
        {
            created.Add(id);
            return null;
        }

        // Not compensated: the entries already made are real work in the
        // backlog and deleting them would be a second surprise. Named
        // instead, so the person can see what is there. Theoretical in
        // practice — the only validation failure on this path needs an
        // empty title, and an inbox item always has one.
        Error Named(Error refused) => created.Count == 0
            ? refused
            : refused with
            {
                Message = $"{refused.Message} {created.Count} of {targets.Count} entries were created first: "
                    + string.Join(", ", created.Select(id => id.ToString("D"))) + ".",
            };
    }

    /// <summary>
    /// The batch as one import document: each item's entries exactly as
    /// <see cref="CreateTasksAsync"/> would write them, plus the batch's plan tag
    /// and an <c>id:</c> naming the item — <c>{item}/{repo}</c> when the item has
    /// several repositories, so every id stays one entry's inside the document.
    /// The ids are what the import's answer is matched back by, and what the
    /// per-entry source map is keyed on, so each entry is stamped with its own
    /// item and born Draft by the same rule as a single route.
    /// <para>
    /// Each item is decided on its own before anything is written, and one that
    /// cannot go is left out — named, with its reason — rather than taking the
    /// batch down with it. Two reasons. Notes that would not stay one entry
    /// inside a document: a top-level heading splits there, an unclosed fence
    /// hides the next item's heading. And a repository the workspace does not
    /// know: Work's import registers a <c>repo:</c> it has never seen, where the
    /// single route's save only resolves one, so a batch asks the registry the
    /// same read-only question the save does and never lets the import register.
    /// </para>
    /// <para>
    /// The dependencies the person confirmed become <c>after:</c> tokens, which
    /// is why the document is written only once every item has been decided.
    /// One on another item of the batch names every <c>id:</c> that item went
    /// into the document under — all of its repositories' entries, since the
    /// work waits on all of them — and one on an item left out names nothing and
    /// is dropped, because an <c>after:</c> naming no entry would block the task
    /// for good. One on a task already in the backlog is written as given: its
    /// imported <c>id:</c> or its own id, both of which Work's import resolves
    /// against the stored entries (ADR 0007).
    /// </para>
    /// </summary>
    public async Task<InboxBatchTargetResultDto> CreateBatchTasksAsync(
        InboxBatchRouteRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var sendable = new List<(InboxRouteRequestDto Item, IReadOnlyList<(string? Repo, string ImportItemId)> Entries)>(request.Items.Count);
        var refused = new List<(int Position, InboxBatchFailureDto Failure)>();

        for (var position = 0; position < request.Items.Count; position++)
        {
            var item = request.Items[position];

            if (Unsendable(item, request.PlanTag) is { } reason)
            {
                refused.Add((position, new InboxBatchFailureDto(item.InboxItemId, reason)));
                continue;
            }

            var itemId = item.InboxItemId.ToString("D");
            IReadOnlyList<string?> targets = item.RepoIds.Count == 0 ? [null] : [.. item.RepoIds];
            sendable.Add((item, [.. targets.Select(repo => (repo, ImportItemId(itemId, repo, targets.Count)))]));
        }

        if (sendable.Count == 0) return new InboxBatchTargetResultDto([], Ordered(refused));

        var importItemIdsOf = sendable.ToDictionary(
            entry => entry.Item.InboxItemId,
            entry => entry.Entries.Select(written => written.ImportItemId).ToList());

        var document = new StringBuilder();
        var sources = new Dictionary<string, string>(StringComparer.Ordinal);
        var sent = new List<(Guid Item, IReadOnlyList<string> ImportItemIds)>(sendable.Count);

        foreach (var (item, entries) in sendable)
        {
            var itemId = item.InboxItemId.ToString("D");
            var after = After(item, importItemIdsOf);

            foreach (var (repo, importItemId) in entries)
            {
                if (document.Length > 0) document.Append('\n');
                document.Append(InboxEntryText.Compose(item, repo, request.PlanTag, importItemId, after));
                sources[importItemId] = itemId;
            }

            sent.Add((item.InboxItemId, importItemIdsOf[item.InboxItemId]));
        }

        var imported = await tasks
            .ImportPlanAsync(document.ToString(), defaultRepo: null, repoMatches: null, sourceInboxId: null, sourceInboxIds: sources, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        return RoutedOrRefused(imported, sent, refused, request);
    }

    /// <summary>The batch's answer once the import has run: each item routed with the entries
    /// made for it, or the whole import's refusal. Its own method because, inline at the end of
    /// <see cref="CreateBatchTasksAsync"/>, the compiler's flow analysis holds the import's result
    /// as maybe null and the exhaustive switch over its two cases as incomplete.</summary>
    private static InboxBatchTargetResultDto RoutedOrRefused(
        Result<ImportPlanResultDto> imported,
        List<(Guid Item, IReadOnlyList<string> ImportItemIds)> sent,
        List<(int Position, InboxBatchFailureDto Failure)> refused,
        InboxBatchRouteRequestDto request)
    {
        return imported switch
        {
            Ok<ImportPlanResultDto>(var plan) => Routed(plan),
            Error error => new InboxBatchTargetResultDto([], Ordered(refused), error),
            Failure { Error: var error } => new InboxBatchTargetResultDto([], Ordered(refused), error),
        };

        InboxBatchTargetResultDto Routed(ImportPlanResultDto plan)
        {
            var byImportItemId = plan.Entries
                .Where(entry => entry.ImportItemId is not null)
                .GroupBy(entry => entry.ImportItemId!, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First().Id, StringComparer.Ordinal);

            var routed = new List<InboxRoutedDto>(sent.Count);
            var positions = request.Items.Select((item, index) => (item.InboxItemId, index)).ToDictionary(pair => pair.InboxItemId, pair => pair.index);

            foreach (var (item, importItemIds) in sent)
            {
                var made = importItemIds
                    .Where(byImportItemId.ContainsKey)
                    .Select(importItemId => byImportItemId[importItemId])
                    .ToList();

                // Written already, so not a refusal of the batch: the other items
                // are routed, and whatever was made for this one is named.
                if (made.Count == importItemIds.Count) routed.Add(new InboxRoutedDto(item, made));
                else refused.Add((positions[item], new InboxBatchFailureDto(item, InboxErrors.BatchItemMissing(made))));
            }

            return new InboxBatchTargetResultDto(routed, Ordered(refused));
        }
    }

    /// <summary>Why an item cannot go into a batch's document, or null when it
    /// can: a repository the workspace does not know, or notes that would not
    /// stay one entry inside the document.</summary>
    private Error? Unsendable(InboxRouteRequestDto item, string planTag)
    {
        if (item.RepoIds.FirstOrDefault(repo => repositories.Resolve(repo.Trim()) is null) is { } unknown)
        {
            return InboxErrors.BatchUnknownRepository(unknown.Trim());
        }

        var itemId = item.InboxItemId.ToString("D");
        IReadOnlyList<string?> targets = item.RepoIds.Count == 0 ? [null] : [.. item.RepoIds];

        return targets.All(repo => StandsAlone(InboxEntryText.Compose(item, repo, planTag, ImportItemId(itemId, repo, targets.Count))))
            ? null
            : InboxErrors.BatchItemNotSeparable;
    }

    private static string ImportItemId(string itemId, string? repo, int targets) =>
        targets > 1 ? $"{itemId}/{repo!.Trim()}" : itemId;

    /// <summary>The <c>after:</c> values one item's entries carry: every
    /// <c>id:</c> of each batch item it waits on that is in the document, then
    /// each task value as given — each once, in that order.</summary>
    private static List<string> After(InboxRouteRequestDto item, Dictionary<Guid, List<string>> importItemIdsOf)
    {
        var after = new List<string>();

        foreach (var target in item.AfterItems ?? [])
        {
            if (target == item.InboxItemId || !importItemIdsOf.TryGetValue(target, out var ids)) continue;
            after.AddRange(ids);
        }

        after.AddRange((item.AfterTasks ?? [])
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim()));

        return [.. after.Distinct(StringComparer.Ordinal)];
    }

    private static List<InboxBatchFailureDto> Ordered(List<(int Position, InboxBatchFailureDto Failure)> refused) =>
        [.. refused.OrderBy(entry => entry.Position).Select(entry => entry.Failure)];

    /// <summary>Whether one composed entry stays one entry inside a document:
    /// it splits into no second segment, and it leaves no fence open to hide the
    /// next entry's heading. Asked of the parser the import splits with, and of
    /// fences the way it counts them.</summary>
    private static bool StandsAlone(string entry) =>
        EntryTextParser.SplitSegments(entry).Count == 1
        && entry.Split('\n').Count(line => line.TrimStart().StartsWith("```", StringComparison.Ordinal)) % 2 == 0;

    public async Task<Result<IReadOnlyList<Guid>>> ImportPlanAsync(
        string planMarkdown,
        Guid sourceInboxId,
        IReadOnlyList<string> allowedRepoIds,
        string? attachmentPath = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(allowedRepoIds);

        // Read here, with the same parser the import uses, for the one check the
        // import cannot make: it resolves a `repo:` it does not know by
        // registering it, and a repository the model made up must not become
        // one the workspace has. The drafter was told the item's list; anything
        // outside it is refused whole, before an entry or a registration exists.
        if (FirstUnknownRepository(planMarkdown, allowedRepoIds) is { } unknown)
        {
            return Result.Failure<IReadOnlyList<Guid>>(InboxErrors.PlanUnknownRepository(unknown));
        }

        var imported = await tasks
            .ImportPlanAsync(WithAttachment(planMarkdown, attachmentPath), defaultRepo: null, repoMatches: null, sourceInboxId.ToString("D"), cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        return imported switch
        {
            Ok<ImportPlanResultDto>(var plan) => Result.Success<IReadOnlyList<Guid>>([.. plan.Entries.Select(entry => entry.Id)]),
            Error error => error,
            Failure failure => failure,
        };
    }

    /// <summary>The drafted plan with every task entry carrying the item's
    /// attachment folder, or the plan as it came when there is none. Written
    /// entry by entry through Work's own writer, as <see cref="InboxEntryText.Compose"/> writes
    /// a routed entry's, so the path is spelled the way the grammar spells it and
    /// a <c>files:</c> the model wrote is replaced rather than kept beside it. A
    /// <c>plan</c> entry is left as written: it becomes a roadmap item, never a
    /// task, and a segment with no title is dropped by the import anyway.</summary>
    private static string WithAttachment(string planMarkdown, string? attachmentPath)
    {
        if (Attachment.From(attachmentPath) is not { } attachment) return planMarkdown;

        return string.Join("\n\n", EntryTextParser.SplitSegments(planMarkdown).Select(segment =>
            EntryTextParser.Parse(segment) is { Kind: not EntryKind.Plan } parsed && !string.IsNullOrWhiteSpace(parsed.Title)
                ? EntryTextParser.WithAttachment(segment, attachment)
                : segment));
    }

    /// <summary>The first <c>repo:</c> value in the plan that is not one of the
    /// item's, compared the way the registry compares ids, or null when every
    /// entry stays inside the list. Segments without a title are read too:
    /// the import drops them, but a repository named anywhere in the answer is
    /// still a repository the model made up.</summary>
    private static string? FirstUnknownRepository(string planMarkdown, IReadOnlyList<string> allowedRepoIds)
    {
        var allowed = new HashSet<string>(allowedRepoIds, StringComparer.OrdinalIgnoreCase);

        return EntryTextParser.SplitSegments(planMarkdown)
            .Select(EntryTextParser.Parse)
            .SelectMany(parsed => parsed.RepoIds ?? [])
            .FirstOrDefault(repo => !allowed.Contains(repo));
    }

    public Result<IReadOnlyList<InboxBatchEdge>> ReadDraftedOrder(
        string planMarkdown,
        IReadOnlyCollection<Guid> itemIds,
        IReadOnlyList<string> allowedRepoIds)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        ArgumentNullException.ThrowIfNull(allowedRepoIds);

        // The drafted plan's rule first, in the same words of the same parser:
        // a repository the batch does not go to is a repository made up.
        if (FirstUnknownRepository(planMarkdown ?? string.Empty, allowedRepoIds) is { } unknown)
        {
            return Result.Failure<IReadOnlyList<InboxBatchEdge>>(InboxErrors.OrderUnknownRepository(unknown));
        }

        var batch = itemIds.ToHashSet();
        var edges = new List<InboxBatchEdge>();

        // Segments without a title are dropped by the import and so are not
        // entries; everything else has to be one of the items, or the answer
        // is about something other than this batch.
        foreach (var parsed in EntryTextParser.SplitSegments(planMarkdown ?? string.Empty)
                     .Select(EntryTextParser.Parse)
                     .Where(parsed => !string.IsNullOrWhiteSpace(parsed.Title)))
        {
            if (ItemOf(parsed.ImportItemId, batch) is not { } from)
            {
                return Result.Failure<IReadOnlyList<InboxBatchEdge>>(
                    InboxErrors.OrderUnknownItem(parsed.ImportItemId?.Trim() is { Length: > 0 } id ? id : $"\"{parsed.Title.Trim()}\" has no id"));
            }

            foreach (var value in parsed.DependsOn ?? [])
            {
                if (ItemOf(value, batch) is not { } to)
                {
                    return Result.Failure<IReadOnlyList<InboxBatchEdge>>(InboxErrors.OrderUnknownItem(value.Trim()));
                }

                // An item's several entries all name the same item, and one
                // waiting on itself is not an order.
                var edge = new InboxBatchEdge(from, to);
                if (from != to && !edges.Contains(edge)) edges.Add(edge);
            }
        }

        return edges;
    }

    /// <summary>The batch item an <c>id:</c> or <c>after:</c> value names: the
    /// item's guid, alone or with the <c>/repo</c> a batch writes for an item
    /// with several repositories. Null for anything else.</summary>
    private static Guid? ItemOf(string? value, HashSet<Guid> batch)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed)) return null;

        var slash = trimmed.IndexOf('/', StringComparison.Ordinal);
        var head = slash < 0 ? trimmed : trimmed[..slash];

        return Guid.TryParse(head, out var id) && batch.Contains(id) ? id : null;
    }

    public async Task<Result> CommentOnTaskAsync(InboxMergeRequestDto request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var commented = await tasks
            .CommentAsync(
                request.TaskId,
                InboxEntryText.MergeComment(request),
                DateOnly.FromDateTime(_clock.GetLocalNow().DateTime),
                MergeUsageAction,
                cancellationToken)
            .ConfigureAwait(false);

        return commented switch
        {
            Ok<TaskItemDto> => Result.Success(),
            Error error => error,
            Failure failure => failure,
        };
    }

    /// <summary>
    /// Undoing a route: every entry it made, deleted through Work's own delete —
    /// after all of them have been checked, so a started entry leaves every one in
    /// place. A delete refused as stale midway stops the undo with the entries
    /// before it gone; a retry finishes it, since an id the backlog no longer lists
    /// counts as deleted. Started means no longer <see cref="EntryStatus.Draft"/> or
    /// <see cref="EntryStatus.Ready"/>: in progress, done or archived — the
    /// backlog has moved on with it, and the undo is not the place to discard
    /// that. An id the backlog no longer lists is already deleted.
    /// </summary>
    public Task<Result> DeleteRoutedTasksAsync(IReadOnlyList<Guid> taskIds, CancellationToken cancellationToken = default) =>
        DeleteRoutedTasksAsync(taskIds, madeDone: false, cancellationToken);

    /// <summary>
    /// The undo's delete, as above. With <paramref name="madeDone"/> — undoing
    /// Done now, whose entry was born Done — Done is the state the route left it
    /// in, so it is deleted too; archived is still the backlog having moved on.
    /// </summary>
    public async Task<Result> DeleteRoutedTasksAsync(IReadOnlyList<Guid> taskIds, bool madeDone, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        if (taskIds.Count == 0) return Result.Success();

        var present = await DeletableTasksAsync(taskIds, madeDone, cancellationToken).ConfigureAwait(false);
        return present switch
        {
            Ok<List<TaskItemDto>>(var deletable) => await DeletedAsync(deletable).ConfigureAwait(false),
            Error error => error,
            Failure failure => failure,
        };

        async Task<Result> DeletedAsync(List<TaskItemDto> deletable) =>
            await DeleteAsync(deletable, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Undoing Create plan with a project note: the entries, as
    /// <see cref="DeleteRoutedTasksAsync(IReadOnlyList{Guid}, CancellationToken)"/>
    /// deletes them, and the Roadmap Item the plan's <c>plan</c> entry laid out under
    /// its tag — every check made before anything goes, so a failed check leaves
    /// both; a stale delete midway leaves the Roadmap Item, for a retry to finish.
    /// Untouched means the item still reads as that entry laid it out: its title and
    /// repositories, medium priority, its one Knowledge Ref, no lane, link, notes or
    /// dependency, its window still the importer's and neither pinned nor complete,
    /// and no other node waiting on it. The keep-up projection moving an import's
    /// window is not a person's edit; a person moving it clears the import's mark.
    /// The project note is the person's file in their Brain and is never touched.
    /// </summary>
    public async Task<Result> DeleteRoutedPlanAsync(IReadOnlyList<Guid> taskIds, InboxLaidOutPlanDto plan, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        ArgumentNullException.ThrowIfNull(plan);

        var present = await DeletableTasksAsync(taskIds, madeDone: false, cancellationToken).ConfigureAwait(false);
        return present switch
        {
            Ok<List<TaskItemDto>>(var deletable) => await DeletedAsync(deletable).ConfigureAwait(false),
            Error error => error,
            Failure failure => failure,
        };

        async Task<Result> DeletedAsync(List<TaskItemDto> deletable)
        {
            IReadOnlyList<RoadmapItemDto> laidOut = [];
            if (roadmap is not null)
            {
                var current = await roadmap.GetPlanAsync(cancellationToken).ConfigureAwait(false);
                laidOut = [.. current.Items.Where(item => string.Equals(item.Tag, plan.PlanTag, StringComparison.OrdinalIgnoreCase))];

                if (laidOut.FirstOrDefault(item => !AsLaidOut(item, plan, current)) is { } edited)
                {
                    return Result.Failure(InboxErrors.UndoPlanEdited(WhitespaceRun().Replace(edited.Title.Trim(), " ")));
                }
            }

            var deleted = await DeleteAsync(deletable, cancellationToken).ConfigureAwait(false);
            if (deleted is Error or Failure) return deleted;

            foreach (var item in laidOut)
            {
                var removed = await roadmap!.RemoveItemAsync(item.Id, cancellationToken).ConfigureAwait(false);
                if (removed is Error or Failure) return removed;
            }

            return Result.Success();
        }
    }

    /// <summary>Whether a Roadmap Item still reads as Create plan's <c>plan</c>
    /// entry laid it out — see <see cref="DeleteRoutedPlanAsync"/>. The title is
    /// compared as <c>WithPlanEntry</c> writes the heading: whitespace runs as one
    /// space, the tag standing in for a blank one.</summary>
    internal static bool AsLaidOut(RoadmapItemDto item, InboxLaidOutPlanDto plan, RoadmapPlanDto current)
    {
        var heading = WhitespaceRun().Replace(plan.Title.Trim(), " ");
        if (heading.Length == 0) heading = plan.PlanTag;

        var repos = plan.RepoIds.Where(repo => !string.IsNullOrWhiteSpace(repo)).Select(repo => repo.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return string.Equals(WhitespaceRun().Replace(item.Title.Trim(), " "), heading, StringComparison.Ordinal)
            && item.Priority == PlanningPriority.Medium
            && repos.SetEquals(item.RepositoryAliases)
            && item.Knowledge.Count == 1
            && string.IsNullOrWhiteSpace(item.Lane)
            && item.TaskId is null
            && string.IsNullOrWhiteSpace(item.Notes)
            && item.DependsOn.Count == 0
            && item.PlacedByImport is not null
            && !item.EndPinned
            && item.CompletedOn is null
            && !current.Items.Any(other => other.DependsOn.Contains(item.Id))
            && !current.Milestones.Any(milestone => milestone.DependsOn.Contains(item.Id));
    }

    /// <summary>The entries an undo may delete — those the backlog still lists —
    /// or the refusal naming the first that has started.</summary>
    private async Task<Result<List<TaskItemDto>>> DeletableTasksAsync(IReadOnlyList<Guid> taskIds, bool madeDone, CancellationToken cancellationToken)
    {
        if (taskIds.Count == 0) return new List<TaskItemDto>();

        var byId = (await tasks.ListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(task => task.Id);
        var present = taskIds.Distinct().Where(byId.ContainsKey).Select(id => byId[id]).ToList();

        if (present.FirstOrDefault(task => !(task.Status is EntryStatus.Draft or EntryStatus.Ready || (madeDone && task.Status is EntryStatus.Done))) is { } started)
        {
            return Result.Failure<List<TaskItemDto>>(InboxErrors.UndoTaskStarted(WhitespaceRun().Replace(started.Title.Trim(), " ")));
        }

        return present;
    }

    /// <summary>Deletes each entry in turn and stops at the first the backlog
    /// refuses — <c>tasks.stale_write</c> when somebody saved it since the check —
    /// so the undo says it did not finish instead of reporting every entry gone.</summary>
    private async Task<Result> DeleteAsync(List<TaskItemDto> present, CancellationToken cancellationToken)
    {
        foreach (var task in present)
        {
            var deleted = await tasks.DeleteAsync(task.Id, cancellationToken).ConfigureAwait(false);
            if (deleted is Error or Failure) return deleted;
        }

        return Result.Success();
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRun();
}
