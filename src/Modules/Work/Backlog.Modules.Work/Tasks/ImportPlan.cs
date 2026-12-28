using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <param name="roadmap">Where <c>plan</c> entries cross to the roadmap. Optional
/// because a host may compose Tasks without Roadmap; a document with <c>plan</c>
/// entries then imports its tasks and reports that nothing was laid out.</param>
public sealed class ImportPlanHandler(
    ITaskRepository entries,
    IRepositoryDirectory repositories,
    IRoadmapPlanIntake? roadmap = null,
    TimeProvider? clock = null)
    : ICommandHandler<ImportPlan.Command, Result<ImportPlan.Response>>
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    /// <summary>The refusal a host with no roadmap reports for a document that asked
    /// for one.</summary>
    public const string RoadmapUnavailable = "The roadmap is not available here, so nothing was laid out on it.";

    /// <summary>Nothing in the pasted or uploaded text parsed to an entry with a
    /// title. Not a parse failure — an entry with no title is an ordinary
    /// half-typed state elsewhere in this module — but a plan that produces
    /// nothing is not something Import can act on.</summary>
    public static readonly Error EmptyPlan = Error.Validation(
        "import.empty_plan",
        "Nothing in that text parsed to an entry with a title.");

    /// <summary>Two entries in the document claim the same <c>id:</c>. ADR 0096
    /// reads an <c>id:</c> as the one name a prompt goes by inside its plan, and
    /// every use of it here depends on that: an <c>after:</c> naming a doubled id
    /// has two answers, and on a re-import both segments match the one stored
    /// entry and write over each other while the counts report two. Refused whole
    /// rather than resolved by a rule nobody wrote down — the person can see which
    /// id it was and say which prompt owns it.</summary>
    public static Error DuplicateItemId(string importItemId) => Error.Validation(
        "import.duplicate_item_id",
        $"Two entries both claim `id:{importItemId}` — an id names one prompt in a plan.");

    /// <summary>An entry's <c>devbook:</c> token names no page. Refused whole, before
    /// anything is written, on the terms <see cref="DuplicateItemId"/> is: dropping
    /// the token would import a step that has lost the chapter its plan said it was
    /// about, with nothing said.</summary>
    public static Error InvalidDevbookReference(string reference) => Error.Validation(
        "import.invalid_devbook_reference",
        $"`devbook:{reference}` names no page — write a path with a folder or a .md ending, optionally followed by #anchor.");

    /// <summary>An entry an in-place import could not match on the next version, because it has no <c>id:</c>.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-an-agents-import-refuses-a-step-it-could-not-match-again</remarks>
    public static Error MissingItemId(string title) => Error.Validation(
        "import.missing_item_id",
        $"The entry '{title}' has no `id:`, so a later version could not match it. Give every entry its own `id:<slug>` and send the whole plan again.");

    /// <summary>As <see cref="MissingItemId"/>, for an entry that names no one plan.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-an-agents-import-refuses-a-step-it-could-not-match-again</remarks>
    public static Error MissingPlanTag(string title) => Error.Validation(
        "import.missing_plan_tag",
        $"The entry '{title}' does not carry exactly one `+plan` tag, so a later version could not match it. A `+tag` in its title counts too. Correct the entry and send the whole plan again.");

    /// <summary>A step an in-place import would duplicate, because a stored entry no import brought in already carries its plan tag and <c>id:</c>.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-an-agents-import-refuses-a-step-held-outside-an-import</remarks>
    public static Error StepNotImported(string importItemId, string title, Guid id) => Error.Validation(
        "import.step_not_imported",
        $"The step `id:{importItemId}` is already in the backlog as '{title}' ({id}), which no import brought in, so it would be filed twice. Leave the step out of the document, or give it another `id:`.");

    /// <summary>As <see cref="StepNotImported"/>, for an entry an import filed under another plan id: the dialog
    /// files by the tag every step shares, an in-place import by each step's own.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-an-agents-import-refuses-a-step-held-outside-an-import</remarks>
    public static Error StepUnderAnotherPlan(string importItemId, string title, Guid id, string filedUnder) => Error.Validation(
        "import.step_under_another_plan",
        $"The step `id:{importItemId}` is already in the backlog as '{title}' ({id}), filed under the plan '{filedUnder}', so it would be filed twice. A plan filed that way is updated through the Import dialog in Backlog, by the person, with '{filedUnder}' still on every step.");

    public Task<Result<ImportPlan.Response>> Handle(ImportPlan.Command command, CancellationToken cancellationToken = default) =>
        StaleWriteRefusal.Run(() => HandleCore(command, cancellationToken));

    private async Task<Result<ImportPlan.Response>> HandleCore(ImportPlan.Command command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var parsedAll = EntryTextParser.SplitSegments(command.RawText)
            .Select(EntryTextParser.Parse)
            .Where(parsed => !string.IsNullOrWhiteSpace(parsed.Title))
            .Select(WithoutForeignAddresses)
            .ToList();

        // One document, two kinds (ADR 0096 §5). Import is the one door a
        // `plan` entry may come through, and it never becomes a task: it is handed
        // to Roadmap through IRoadmapPlanIntake once the task entries are down.
        // Everything below about tasks — the shared tag, clear-then-write, the
        // two-pass after: — runs over the task entries alone.
        var planEntries = parsedAll.Where(parsed => parsed.Kind == EntryKind.Plan).ToList();
        var parsedEntries = parsedAll
            .Where(parsed => parsed.Kind != EntryKind.Plan)
            .Select(parsed => ApplyDefaultRepo(parsed, command.DefaultRepo))
            .ToList();

        // These refusals come before repository resolution, because resolution
        // registers: a name the registry has never seen is added to it, which is a
        // write to the workspace exactly as creating an entry is. A plan Import
        // will not act on must not leave one behind for somebody to go and delete,
        // so nothing about it is resolved until it is known to be a plan at all.
        if (parsedAll.Count == 0) return EmptyPlan;
        if (FirstDuplicateItemId(parsedEntries) is { } duplicate) return DuplicateItemId(duplicate);
        if (FirstInvalidDevbookReference(parsedEntries) is { } invalid) return InvalidDevbookReference(invalid);
        if (FirstInvalidKnowledgeReference(planEntries) is { } invalidOnPlan) return InvalidDevbookReference(invalidOnPlan);
        if (command.Unstarted is ImportPlan.UnstartedSteps.UpdateInPlace)
        {
            if (FirstUnmatchable(parsedEntries) is { } unmatchable) return unmatchable;
            if (FirstHeldElsewhere(parsedEntries, await entries.ListAsync(cancellationToken)) is { } heldElsewhere) return heldElsewhere;
        }

        // Each level resolves after: against its own ids only. A task naming a
        // `plan` entry would otherwise be stored as a dependency on an id no task
        // has; it is dropped and reported instead.
        var levels = LocalIds.Of(parsedEntries, planEntries);
        var unresolvedTaskDependencies = new List<ImportUnresolvedDependencyDto>();
        parsedEntries = [.. parsedEntries.Select(parsed => DropCrossLevel(parsed, levels, unresolvedTaskDependencies))];

        // One resolver for the whole run, because the memo it holds is a
        // within-run answer: a plan that names the same repository in ten entries
        // is one question about one repository, and asking the registry ten times
        // is how an unrecognized name would get offered for registration ten
        // times.
        //
        // It is also the last refusal. A repository the registry could not keep
        // stops the run with the registry's own sentence, and stops it here,
        // before the clear and before the roadmap: entries filed against it would
        // point at nothing after a restart.
        var resolver = new RepositoryIdResolver(repositories);
        var resolvedEntries = new List<EntryTextParser.ParsedEntry>(parsedEntries.Count);
        foreach (var parsed in parsedEntries)
        {
            var resolved = ResolveRepos(parsed, resolver, command.RepoMatches);
            Error? failure = resolved switch
            {
                Ok<EntryTextParser.ParsedEntry>(var entry) => Resolved(entry),
                Failure { Error: var error } => error,
            };
            if (failure is { } failed) return failed;
        }

        parsedEntries = resolvedEntries;

        // One change set for the whole import (local ADR 0086 §7): the tasks it
        // writes and the roadmap plan it lays out are taken back together. Opened
        // here, after the last refusal, so a refused import records nothing. An import
        // an Inbox decision makes joins that decision's change set instead.
        using var change = JoinsCurrent(command) ? default : ChangeContext.Enter(ImportChangeSet(parsedAll));

        // Tasks first, then the roadmap, so placement reads the effort this import
        // just gathered rather than the previous version's.
        var tasks = parsedEntries.Count == 0
            ? TaskHalf.None
            : await ImportTasksAsync(parsedEntries, command, cancellationToken);

        var roadmap = await LayOutOnRoadmapAsync(planEntries, parsedEntries, levels, command, cancellationToken);

        var archived = ArchivedRepositoriesNamed(parsedEntries);

        return new ImportPlan.Response(
            tasks.Created,
            tasks.Replaced,
            tasks.Updated,
            tasks.Skipped,
            tasks.Removed,
            tasks.Entries,
            roadmap,
            unresolvedTaskDependencies.Count == 0 ? null : unresolvedTaskDependencies,
            archived.Count == 0 ? null : archived,
            NullWhenEmpty(tasks.UpdatedEntries),
            NullWhenEmpty(tasks.ArchivedEntries),
            NullWhenEmpty(tasks.SkippedEntries));

        static IReadOnlyList<TaskView>? NullWhenEmpty(IReadOnlyList<TaskView> views) => views.Count == 0 ? null : views;

        // Null once the entry is kept, so the next one is resolved.
        Error? Resolved(EntryTextParser.ParsedEntry entry)
        {
            resolvedEntries.Add(entry);
            return null;
        }
    }

    /// <summary>
    /// The archived repositories the resolved entries are filed under, in the order the
    /// plan first names them. An entry naming one is filed there all the same and the
    /// repository stays archived — registering a known repository never unarchives it
    /// (local ADR 0102) — so the report is the only place the reader learns of it.
    /// </summary>
    private List<string> ArchivedRepositoriesNamed(IEnumerable<EntryTextParser.ParsedEntry> resolved) =>
        [.. resolved
            .SelectMany(parsed => parsed.RepoIds ?? [])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(repositories.Resolve)
            .Where(repository => repository is { IsArchived: true })
            .Select(repository => repository!.Id)];

    /// <summary>
    /// The task half, exactly as ADR 0096 has it: the shared tag, what happens to the
    /// unstarted steps (<see cref="ImportPlan.UnstartedSteps"/>), and the two-pass <c>after:</c>.
    /// </summary>
    private async Task<TaskHalf> ImportTasksAsync(
        List<EntryTextParser.ParsedEntry> parsedEntries,
        ImportPlan.Command command,
        CancellationToken cancellationToken)
    {
        var sourceInboxId = command.SourceInboxId;
        var sourceInboxIds = command.SourceInboxIds;
        var inPlace = command.Unstarted is ImportPlan.UnstartedSteps.UpdateInPlace;
        var planIdOf = PlanIds(parsedEntries, inPlace);

        string? SourceOf(EntryTextParser.ParsedEntry parsed) =>
            sourceInboxIds is not null
            && parsed.ImportItemId is { } itemId
            && sourceInboxIds.TryGetValue(itemId, out var own)
                ? own
                : sourceInboxId;

        var existing = await entries.ListAsync(cancellationToken);

        var planIds = parsedEntries.Select(planIdOf).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var unstarted = existing.Where(entry => IsUnstartedStepOf(planIds, entry) && (!inPlace || IsImported(entry))).ToList();

        if (!inPlace && unstarted.Count > 0)
        {
            await ClearAsync(unstarted, cancellationToken);
            existing = [.. existing.Except(unstarted)];
        }

        // Which of the unstarted entries this version can still be recognized as
        // having rewritten, rather than simply dropped. Read before pass 1 so
        // the counts can tell a replacement from a create — ImportPlan.Response
        // says why that distinction is worth keeping. Keyed by plan as well, since
        // the store may hold a step of the same id under two plans. The value is the
        // status the step keeps when its text states none; where the store holds
        // two copies of one step, one held at draft is enough to keep it held.
        var unstartedStatuses = unstarted
            .Where(entry => !string.IsNullOrWhiteSpace(entry.ImportItemId))
            .GroupBy(entry => (entry.ImportPlanId, entry.ImportItemId!))
            .ToDictionary(copies => copies.Key, copies => copies.Any(copy => copy.Status is EntryStatus.Draft) ? EntryStatus.Draft : EntryStatus.Ready);

        // Pass 1: resolve each parsed entry's identity against what is left
        // standing, before anything about the batch is written. None of the
        // entries has a real id yet — see ADR 0096 — so this is the only place
        // that link can be made.
        var outcomes = new List<Outcome>(parsedEntries.Count);
        var nextOrder = existing.Count;

        foreach (var parsed in parsedEntries)
        {
            TaskItem? match = null;
            var planId = planIdOf(parsed);
            if (planId is not null && !string.IsNullOrWhiteSpace(parsed.ImportItemId))
            {
                var copies = existing.Where(e =>
                    string.Equals(e.ImportPlanId, planId, StringComparison.Ordinal)
                    && string.Equals(e.ImportItemId, parsed.ImportItemId, StringComparison.Ordinal));
                match = inPlace ? copies.Where(IsImported).MinBy(InPlaceRank) : copies.FirstOrDefault();
            }

            if (match is null)
            {
                // The prompt as this version of the plan writes it: either new,
                // or written again in place of the copy just cleared.
                EntryStatus? replacedStatus =
                    parsed.ImportItemId is { } id && unstartedStatuses.TryGetValue((planId, id), out var status) ? status : null;
                outcomes.Add(Outcome.ForCreate(parsed, CreateEntry(parsed, nextOrder++, SourceOf(parsed), replacedStatus)));
            }
            else if (match.IsCompleted || match.Status is EntryStatus.Done or EntryStatus.Archived)
            {
                // A later plan version does not reopen finished work — neither
                // an entry the person has ticked off nor one whose status says the
                // work is over. Both, because they are two facts now: a Done
                // entry left unticked is still finished work, and an entry ticked
                // while still In progress is still off the person's list.
                outcomes.Add(Outcome.ForSkip(parsed, match));
            }
            else
            {
                // Work already under way, or in an in-place import a step nobody
                // has started. Brought up to date in place rather than replaced
                // out from under whoever picked it up.
                outcomes.Add(Outcome.ForUpdate(parsed, match));
            }
        }

        // What an in-place import leaves unmatched: the steps this version dropped, those
        // stored without an `id:`, and a second copy of a step. Archived, never deleted.
        List<TaskItem> archived = inPlace ? [.. unstarted.Except(outcomes.Select(outcome => outcome.Entry))] : [];
        foreach (var entry in archived)
        {
            // Outright: the lifecycle draws no move from draft or ready to archived.
            entry.OverrideStatus(EntryStatus.Archived, TaskEntryFields.LocalToday(_clock));
            await entries.SaveAsync(entry, cancellationToken);
        }

        // A dependency on an entry that this run skips or updates is still a
        // real dependency — the local id it names already resolved to a real
        // entry, one this run simply leaves untouched.
        var localIds = outcomes
            .Where(outcome => !string.IsNullOrWhiteSpace(outcome.Parsed.ImportItemId))
            .ToDictionary(outcome => outcome.Parsed.ImportItemId!, outcome => outcome.RealId, StringComparer.Ordinal);

        // What a value the document itself does not name may still mean: a step
        // an earlier import of this plan already created. Read once for the run
        // — the store does not change under pass 2 — and over what is left
        // standing, so a step this version just cleared cannot be resolved to. In place,
        // that is every archived step of these plans: one dropped by an earlier call reads
        // as one dropped by this call, so sending a document twice stores the same `after:`.
        var stored = existing
            .Where(entry => !inPlace || entry.Status is not EntryStatus.Archived || entry.ImportPlanId is not { } owner || !planIds.Contains(owner))
            .Select(entry => new DependencyResolution.Candidate(entry.Id, entry.ImportItemId, entry.ImportPlanId))
            .ToList();

        var created = 0;
        var replaced = 0;
        var resultEntries = new List<TaskView>();
        var updatedEntries = new List<TaskView>();
        var skippedEntries = new List<TaskView>();

        // Pass 2: resolve depends_on against the map just built, then persist.
        foreach (var outcome in outcomes)
        {
            if (outcome.Kind is OutcomeKind.Skip)
            {
                skippedEntries.Add(outcome.Entry.ToView());
                continue;
            }

            // A value found in the map was a same-document local id and is
            // rewritten to the real id it resolved to. Anything else is asked of
            // the store next — the `id:` of a step this plan brought in before
            // (see DependencyResolution for the order it is asked in) — and only
            // what neither knows is written through as a real, already-existing
            // backlog_item_id, unchanged from ordinary `after:` behaviour.
            var planId = planIdOf(outcome.Parsed);
            var resolvedDependsOn = DependencyResolution.ResolveAll(
                (outcome.Parsed.DependsOn ?? [])
                    .Select(id => localIds.TryGetValue(id, out var real) ? real.ToString() : id),
                stored,
                planId,
                outcome.Parsed.Tags);

            var entry = outcome.Entry;

            if (outcome.Kind is OutcomeKind.Create)
            {
                entry.SetDependsOn(resolvedDependsOn);
                entry.SetImportPlanId(planId);
                entry.SetDevbookReferences(outcome.Parsed.DevbookReferences);

                await entries.SaveAsync(entry, cancellationToken);
                resultEntries.Add(entry.ToView());

                if (outcome.Parsed.ImportItemId is { } itemId && unstartedStatuses.ContainsKey((planId, itemId))) replaced++;
                else created++;
            }
            else
            {
                // Read before the fields are applied: the text may tick the step.
                EntryStatus? heldStatus =
                    IsUnstarted(entry) && unstartedStatuses.TryGetValue((planId, outcome.Parsed.ImportItemId!), out var held) ? held : null;

                // A block somebody set by hand is kept unless the plan itself writes
                // a `blocked:` token. ApplyToExisting reads an absent token as
                // "unblock", which is right for the editor and wrong here: a plan
                // never knew the step was blocked, so a re-import of it is not a
                // person saying the obstacle is gone. The same rule the Devbook
                // references follow below, applied before the shared helper runs.
                TaskEntryFields.ApplyToExisting(entry, outcome.Parsed with
                {
                    DependsOn = resolvedDependsOn,
                    BlockedSince = outcome.Parsed.BlockedSince ?? entry.BlockedSince,
                    WaitingFor = outcome.Parsed.WaitingFor ?? entry.WaitingFor
                });
                if ((outcome.Parsed.Status ?? heldStatus) is { } status) entry.OverrideStatus(status, TaskEntryFields.LocalToday(_clock));

                // The plan says what the step is about when it writes a `devbook:`
                // token, and then the list is the plan's — set whole, like every
                // field above. An entry with no token says nothing about it: a
                // re-import of a plan that names no chapter must not clear the
                // chapters somebody picked for the step since. The
                // ordinary text save never does this, which is why it is here and
                // not in TaskEntryFields: that helper is shared with the editor.
                if (outcome.Parsed.DevbookReferences is { Count: > 0 } references)
                {
                    entry.SetDevbookReferences(references);
                }

                await entries.SaveAsync(entry, cancellationToken);
                var view = entry.ToView();
                resultEntries.Add(view);
                updatedEntries.Add(view);
            }
        }

        // The prompts this version of the plan has stopped asking for: archived in place,
        // or cleared and not written again.
        var removed = inPlace ? archived.Count : unstarted.Count - replaced;

        return new TaskHalf(created, replaced, removed, resultEntries, updatedEntries, [.. archived.Select(entry => entry.ToView())], skippedEntries);
    }

    /// <summary>
    /// The roadmap half: the document's <c>plan</c> entries, or — with "Lay out on the
    /// roadmap" on and none written — one made-up entry per plan tag its tasks carry, handed
    /// across with the effort gathered under every tag either kind names. A task-only import
    /// with plan tags crosses too, with no entries. Null when nothing crossed and there is
    /// nothing to say.
    /// </summary>
    /// <remarks>Decision: local ADR 0096 §5</remarks>
    private async Task<RoadmapIntakeResultDto?> LayOutOnRoadmapAsync(
        List<EntryTextParser.ParsedEntry> planEntries,
        List<EntryTextParser.ParsedEntry> taskEntries,
        LocalIds levels,
        ImportPlan.Command command,
        CancellationToken cancellationToken)
    {
        var skipped = new List<string>();
        var effortIgnored = new List<string>();
        var unresolved = new List<ImportUnresolvedDependencyDto>();
        var entriesToLayOut = new List<RoadmapPlanEntryDto>();

        foreach (var plan in planEntries)
        {
            // Exactly one plan tag: it is the one thing a later task-level import
            // finds the item by, so none is guessed (ruling 2).
            var tags = PlanTags(plan.Tags);
            if (tags.Count != 1)
            {
                skipped.Add(plan.Title.Trim());
                continue;
            }

            if (plan.Effort is not null) effortIgnored.Add(plan.Title.Trim());

            var after = new List<string>();
            foreach (var value in plan.DependsOn ?? [])
            {
                if (levels.IsTaskOnly(value)) unresolved.Add(new ImportUnresolvedDependencyDto(plan.ImportItemId ?? tags[0], value));
                else after.Add(value);
            }

            entriesToLayOut.Add(new RoadmapPlanEntryDto(
                plan.Title.Trim(),
                tags[0],
                plan.ImportItemId,
                MatchRepos(plan.RepoIds, command.RepoMatches),
                plan.Priority,
                plan.DueOn,
                after,
                string.IsNullOrWhiteSpace(plan.Body) ? null : plan.Body,
                KnowledgeRefs(plan.DevbookReferences)));
        }

        var taskTags = taskEntries
            .SelectMany(entry => PlanTags(entry.Tags))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Only for a document that wrote no `plan` entry: one that did has said which
        // items it means, and a made-up one beside them would be a guess.
        var layOutIfMissing = command.LayOutOnRoadmap && planEntries.Count == 0
            ? [.. taskTags.Select(tag => Synthesise(tag, taskEntries))]
            : new List<RoadmapPlanEntryDto>();

        RoadmapIntakeResultDto laidOut;
        if (entriesToLayOut.Count == 0 && layOutIfMissing.Count == 0 && taskTags.Count == 0)
        {
            laidOut = RoadmapIntakeResultDto.Empty;
        }
        else if (roadmap is null)
        {
            // A host that composed no roadmap. The tasks are in; say what was not.
            laidOut = entriesToLayOut.Count > 0 || layOutIfMissing.Count > 0
                ? RoadmapIntakeResultDto.Refused(RoadmapUnavailable)
                : RoadmapIntakeResultDto.Empty;
        }
        else
        {
            var gathered = await GatherEffortAsync(entriesToLayOut.Select(entry => entry.Tag).Concat(taskTags), cancellationToken);
            laidOut = await roadmap.LayOutAsync(
                new RoadmapPlanIntakeRequestDto(entriesToLayOut, layOutIfMissing, gathered),
                cancellationToken);
        }

        var result = laidOut with
        {
            Skipped = [.. skipped, .. laidOut.Skipped],
            EffortIgnored = [.. effortIgnored, .. laidOut.EffortIgnored],
            UnresolvedDependencies = [.. unresolved, .. laidOut.UnresolvedDependencies]
        };

        return IsQuiet(result) ? null : result;
    }

    /// <summary>
    /// What the stored tasks register under each tag, read after this import wrote
    /// its own — the same gather the roadmap's rollup makes: by tag with the plan
    /// sigil lifted, ignoring case, finished work included, tombstones not.
    /// </summary>
    private async Task<List<RoadmapPlanEffortDto>> GatherEffortAsync(
        IEnumerable<string> tags,
        CancellationToken cancellationToken)
    {
        var stored = await entries.ListAsync(cancellationToken);

        return
        [
            .. tags
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(tag =>
                {
                    var slug = Bare(tag);
                    var under = stored
                        .Where(entry => entry.Tags.Any(carried => string.Equals(Bare(carried), slug, StringComparison.OrdinalIgnoreCase)))
                        .ToList();

                    return new RoadmapPlanEffortDto(tag, under.Sum(entry => entry.Effort ?? 0), under.Count(entry => entry.Effort is null));
                })
        ];
    }

    /// <summary>The one entry "Lay out on the roadmap" makes up for a plan tag: titled
    /// from the tag, its repository scope the union of the <c>repo:</c> values of the
    /// document's tasks carrying it.</summary>
    private static RoadmapPlanEntryDto Synthesise(string tag, List<EntryTextParser.ParsedEntry> taskEntries)
    {
        var repos = taskEntries
            .Where(entry => entry.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase))
            .SelectMany(entry => entry.RepoIds ?? [])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new RoadmapPlanEntryDto(TitleFromTag(tag), tag, null, repos, null, null, [], null);
    }

    /// <summary><c>+roadmap-imported-plans</c> reads as "Roadmap imported plans".</summary>
    internal static string TitleFromTag(string tag)
    {
        var words = Bare(tag).Replace('-', ' ').Replace('_', ' ').Trim();
        return words.Length == 0 ? tag : char.ToUpperInvariant(words[0]) + words[1..];
    }

    /// <summary>A plan entry's <c>repo:</c> values as the reader matched them in the
    /// dialog, else as written. Never resolved against the registry and never
    /// registered: an item needs no <c>repo_id</c>, and an alias the registry does not
    /// hold is the roadmap's ordinary unresolved state (ruling 2).</summary>
    private static List<string> MatchRepos(IReadOnlyList<string>? names, IReadOnlyDictionary<string, string>? matches) =>
    [
        .. (names ?? [])
            .Select(name => matches is not null && matches.TryGetValue(name, out var matched) && !string.IsNullOrWhiteSpace(matched)
                ? matched.Trim()
                : name.Trim())
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
    ];

    /// <summary>The rule the Import dialog's preview counts by, so the two cannot
    /// disagree.</summary>
    private static IReadOnlyList<string> PlanTags(IEnumerable<string> tags) => ImportPlanPreview.PlanTags(tags);

    /// <summary>
    /// Whether the import writes under the change set already current rather than one of
    /// its own: an import routed from the Inbox (<see cref="ImportPlan.Command.SourceInboxId"/>
    /// or <see cref="ImportPlan.Command.SourceInboxIds"/>) is the home a triage decision
    /// makes, and that decision's change set — the item and the plan it became — is taken
    /// back as one (local ADR 0086 §7). An Inbox import with no change set current still
    /// opens its own.
    /// </summary>
    internal static bool JoinsCurrent(ImportPlan.Command command) =>
        ChangeContext.Current is not null
        && (command.SourceInboxId is not null || command.SourceInboxIds is { Count: > 0 });

    /// <summary>
    /// The change set an import writes under, labelled "Import of +tag" by the plan
    /// tags its entries carry (local ADR 0086 §7). A new one even when a change set is
    /// current, so the import is restorable on its own, but by the same actor: an
    /// agent's import keeps its caller, session and correlation id, and an import from
    /// an entry point that named nobody is filed under an unknown writer.
    /// </summary>
    internal static ChangeSet ImportChangeSet(IEnumerable<EntryTextParser.ParsedEntry> parsed)
    {
        var tags = PlanTags(parsed.SelectMany(entry => entry.Tags));
        var label = tags.Count == 0 ? "Import of a plan" : $"Import of {string.Join(", ", tags)}";

        var current = ChangeContext.Current;
        var fresh = ChangeSet.Start(current?.Actor ?? ChangeActor.Unknown, label);

        return current is null
            ? fresh
            : fresh with { Caller = current.Caller, SessionId = current.SessionId, CorrelationId = current.CorrelationId };
    }

    private static string Bare(string tag) => tag.StartsWith('+') ? tag[1..] : tag;

    private static bool IsQuiet(RoadmapIntakeResultDto result) =>
        result is { Created: 0, Updated: 0, Relengthened: 0, Refusal: null }
        && result.Skipped.Count == 0
        && result.EffortIgnored.Count == 0
        && result.AmbiguousTags.Count == 0
        && result.UnresolvedDependencies.Count == 0;

    /// <summary>Drops a task-level <c>after:</c> that names a <c>plan</c> entry of this
    /// document and no task, reporting it.</summary>
    private static EntryTextParser.ParsedEntry DropCrossLevel(
        EntryTextParser.ParsedEntry parsed,
        LocalIds levels,
        List<ImportUnresolvedDependencyDto> unresolved)
    {
        if ((parsed.DependsOn?.Count ?? 0) == 0) return parsed;

        var kept = new List<string>();
        foreach (var value in parsed.DependsOn!)
        {
            if (levels.IsPlanOnly(value)) unresolved.Add(new ImportUnresolvedDependencyDto(parsed.ImportItemId ?? parsed.Title.Trim(), value));
            else kept.Add(value);
        }

        return kept.Count == parsed.DependsOn!.Count ? parsed : parsed with { DependsOn = kept };
    }

    /// <summary>
    /// The names each level of the document answers to in <c>after:</c>: a task entry
    /// by its <c>id:</c>; a <c>plan</c> entry by its <c>id:</c> and by its tag. An id compares
    /// ordinally, as every id in Import does; a tag in any case, with or without its sigil.
    /// </summary>
    private sealed class LocalIds
    {
        private readonly HashSet<string> _tasks = new(StringComparer.Ordinal);
        private readonly HashSet<string> _plans = new(StringComparer.Ordinal);
        private readonly HashSet<string> _planTags = new(StringComparer.OrdinalIgnoreCase);

        public static LocalIds Of(
            IEnumerable<EntryTextParser.ParsedEntry> taskEntries,
            IEnumerable<EntryTextParser.ParsedEntry> planEntries)
        {
            var ids = new LocalIds();

            foreach (var task in taskEntries)
            {
                if (!string.IsNullOrWhiteSpace(task.ImportItemId)) ids._tasks.Add(task.ImportItemId);
            }

            foreach (var plan in planEntries)
            {
                if (!string.IsNullOrWhiteSpace(plan.ImportItemId)) ids._plans.Add(plan.ImportItemId);
                foreach (var tag in PlanTags(plan.Tags)) ids._planTags.Add(Bare(tag));
            }

            return ids;
        }

        public bool IsPlanOnly(string value) => NamesPlan(value.Trim()) && !_tasks.Contains(value.Trim());

        public bool IsTaskOnly(string value) => _tasks.Contains(value.Trim()) && !NamesPlan(value.Trim());

        private bool NamesPlan(string value) => _plans.Contains(value) || _planTags.Contains(Bare(value));
    }

    /// <summary>What the task half did, as the counts and lists the result reports.</summary>
    private sealed record TaskHalf(
        int Created,
        int Replaced,
        int Removed,
        IReadOnlyList<TaskView> Entries,
        IReadOnlyList<TaskView> UpdatedEntries,
        IReadOnlyList<TaskView> ArchivedEntries,
        IReadOnlyList<TaskView> SkippedEntries)
    {
        public static TaskHalf None { get; } = new(0, 0, 0, [], [], [], []);

        public int Updated => UpdatedEntries.Count;

        public int Skipped => SkippedEntries.Count;
    }

    /// <summary>Whether nobody has started <paramref name="entry"/>: draft or ready, and not
    /// ticked off. A ticked entry is finished work whatever its status says.</summary>
    private static bool IsUnstarted(TaskItem entry) =>
        entry.Status is EntryStatus.Draft or EntryStatus.Ready && !entry.IsCompleted;

    /// <summary>Whether <paramref name="entry"/> is an unstarted step an import brought in under one of <paramref name="planIds"/>.</summary>
    private static bool IsUnstartedStepOf(HashSet<string> planIds, TaskItem entry) =>
        entry.ImportPlanId is { } planId && planIds.Contains(planId) && IsUnstarted(entry);

    /// <summary>Whether an import brought <paramref name="entry"/> in. The linked-task sync writes a plan id
    /// too, from a source's label, so the id alone does not say so.</summary>
    /// <remarks>Term: .devbook/domain/work/domain.task.md#source-ref</remarks>
    private static bool IsImported(TaskItem entry) => entry.ImportPlanId is not null && entry.SourceRef is null;

    /// <summary>Which stored copy of one step an in-place import takes, lowest first: work begun or
    /// finished, then an unstarted copy, then an archived one. Archived is last because an earlier
    /// call archives the spare copies, and one of those must not then hide the step itself.</summary>
    private static int InPlaceRank(TaskItem copy) =>
        copy.Status is EntryStatus.Archived ? 2 : IsUnstarted(copy) ? 1 : 0;

    /// <summary>
    /// Clears the previous version of this plan: every stored entry carrying the
    /// plan's <c>import_plan_id</c> that is still <see cref="EntryStatus.Draft"/> or
    /// <see cref="EntryStatus.Ready"/> is tombstoned before the new version is written.
    /// <para>
    /// Clearing first, not matching each entry in place, because an entry without an <c>id:</c>
    /// matches nothing. Tombstoned, not deleted, so another device's sync cannot bring it back.
    /// </para></summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-re-import-replaces-the-plans-unstarted-tasks</remarks>
    private async Task ClearAsync(IReadOnlyList<TaskItem> unstarted, CancellationToken cancellationToken)
    {
        foreach (var entry in unstarted)
        {
            entry.MarkDeleted();
            await entries.SaveAsync(entry, cancellationToken);
        }
    }

    /// <summary>Constructs a new entry from a parsed segment the way every
    /// text-save does, then sets Import's default status: Draft for an entry drafted
    /// from an inbox item whatever its text says; else, when its text states none,
    /// <paramref name="replacedStatus"/>, or Ready where that is null because the entry
    /// replaces no stored copy.
    /// <para>
    /// Kept here rather than in <see cref="TaskEntryFields.CreateFrom"/> because that helper is
    /// shared with the hand-typed path, whose default stays Draft. The inbox rule keys on
    /// <paramref name="sourceInboxId"/>, never on the text, so a model's plan cannot lift it.
    /// </para></summary>
    /// <remarks>Rules: .devbook/domain/work/requirements.task.md#requirement-an-entry-stating-no-status-arrives-ready,
    /// .devbook/domain/work/requirements.task.md#requirement-a-replaced-entry-stating-no-status-keeps-its-tasks-status,
    /// .devbook/domain/work/requirements.task.md#requirement-an-entry-drafted-from-an-inbox-item-arrives-as-a-draft</remarks>
    private TaskItem CreateEntry(EntryTextParser.ParsedEntry parsed, int order, string? sourceInboxId, EntryStatus? replacedStatus)
    {
        var entry = TaskEntryFields.CreateFrom(parsed, order, _clock, sourceInboxId);

        if (sourceInboxId is not null) entry.OverrideStatus(EntryStatus.Draft, TaskEntryFields.LocalToday(_clock));
        else if (parsed.Status is null) entry.OverrideStatus(replacedStatus ?? EntryStatus.Ready, TaskEntryFields.LocalToday(_clock));

        return entry;
    }

    /// <summary>The first <c>id:</c> two entries in the document both claim, or
    /// null when every one of them is its own. Read before pass 1 rather than
    /// discovered by the dictionary that pass 2 needs, so a plan Import cannot act
    /// on is refused with nothing constructed and nothing saved.
    /// <para>
    /// Ordinal, matching how the same value is compared against a stored
    /// <c>import_item_id</c> further down: an id that would not match itself on a
    /// re-import is not the same id here either.
    /// </para></summary>
    private static string? FirstDuplicateItemId(IReadOnlyList<EntryTextParser.ParsedEntry> parsedEntries)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var parsed in parsedEntries)
        {
            if (string.IsNullOrWhiteSpace(parsed.ImportItemId)) continue;
            if (!seen.Add(parsed.ImportItemId)) return parsed.ImportItemId;
        }

        return null;
    }

    /// <summary>The refusal for the first entry a later version could not match, naming it, or
    /// null when each has an <c>id:</c> and a plan id.</summary>
    private static Error? FirstUnmatchable(IReadOnlyList<EntryTextParser.ParsedEntry> parsedEntries)
    {
        var planIdOf = PlanIds(parsedEntries, inPlace: true);

        foreach (var parsed in parsedEntries)
        {
            if (string.IsNullOrWhiteSpace(parsed.ImportItemId)) return MissingItemId(parsed.Title.Trim());
            if (planIdOf(parsed) is null) return MissingPlanTag(parsed.Title.Trim());
        }

        return null;
    }

    /// <summary>The refusal for the first step without a match of its own that an unarchived entry holds, one no
    /// import brought in or one filed under another plan id, or null when there is none.</summary>
    private static Error? FirstHeldElsewhere(IReadOnlyList<EntryTextParser.ParsedEntry> parsedEntries, IReadOnlyList<TaskItem> existing)
    {
        var planIdOf = PlanIds(parsedEntries, inPlace: true);

        foreach (var parsed in parsedEntries)
        {
            var planId = planIdOf(parsed)!;
            var carriers = existing.Where(entry => string.Equals(entry.ImportItemId, parsed.ImportItemId, StringComparison.Ordinal)).ToList();
            if (carriers.Any(entry => IsImported(entry) && string.Equals(entry.ImportPlanId, planId, StringComparison.Ordinal))) continue;

            var held = carriers.FirstOrDefault(entry =>
                entry.Status is not EntryStatus.Archived && entry.Tags.Contains(planId, StringComparer.Ordinal));
            if (held is null) continue;

            return IsImported(held)
                ? StepUnderAnotherPlan(parsed.ImportItemId!, held.Title, held.Id, held.ImportPlanId!)
                : StepNotImported(parsed.ImportItemId!, held.Title, held.Id);
        }

        return null;
    }

    /// <summary>The first <c>devbook:</c> value an entry wrote that names no page,
    /// or null when every one does. Read before pass 1 for the reason
    /// <see cref="FirstDuplicateItemId"/> is.</summary>
    private static string? FirstInvalidDevbookReference(IReadOnlyList<EntryTextParser.ParsedEntry> parsedEntries) =>
        parsedEntries
            .SelectMany(parsed => parsed.DevbookReferences ?? [])
            .FirstOrDefault(reference => !TaskDevbookReference.TryParse(reference, out _));

    /// <summary>
    /// The first <c>devbook:</c> value a <c>plan</c> entry that will be laid out wrote
    /// that names neither a page nor a note in the Brain, or null when every one does.
    /// <para>
    /// Only the entries with exactly one plan tag are asked: the others are skipped and
    /// reported, so one of them cannot refuse a document whose tasks would otherwise go down.
    /// </para>
    /// </summary>
    /// <remarks>Decision: local ADR 0092 §13</remarks>
    private static string? FirstInvalidKnowledgeReference(IReadOnlyList<EntryTextParser.ParsedEntry> planEntries) =>
        planEntries
            .Where(parsed => PlanTags(parsed.Tags).Count == 1)
            .SelectMany(parsed => parsed.DevbookReferences ?? [])
            .FirstOrDefault(reference => !BrainNoteAddress.TryParse(reference, out _) && !TaskDevbookReference.TryParse(reference, out _));

    /// <summary>
    /// A <c>plan</c> entry's <c>devbook:</c> values as the item's Knowledge Refs, in
    /// the order written: a repository chapter in the spelling a task stores, a Brain
    /// address as the person wrote it. Already checked by
    /// <see cref="FirstInvalidKnowledgeReference"/>, so each one reads.
    /// </summary>
    private static IReadOnlyList<string> KnowledgeRefs(IReadOnlyList<string>? references) =>
        [.. (references ?? [])
            .Select(reference => BrainNoteAddress.Is(reference)
                ? reference.Trim()
                : TaskDevbookReference.TryParse(reference, out var chapter) ? chapter.Value : reference.Trim())];

    /// <summary>The plan id of each entry of the document: the tag they all share, else the entry's own
    /// (<see cref="SharedTag"/>, <see cref="OwnPlanTag"/>), or null for none. In place, always the entry's
    /// own one <c>+</c> tag: a shared one changes with a single step's tags, and an agent has no preview to show it.</summary>
    /// <remarks>Decision: local ADR 0096 §2</remarks>
    private static Func<EntryTextParser.ParsedEntry, string?> PlanIds(IReadOnlyList<EntryTextParser.ParsedEntry> parsedEntries, bool inPlace)
    {
        if (inPlace) return OwnPlanTag;

        var sharedTag = SharedTag(parsedEntries);
        return parsed => sharedTag ?? OwnPlanTag(parsed);
    }

    /// <summary>The one plan tag every parsed entry has in common — the
    /// <c>+tag</c> written with its sigil, or for a legacy plan the bare
    /// <c>#tag</c> — or null when there is none. Per ADR 0096 this becomes
    /// <c>import_plan_id</c> —
    /// there is no separate plan-id field or wrapper document. An entry pasted
    /// without a shared tag still imports; it just cannot be matched by a later
    /// re-import.</summary>
    private static string? SharedTag(IReadOnlyList<EntryTextParser.ParsedEntry> parsedEntries)
    {
        IEnumerable<string>? shared = null;
        foreach (var parsed in parsedEntries)
        {
            shared = shared is null ? parsed.Tags : shared.Intersect(parsed.Tags, StringComparer.Ordinal);
        }

        if (shared is null) return null;

        // The plan tag is the one written with its sigil, and it is the plan's
        // identity whichever other tags every entry happens to share: a batch
        // whose entries all carry `+release-q4` and `#deploy` is the release-q4
        // plan, not the deploy one. A batch with no sigilled tag is a legacy
        // plan, identified by the bare tag it was written with.
        var candidates = shared.ToList();
        return candidates.FirstOrDefault(tag => tag.StartsWith('+')) ?? candidates.FirstOrDefault();
    }

    /// <summary>An entry's own plan when the document shares no tag: the one
    /// <c>+tag</c> it carries, or null when it carries none or several.
    /// <para>
    /// A roadmap document holds several plans and the task entries under them, so
    /// nothing is common to every entry — and without this each of those entries had
    /// no plan id, and every re-import of the document wrote all of them again. The
    /// sigil is what makes the fallback safe: a <c>+tag</c> names a plan, so an entry
    /// wearing exactly one belongs to that plan unambiguously. A general <c>#tag</c>
    /// is only a plan id when every entry shares it, as ADR 0096 always had it.
    /// </para></summary>
    private static string? OwnPlanTag(EntryTextParser.ParsedEntry parsed)
    {
        var planTags = parsed.Tags.Where(tag => tag.StartsWith('+')).Distinct(StringComparer.Ordinal).ToList();

        return planTags.Count == 1 ? planTags[0] : null;
    }

    /// <summary>
    /// Leaves out each <c>devbook:</c> value opening with <c>#</c> that is not a Brain address:
    /// it is another application's own, names no repository file, and is no mistake of the plan's.
    /// </summary>
    /// <remarks>Decision: local ADR 0096 §2</remarks>
    private static EntryTextParser.ParsedEntry WithoutForeignAddresses(EntryTextParser.ParsedEntry parsed) =>
        parsed with
        {
            DevbookReferences = [.. (parsed.DevbookReferences ?? []).Where(reference => !reference.StartsWith('#') || BrainNoteAddress.Is(reference))]
        };

    /// <summary>Applies the dialog's default repository to a parsed entry that
    /// named none of its own. The <c>repo:</c> token in the entry's own text is
    /// always the stronger signal — a plan mixing repositories still works —
    /// so this only fills a gap the parser left empty, it never overrides.</summary>
    private static EntryTextParser.ParsedEntry ApplyDefaultRepo(EntryTextParser.ParsedEntry parsed, string? defaultRepo)
    {
        if (string.IsNullOrWhiteSpace(defaultRepo) || (parsed.RepoIds?.Count ?? 0) > 0) return parsed;

        return parsed with { RepoIds = [defaultRepo] };
    }

    /// <summary>
    /// Turns the repository names an entry wrote into the ids the workspace stores,
    /// registering any the registry does not know; an entry naming none is left untouched.
    /// A failure when a name had to be registered and the registry could not keep it.
    /// <para>
    /// Runs over every entry, not only the ones the dialog flagged: a name that already matches
    /// costs one lookup. The rule lives in <see cref="RepositoryIdResolver"/>, shared with the
    /// text-save path so the two cannot disagree about what a <c>repo:</c> value means.
    /// </para></summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-an-unknown-repository-is-registered-before-its-task</remarks>
    private static Result<EntryTextParser.ParsedEntry> ResolveRepos(
        EntryTextParser.ParsedEntry parsed,
        RepositoryIdResolver resolver,
        IReadOnlyDictionary<string, string>? matches)
    {
        if ((parsed.RepoIds?.Count ?? 0) == 0) return parsed;

        return resolver.ResolveOrRegister(parsed.RepoIds, matches) switch
        {
            Ok<IReadOnlyList<string>>(var repoIds) => parsed with { RepoIds = repoIds },
            Failure failure => failure,
        };
    }

    private enum OutcomeKind { Create, Update, Skip }

    /// <summary>What pass 1 decided about one parsed entry, and the real
    /// aggregate that decision resolved to — already loaded for an update or a
    /// skip, freshly constructed (with its real id already assigned) for a
    /// create.</summary>
    private sealed class Outcome
    {
        public required EntryTextParser.ParsedEntry Parsed { get; init; }
        public required OutcomeKind Kind { get; init; }
        public required TaskItem Entry { get; init; }

        public Guid RealId => Entry.Id;

        public static Outcome ForCreate(EntryTextParser.ParsedEntry parsed, TaskItem entry) =>
            new() { Parsed = parsed, Kind = OutcomeKind.Create, Entry = entry };

        public static Outcome ForUpdate(EntryTextParser.ParsedEntry parsed, TaskItem entry) =>
            new() { Parsed = parsed, Kind = OutcomeKind.Update, Entry = entry };

        public static Outcome ForSkip(EntryTextParser.ParsedEntry parsed, TaskItem entry) =>
            new() { Parsed = parsed, Kind = OutcomeKind.Skip, Entry = entry };
    }
}
