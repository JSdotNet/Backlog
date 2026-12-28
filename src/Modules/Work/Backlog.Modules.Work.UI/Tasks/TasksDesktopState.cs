using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Infrastructure.Copilot;
using Backlog.Infrastructure.GitHub;
using Backlog.SharedKernel.Devbook;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Changes;

using System.Globalization;

using Backlog.UI.Components.Badges;
using Backlog.UI.Components.Feedback;
using Backlog.SharedKernel.Markdown;
using Backlog.UI.Components.Tasks;

namespace Backlog.Modules.Work.UI.Tasks;

/// <summary>
/// Persistence state for the quick-edit list, per the save-state indicator
/// vocabulary in
/// <c>.devbook/design/interaction-guidelines.md#save-state-indicator-vocabulary</c>.
/// Offline/Conflict states are out of scope here because this desktop slice
/// talks to a single local file store with no sync layer yet.
/// </summary>
public enum AppSaveState
{
    /// <summary>Nothing in flight and nothing recently landed, so the band stays
    /// quiet rather than reporting a save nobody asked about.
    /// <para>
    /// It exists because the indicator moved. While it sat in Home's header it was
    /// only ever on screen beside the list it was talking about, and a latched
    /// "Saved" cost nothing. It is the app shell's footer now — every route,
    /// including Settings — and <c>Saved</c> "MUST NOT nag" is the vocabulary
    /// chapter's own wording for exactly that: a band asserting something about a
    /// screen the reader is not on.
    /// </para></summary>
    Idle,
    Saved,
    Saving,
    Error
}

/// <summary>Drives the backlog list and the detail pane beside it. An entry is one block of
/// plain markdown text, and every control over one is a rewrite of that text, so the
/// text stays the one source of truth. Text saves on a debounce and flushes when focus
/// leaves; discrete changes save immediately.</summary>
/// <remarks>Rules: .devbook/design/content-editing.md#raw-markdown-escape-hatch,
/// .devbook/design/interaction-guidelines.md#auto-save-no-save-buttons.</remarks>
public sealed partial class TasksDesktopState : IDisposable, IAsyncDisposable, ISaveStatusSource, ITaskLookupCandidates
{
    private const int DebounceMilliseconds = 750;

    /// <summary>How long the tick beside a just-saved row stays up. See
    /// <see cref="FlashSaved"/>.</summary>
    private const int FlashMilliseconds = 900;

    /// <summary>How long "Saved" stays up before the band goes quiet again.
    /// Longer than the row flash on purpose: that one confirms a row the reader is
    /// already looking at, this one is a window-wide band they may only glance at a
    /// second later. See <see cref="ScheduleSaveStateSettle"/>.</summary>
    private const int SavedDwellMilliseconds = 2000;

    /// <summary>The ids the two integration failures carry as inline alerts; the
    /// toast takes the same one so a selector written against either surface finds
    /// the message. See
    /// <see cref="AnnounceRowFailure"/>.</summary>
    private const string GitHubFailureTestId = "github-error";

    private const string PlanRefusedTestId = "plan-entry-refused";

    /// <summary>The notice and toast a save refused as stale raises. See
    /// <see cref="ReloadAfterStaleWriteAsync"/>.</summary>
    public const string StaleWriteTestId = "entry-stale-write";

    /// <summary>The toast a save raises when its edit and a write from elsewhere
    /// changed the same lines. See <see cref="RebaseOnStoreAsync"/>.</summary>
    private const string ChangedElsewhereTestId = "entry-changed-elsewhere";

    /// <summary>The toast an undo or a redo raises to say what it took back or
    /// put back. See <see cref="UndoAsync"/>.</summary>
    public const string UndoTestId = "tasks-undo";

    private const string CopilotFailureTestId = "copilot-cli-error";

    /// <summary>The toast a refused Devbook reference raises. See
    /// <see cref="SetDevbookReferencesAsync"/>.</summary>
    private const string DevbookRefusedTestId = "entry-devbook-refused";

    private readonly ITaskStore _store;
    private readonly TasksDesktopHandlers _tasks;
    private readonly GitHubIntegration _gitHub;
    private readonly TasksIssues _issues;
    private readonly TasksCopilotCli _copilot;
    private readonly IRoadmapTagSource _roadmapTags;

    /// <summary>Counts the plan's announced changes, so a read that an earlier change
    /// started and finished last cannot put older tags back. See
    /// <see cref="OnRoadmapPlanChanged"/>.</summary>
    private int _roadmapTagReads;

    /// <summary>Where the state of a linked agent session is read from, or null in a
    /// host that composes no Sessions record. See <see cref="ReadSessionStatesAsync"/>.</summary>
    private readonly ILinkedSessionStates? _sessionStates;

    /// <summary>Where the pull requests a task links to are read and merged:
    /// Repositories' contract, through Work's own port (local ADR 0102 §11), so the task
    /// list shares the one cache every other reader of a pull request reads. Null in a
    /// list built with none, as <see cref="_sessionStates"/> is: nothing is read, kept or
    /// acted on, and the badges draw with no state. See <see cref="ReadPullRequestsAsync"/>.</summary>
    private readonly ILinkedPullRequestStates? _pullRequestStates;

    /// <summary>Which entries a merged pull request's finish is settled for, kept on this
    /// device, or null in a host that keeps none — a restart then owes every entry the
    /// move once more, and its status is what stops a second one. See
    /// <see cref="SettleMerge"/>.</summary>
    private readonly IPullRequestFinishMemory? _finishMemory;

    /// <summary>The pull requests a merge act changed — here, or in the Pull requests
    /// pane — since the last check read them, so the next check asks about them at once
    /// rather than after the recheck interval. Written on whatever thread the contract
    /// raised its change on, so only under its own lock; drained on the renderer's
    /// dispatcher. See <see cref="OnPullRequestsChanged"/>.</summary>
    private readonly HashSet<LinkedPullRequestKey> _changedElsewhere = [];
    private readonly Lock _changedElsewhereLock = new();

    /// <summary>What an entry's Devbook references point at, and what a picker may
    /// offer. <see cref="UnavailableDevbookReferenceResolver"/> in a host that
    /// composes no Devbook.</summary>
    private readonly IDevbookReferenceResolver _devbookReferences;

    /// <summary>Where every task write on this machine is announced, or null in a
    /// host that composes none. See <see cref="OnTaskWritten"/>.</summary>
    private readonly ITaskChangeNotice? _taskWrites;

    /// <summary>Show archived, per device (local ADR 0102 §2); null in a host that
    /// composes none, where <see cref="_showArchivedHere"/> holds it for this instance.</summary>
    private readonly IShowArchivedRepositories? _showArchived;
    private bool _showArchivedHere;
    /// <summary>The person's Clear My Day overnight switch, which decides how a
    /// <c>myday:</c> stamp from an earlier day reads (local ADR 0088 §9).
    /// <see cref="DefaultMyDayPreferences"/> in a host that keeps none, which reads
    /// every stamp the way the list always has. See <see cref="IsInMyDay"/>.</summary>
    private readonly IMyDayPreferences _myDayPreferences;

    /// <summary>Set inside the asynchronous flow of each write this list makes,
    /// so the signal that write raises can be told from one raised by somebody
    /// else. See <see cref="WritingHereAsync{T}"/>.</summary>
    private readonly AsyncLocal<bool> _writingHere = new();

    /// <summary>Where a failure the reader may not be looking at is announced, or
    /// null in a host that mounts no tray. Absent rather than silent-by-default:
    /// a host that wires no channel has said nothing about notifications, and a
    /// list that invented one would be deciding for it.</summary>
    private readonly IToastChannel? _toasts;

    /// <summary>The last saved state of each persisted row, as the module
    /// describes it. Held so a badge or a GitHub link can be read without
    /// re-parsing text — never to change an entry, which only ever happens by
    /// saving its text through the <c>SaveTaskFromText</c> handler.</summary>
    private readonly Dictionary<Guid, TaskView> _entries = new();

    /// <summary>What Ctrl+Z takes back. See <see cref="UndoAsync"/>.</summary>
    private readonly TaskUndoHistory _history = new();

    /// <summary>The order this list last read or wrote, so a reorder can be
    /// recorded as the order it replaced. See <see cref="RecordOrder"/>.</summary>
    private List<Guid> _persistedOrder = [];

    /// <summary>Whether an undo or redo is writing right now. Its saves are the
    /// history being walked, not new changes to put on it.</summary>
    private bool _replaying;

    /// <summary>The debounce each row is waiting on, keyed by row. Written by
    /// whoever is typing and read-modified by every callback that fires, which
    /// are different threads, so it is only ever touched under its own lock.
    /// </summary>
    private readonly Dictionary<Guid, (EntryRow Row, ITimer Timer)> _debounceTimers = new();

    /// <summary>The row saves out now, which a flush waits for. Touched only under
    /// <see cref="_debounceTimers"/>' lock, so a debounce that comes due moves from one to the
    /// other in one step.</summary>
    private readonly HashSet<Task> _runningSaves = [];

    /// <summary>The last save asked for of each row that has one out, under the same lock. The
    /// next save of the row waits for it: two at once would make two entries of a new row, and
    /// of a stored one the later text could be refused as stale.</summary>
    private readonly Dictionary<Guid, Task> _rowSaves = new();

    /// <summary>This list's place among the editors a quit has write first; null in a host
    /// that keeps none.</summary>
    private readonly IDisposable? _pendingEdits;

    /// <summary>What the debounce, the save flash and the "Saved" dwell are
    /// measured on: the system clock in a host, a clock a test moves by hand.
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>Cancelled when this state is disposed. Every callback it left in
    /// flight — an elapsed debounce, a save flash, a reload somebody else asked
    /// for — asks this before touching anything, because by then the store it
    /// would write to and the screen it would re-render belong to a workspace
    /// nobody is looking at. The reload asks twice: once on the way in, and again
    /// after its read, which is long enough for the workspace to have closed
    /// underneath it.</summary>
    private readonly CancellationTokenSource _lifetime = new();

    /// <summary><see cref="_lifetime"/>'s token, taken once. A token read off a
    /// source that has since been disposed throws; a copy taken before that does
    /// not, and still reports the cancellation.</summary>
    private readonly CancellationToken _untilDisposed;

    /// <summary>Whether a reload somebody else asked for arrived while a caret
    /// was live or a save was still on its way, and is owed the moment neither
    /// is true. See <see cref="ReloadFromStoreAsync"/>.</summary>
    private bool _reloadDeferred;

    /// <summary>Whether something other than this list may have written the
    /// store since the rows were last read from it. Set on the writer's thread
    /// the moment an outside write is heard, and by every reload somebody else
    /// asks for; cleared when the rows are read again. While it is set a save
    /// first carries the stored text onto the row — see
    /// <see cref="RebaseOnStoreAsync"/>.</summary>
    private volatile bool _storeMayBeAhead;

    /// <summary>How many sub-items <see cref="EditingRow"/> had when its editor
    /// opened, or -1 when no entry is being written in. See
    /// <see cref="BeginEdit"/>.</summary>
    private int _editingSubItemCount = -1;

    /// <summary>Whether a save has reported a recurrence successor that is not in
    /// <see cref="Rows"/> yet. See <see cref="ShowSpawnedOccurrenceAsync"/>.</summary>
    private bool _spawnedOccurrencePending;

    /// <summary>Whether <see cref="Dispose"/> has already run.</summary>
    private bool _disposed;

    /// <summary>1 once <see cref="DisposeAsync"/> has begun its flush.</summary>
    private int _disposeStarted;

    /// <summary>The wait after which a "Saved" band goes quiet, or null when
    /// nothing is waiting. See <see cref="ScheduleSaveStateSettle"/>.</summary>
    private CancellationTokenSource? _saveStateSettle;

    /// <summary>The background read of pull requests not yet landed, whether one is
    /// running, and whether another pass is owed behind it. See
    /// <see cref="CheckPullRequestsAsync"/>.</summary>
    private Task _pullRequestCheck = Task.CompletedTask;
    private bool _pullRequestCheckRunning;
    private bool _pullRequestCheckOwed;

    /// <summary>The tick that raises <see cref="PullRequestRecheckDue"/>, or null until
    /// the first check arms it. Created and disposed under its own lock, because the
    /// shell's dispatcher arms it and a host may dispose this state from anywhere.
    /// See <see cref="ArmPullRequestRecheck"/>.</summary>
    private ITimer? _pullRequestRecheck;
    private readonly Lock _pullRequestRecheckLock = new();

    /// <summary>The entries a merged pull request has already moved to Done in this
    /// run, by entry and pull request, so one merge moves an entry once: a person
    /// who takes it back to In progress keeps it there. In memory only — see
    /// <see cref="FinishOwedOnMergeAsync"/>.</summary>
    private readonly HashSet<(Guid Entry, EntryPullRequestLink PullRequest)> _finishedByMerge = [];

    /// <summary>The moves a merge read has asked for and that have not landed yet —
    /// waiting on the raw editor to close, or after a save that failed — with the
    /// branches the read named. See <see cref="FinishOwedOnMergeAsync"/>.</summary>
    private readonly Dictionary<(Guid Entry, EntryPullRequestLink PullRequest), (string? BaseRefName, string? DefaultBranch)> _owedFinishes = [];

    /// <summary>Guards <see cref="_finishedByMerge"/> and <see cref="_owedFinishes"/>.
    /// Both are only written from the renderer's dispatcher today — a merge read, and
    /// the editor closing — but the drain awaits saves between its reads of them, and
    /// the lock keeps each key's take-and-move atomic whatever interleaves there.</summary>
    private readonly Lock _finishLock = new();

    /// <summary>Whether the save on this async flow is one the app made on its own —
    /// a merge finishing an entry — and so stays off the undo history. Async-local
    /// rather than a field like <see cref="_replaying"/>, so a person's own save
    /// running alongside it is still recorded.</summary>
    private readonly AsyncLocal<bool> _outsideHistory = new();

    /// <summary>
    /// Runs one write this list makes, marked as its own so the signal it raises is
    /// told from one raised by somebody else, inside the person's change set unless
    /// one is open (local ADR 0086 §7).
    /// </summary>
    /// <remarks>The mark is an <see cref="AsyncLocal{T}"/> set inside the write: the notice is
    /// raised on the writer's own flow after its commit, and the sync loop still hears it.</remarks>
    private async Task<T> WritingHereAsync<T>(string what, Func<Task<T>> write)
    {
        _writingHere.Value = true;
        using var change = ChangeContext.BeginIfNone(ChangeActor.Person, what);
        return await write();
    }

    /// <summary>A write of this list's own that joins whatever change set is open: a
    /// usage record, or the repository-id housekeeping nobody asked for.</summary>
    private async Task<T> WritingHereAsync<T>(Func<Task<T>> write)
    {
        _writingHere.Value = true;
        return await write();
    }

    /// <inheritdoc cref="WritingHereAsync{T}(Func{Task{T}})"/>
    private async Task WritingHereAsync(Func<Task> write)
    {
        _writingHere.Value = true;
        await write();
    }

    /// <summary>The entry a use case answered with, or its refusal.</summary>
    private static Result<TaskView> EntryOf<T>(Result<T> result, Func<T, TaskView> entry) => result switch
    {
        Ok<T>(var value) => entry(value),
        Failure failure => failure.Error,
        _ => throw new InvalidOperationException("A result is either a value or a failure."),
    };

    public TasksDesktopState(
        ITaskStore store,
        TasksDesktopHandlers tasks,
        GitHubIntegration gitHub,
        TasksCopilotCli? copilot = null,
        IRoadmapTagSource? roadmapTags = null,
        IToastChannel? toasts = null,
        ITaskChangeNotice? taskWrites = null,
        TimeProvider? timeProvider = null,
        IDevbookReferenceResolver? devbookReferences = null,
        LinkedTaskSources? linkedSources = null,
        ILinkedSessionStates? sessionStates = null,
        IShowArchivedRepositories? showArchived = null,
        IMyDayPreferences? myDayPreferences = null,
        ILinkedPullRequestStates? pullRequestStates = null,
        IPullRequestFinishMemory? finishMemory = null,
        PendingEdits? pendingEdits = null)
    {
        // First, so it runs before any component's handler can queue a render
        // that reads what is built over the rows — see RowsReading.
        Changed += ForgetRowReadings;

        _store = store;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _tasks = tasks;
        _gitHub = gitHub;
        _issues = new TasksIssues(gitHub);
        _copilot = copilot ?? TasksCopilotCli.Unavailable;
        _roadmapTags = roadmapTags ?? EmptyRoadmapTagSource.Instance;
        _roadmapTags.Changed += OnRoadmapPlanChanged;
        _devbookReferences = devbookReferences ?? UnavailableDevbookReferenceResolver.Instance;
        _untilDisposed = _lifetime.Token;
        _toasts = toasts;
        _store.RootChanged += OnRootChanged;

        _taskWrites = taskWrites;
        if (_taskWrites is not null) _taskWrites.Changed += OnTaskWritten;

        LinkedSources = linkedSources ?? LinkedTaskSources.None;
        _sessionStates = sessionStates;
        _pullRequestStates = pullRequestStates;
        if (_pullRequestStates is not null) _pullRequestStates.Changed += OnPullRequestsChanged;
        _finishMemory = finishMemory;

        _showArchived = showArchived;
        if (_showArchived is not null) _showArchived.Changed += OnShowArchivedChanged;
        _myDayPreferences = myDayPreferences ?? DefaultMyDayPreferences.Instance;
        _myDayPreferences.Changed += OnMyDayPreferencesChanged;

        _pendingEdits = pendingEdits?.Register(() => SaveIsPendingOrRunning, FlushPendingSavesAsync);
    }

    /// <summary>Whether a task stamped for an earlier day has left My Day: the
    /// person's Clear My Day overnight switch, on unless they turned it off.</summary>
    public bool ClearsMyDayOvernight => _myDayPreferences.ClearsOvernight;

    /// <summary>Whether <paramref name="row"/> is in the My Day of <paramref name="today"/>, by
    /// the one rule both heads read (<see cref="MyDay.Includes"/>). The caller says what
    /// today is: the clock is the pane's.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-an-unfinished-task-carries-over-when-my-day-is-kept
    /// (local ADR 0088 §9).</remarks>
    public bool IsInMyDay(EntryRow row, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(row);
        return MyDay.Includes(row.PreviewInMyDayOn, row.PreviewCompletedOn, today, _myDayPreferences.ClearsOvernight);
    }

    /// <summary>
    /// The switch moved — here, or in a copy a sync pull took from another desktop.
    /// The My Day scope is drawn again under the new reading.
    /// <para>
    /// Raised on whichever thread changed it, the sync loop's for a pulled copy, as
    /// <see cref="OnRootChanged"/> is; the pane's <see cref="Changed"/> handler
    /// marshals the render onto its dispatcher. Nothing is written: the switch
    /// changes how a stamp reads, never the stamp.
    /// </para>
    /// </summary>
    private void OnMyDayPreferencesChanged()
    {
        if (_untilDisposed.IsCancellationRequested) return;

        ApplyFilter();
        Changed?.Invoke();
    }

    /// <summary>The installed connectors and connected targets the source badge
    /// and the Source filter are drawn from.</summary>
    public LinkedTaskSources LinkedSources { get; }

    /// <summary>The Source filter's value for local work: tasks that came from no
    /// connector.</summary>
    public const string LocalSource = "local";

    /// <summary>
    /// The source the view is narrowed to: null for every task,
    /// <see cref="LocalSource"/> for local work, or a connector id for the tasks that
    /// came through it. A scope like My Day: it narrows what the repository scope
    /// left in view and composes with every other.
    /// </summary>
    public string? SelectedSource { get; private set; }

    /// <summary>The Source filter's chips: local work, then one per connector — every
    /// installed one, and any connector id a task carries that this build does not
    /// know — each only while it has open work or is the pressed one. Empty while that
    /// leaves fewer than two and none is pressed, so a backlog that never connected
    /// anything, or whose connectors hold nothing open, has no Source group at all.</summary>
    public IReadOnlyList<SourceFilterOption> SourceFilters { get; private set; } = [];

    /// <summary>Narrows the view to one source, or widens it again for null.</summary>
    public void SetSourceFilter(string? source)
    {
        SelectedSource = string.IsNullOrEmpty(source) ? null : source;
        ApplyFilter();
    }

    /// <summary>
    /// The task type the view is narrowed to — prompts, tasks, ideas or tests — or
    /// null for every type. A scope like the source: a task has exactly one type, so
    /// pressing another lets go of the first, and it narrows the one set of rows the
    /// list and the Board read; the Calendar draws every type (local ADR 0099 §4). Held here with the other filters,
    /// so switching views keeps it.
    /// </summary>
    public EntryType? SelectedType { get; private set; }

    /// <summary>The type filter's chips: one per task type with open rows in what the
    /// scopes ahead of it left in view, plus the pressed type at any count, with how
    /// many of those rows are still open — the completed ones go in the tooltip — in
    /// the type's own order. Empty while that is fewer than two types and none is
    /// picked, so a backlog of one open type has no chip that could not narrow anything.</summary>
    public IReadOnlyList<TypeFilterOption> TypeFilters { get; private set; } = [];

    /// <summary>Narrows the view to one task type, or widens it again for null.</summary>
    public void SetTypeFilter(EntryType? type)
    {
        SelectedType = type;
        ApplyFilter();
    }

    private void RebuildTypeFilters(IReadOnlyCollection<EntryRow> scoped)
    {
        // A type gets a chip while it has something still to do; the face counts
        // that, as a tag chip's does. The pressed type keeps its chip at 0, because
        // that chip is the only thing on the bar saying the list is narrowed.
        var counts = scoped.Where(row => row.IsPersisted)
            .GroupBy(row => row.PreviewType)
            .ToDictionary(group => group.Key, group => (Open: group.Count(row => !IsFinished(row)), Completed: group.Count(IsFinished)));
        if (SelectedType is { } selected) counts.TryAdd(selected, (0, 0));

        var chips = Enum.GetValues<EntryType>()
            .Where(type => counts.TryGetValue(type, out var count) && EarnsAChip(count.Open, type == SelectedType))
            .Select(type => new TypeFilterOption(type, type.ToString(), counts[type].Open, counts[type].Completed))
            .ToList();

        TypeFilters = WorthAGroup(chips.Count, SelectedType is not null) ? chips : [];
    }

    /// <summary>One chip narrows nothing, so a Source or Type group is drawn only
    /// with two to choose between — or with one pressed, which must stay pressable
    /// to widen the list again.</summary>
    private static bool WorthAGroup(int chips, bool pressed) => chips >= 2 || pressed;

    /// <summary>A Source or Type value gets a chip while it has open work, or while
    /// it is the pressed one: that chip is the only thing on the bar saying the list
    /// is narrowed, and the way to widen it again.</summary>
    private static bool EarnsAChip(int open, bool pressed) => open > 0 || pressed;

    /// <summary>Whether a row is in the source <paramref name="source"/> names.</summary>
    public static bool IsFromSource(EntryRow row, string source) =>
        source == LocalSource
            ? row.SourceRef is null
            : string.Equals(row.SourceRef?.ConnectorId, source, StringComparison.Ordinal);

    private void RebuildSourceFilters()
    {
        var linked = Rows.Where(row => row.SourceRef is not null).ToList();
        var connectorIds = LinkedSources.Descriptors.Select(descriptor => descriptor.Id)
            .Concat(linked.Select(row => row.SourceRef!.ConnectorId))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (connectorIds.Count == 0)
        {
            SourceFilters = [];
            SelectedSource = null;
            return;
        }

        var local = Rows.Where(row => row.IsPersisted && row.SourceRef is null).ToList();
        List<SourceFilterOption> every =
        [
            new SourceFilterOption(LocalSource, "Local", local.Count(row => !IsFinished(row)), local.Count(IsFinished)),
            .. connectorIds.Select(id =>
            {
                var from = linked.Where(row => row.SourceRef!.ConnectorId == id).ToList();
                return new SourceFilterOption(id, LinkedSources.NameOf(id), from.Count(row => !IsFinished(row)), from.Count(IsFinished));
            })
        ];

        // A source this build does not know lets go of the press; one with nothing
        // open only loses its chip, and keeps it while pressed — the type group's rule.
        if (SelectedSource is { } selected && every.All(option => option.Value != selected)) SelectedSource = null;

        var chips = every.Where(option => EarnsAChip(option.OpenCount, option.Value == SelectedSource)).ToList();
        SourceFilters = WorthAGroup(chips.Count, SelectedSource is not null) ? chips : [];
    }

    /// <summary>Raised whenever rows or save state change from a background
    /// callback (a debounce timer) so the component can re-render.</summary>
    public event Action? Changed;

    /// <summary>Raised when a task was written somewhere other than this list —
    /// the MCP server an agent drives, the Inbox routing an item — on the thread
    /// that wrote it. The shell answers with <see cref="ReloadFromStoreAsync"/> on
    /// its own dispatcher. See <see cref="OnTaskWritten"/>.</summary>
    public event Action? WrittenElsewhere;

    /// <summary>Raised on a timer thread each <see cref="PullRequestRecheckInterval"/>
    /// once the background pull request check has run, so a list nobody reloads still
    /// notices a merge. The shell answers with <see cref="CheckPullRequestsAsync"/> on
    /// its own dispatcher, behind the feature switch only it can see. Ends at
    /// <see cref="Dispose"/>. See <see cref="ArmPullRequestRecheck"/>.</summary>
    public event Action? PullRequestRecheckDue;

    /// <summary>The statuses the strip offers: every status but Archived, which "All" lists
    /// and <see cref="SetStatusFilter"/> still takes by its wire value.</summary>
    /// <remarks>Archived is left out to keep the group narrow beside the tag pile.</remarks>
    public List<StatusFilterOption> StatusFilters { get; } =
    [
        new("All", string.Empty),
        new("Draft", "draft"),
        new("Ready", "ready"),
        new("In progress", "in_progress"),
        new("Done", "done")
    ];

    public List<EntryRow> Rows { get; private set; } = [];

    public List<EntryRow> FilteredRows { get; private set; } = [];

    /// <summary>The roadmap item tags the plan carries, read from the plan rather than the
    /// entries, so a tag nothing is filed under yet is offered in the tag picker too.</summary>
    /// <remarks>Rule: .devbook/domain/work/features.task.md#filing-a-task-against-a-roadmap-tag</remarks>
    public IReadOnlyList<string> RoadmapTags { get; private set; } = [];

    /// <summary>The plan changed without writing a task: the roadmap tags are read again and the
    /// change announced, so the pickers offer planned work without a reload. A plan that
    /// cannot be read leaves the tags as they were.</summary>
    /// <remarks>Raised on whichever thread stored the change; the pane's <see cref="Changed"/>
    /// handler marshals the render.</remarks>
    private async void OnRoadmapPlanChanged()
    {
        if (_untilDisposed.IsCancellationRequested || !FollowsTaskList) return;

        var read = Interlocked.Increment(ref _roadmapTagReads);
        IReadOnlyList<string> tags;
        IReadOnlyDictionary<string, DateOnly> plansOnMyDay;
        try
        {
            tags = await _roadmapTags.TagsInUseAsync(_untilDisposed);
            plansOnMyDay = await _roadmapTags.PlansOnMyDayAsync(_untilDisposed);
        }
        catch (Exception)
        {
            return;
        }

        if (_untilDisposed.IsCancellationRequested || read != Volatile.Read(ref _roadmapTagReads)) return;

        RoadmapTags = tags;
        PlansOnMyDay = plansOnMyDay;
        Changed?.Invoke();
    }

    /// <summary>The rows the repository scope leaves in view, before status, area
    /// and My Day narrow them. What the filter chips count: a count that shrank
    /// with the selection would answer "how many are left" rather than "how much
    /// is over there", which is the only question a chip is asked.</summary>
    public List<EntryRow> ScopedRows { get; private set; } = [];

    public string SelectedStatusFilterWire { get; private set; } = string.Empty;

    /// <summary>The repositories currently scoping the backlog, in the order they were taken
    /// into the scope; empty for all configured repositories. The first is the anchor
    /// (<see cref="AnchorRepositoryAlias"/>), so adding a repository never moves it.</summary>
    public IReadOnlyList<string> SelectedRepositoryAliases => _selectedRepositoryAliases;

    private readonly List<string> _selectedRepositoryAliases = [];

    /// <summary>The first repository in the scope, or empty when nothing is scoped —
    /// and empty too when the anchor is the Brain, whose reserved value
    /// (<see cref="BrainScope.Value"/>) is the empty string. It is the one a
    /// new entry is filed under, because every reader that
    /// can take one repository and not several takes this one; an anchor of Brain
    /// names no repository to read or to file under, which is what Brain means.
    /// <see cref="BrainIsAnchor"/> tells the two empties apart.</summary>
    public string AnchorRepositoryAlias =>
        _selectedRepositoryAliases.Count > 0 ? _selectedRepositoryAliases[0] : string.Empty;

    /// <summary>Whether the Brain — everything filed against no repository — is in the scope,
    /// as the reserved <see cref="BrainScope.Value"/> member of
    /// <see cref="SelectedRepositoryAliases"/>.</summary>
    /// <remarks>Decision: local ADR 0092 §9.</remarks>
    public bool BrainInScope => _selectedRepositoryAliases.Contains(BrainScope.Value, StringComparer.Ordinal);

    /// <summary>Whether the Brain is the scope's anchor — the first chip taken.</summary>
    public bool BrainIsAnchor => _selectedRepositoryAliases is [var first, ..] && BrainScope.Is(first);

    /// <summary>
    /// The rows the whole repository scope leaves in view — the same rows as
    /// <see cref="ScopedRows"/>, the Brain included — for a view beside the list that
    /// draws its own selection from the scope, such as In progress. Asked the way the
    /// list asks it: a row is the Brain's when it resolves to no configured repository.
    /// </summary>
    public IEnumerable<EntryRow> RowsInRepositoryScope => ScopedRows;

    /// <summary>True while the view is narrowed to the unticked entries whose recorded status is
    /// <c>!ready</c> and that are filed under a <c>+plan</c> — not the readiness concluded
    /// from <c>after:</c> (<see cref="IsNotWaiting"/>). Composes with every other scope.</summary>
    public bool ReadyInPlanOnly { get; private set; }

    /// <summary>True while the view is narrowed to the <b>Waiting</b> slice: open tasks with a
    /// <c>waiting:</c> token, soonest follow-up first; reordering and the status sort are off
    /// while it is on. Composes with every other scope.</summary>
    /// <remarks>Term: .devbook/domain/work/domain.md#waiting-for; rule:
    /// .devbook/domain/work/requirements.task.md#requirement-the-waiting-scope-lists-the-soonest-follow-up-first.</remarks>
    public bool WaitingForOnly { get; private set; }

    /// <summary>True while the view is narrowed to the <b>Next actions</b> slice
    /// (<see cref="IsNextAction"/>), grouped by first context; reordering and the status
    /// sort are off while it is on. Composes with every other scope, and the area chips
    /// (<see cref="AreaFilters"/>) narrow it by <see cref="SelectedArea"/>.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-next-actions-are-grouped-by-their-first-context
    /// (local ADR 0100 §4).</remarks>
    public bool NextActionsOnly { get; private set; }

    /// <summary>Whether the list is drawn in an order that is not the rank — the
    /// Waiting slice's follow-up order or the Next actions slice's contexts — so
    /// reordering and the status sort are off.</summary>
    public bool InGroupedSlice => WaitingForOnly || NextActionsOnly;

    /// <summary>What the slice's group heading calls the tasks with no context.</summary>
    public const string NoContextGroup = "No context";

    /// <summary>
    /// Whether a row is a next action: open, its <see cref="TaskReadiness"/> ready —
    /// every entry it waits on finished (<see cref="IsNotWaiting"/>) — waiting on
    /// nobody outside the backlog (no <see cref="EntryRow.PreviewWaitingFor"/>), and not
    /// marked blocked by hand. Read by the chip for its count.
    /// </summary>
    public bool IsNextAction(EntryRow row) =>
        !IsFinished(row)
        && IsNotWaiting(row)
        && row.PreviewWaitingFor is null
        && !row.IsPreviewBlocked;

    /// <summary>The contexts a row carries: its tags starting <c>@</c>
    /// (<c>.devbook/domain/work/domain.md#context</c>), in name order.</summary>
    public static IReadOnlyList<string> ContextsOf(EntryRow row) =>
        [.. row.PreviewTags
            .Where(tag => tag.StartsWith('@') && tag.Length > 1)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)];

    /// <summary>The group a row is listed under in the Next actions slice: its first
    /// context, or <see cref="NoContextGroup"/>.</summary>
    public static string NextActionGroupOf(EntryRow row) =>
        ContextsOf(row) is [var first, ..] ? first : NoContextGroup;

    /// <summary>The slice's rows in group order: the contexts by name, with the
    /// comparer <see cref="ContextsOf"/> picks the first one by, then the tasks with
    /// no context. Stable, so rank decides within a group.</summary>
    private static List<EntryRow> InNextActionGroupOrder(IEnumerable<EntryRow> rows) =>
        [.. rows
            .Select(row => (Row: row, Context: ContextsOf(row) is [var first, ..] ? first : null))
            .OrderBy(pair => pair.Context is null)
            .ThenBy(pair => pair.Context ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .Select(pair => pair.Row)];

    /// <summary>The <see cref="SelectedArea"/> that asks for the tasks filed under no
    /// area. Not an area anybody can type: an area is a token's value, and this one
    /// holds a character no token does.</summary>
    public const string NoArea = "\u0000no-area";

    /// <summary>The area the Next actions slice is narrowed to, lower-cased the way the
    /// parser stores one, or <see cref="NoArea"/> for the unfiled tasks, or null for
    /// every area. Only while the slice is on: turning it off lets go of the area.</summary>
    public string? SelectedArea { get; private set; }

    /// <summary>The area chips while the Next actions slice is on: one per area the
    /// slice holds, in name order, then <b>No area</b> when some task is unfiled, each
    /// with how many of the slice's tasks it holds. Empty while the slice is off, and
    /// while it holds fewer than two areas with none picked.</summary>
    public IReadOnlyList<AreaFilterOption> AreaFilters { get; private set; } = [];

    /// <summary>Narrows the Next actions slice to one area, <see cref="NoArea"/> for
    /// the unfiled tasks, or widens it again for null.</summary>
    public void SetAreaFilter(string? area)
    {
        // Only the slice reads an area, so an area set while it is off would wait
        // there unseen and narrow the slice the next time it was pressed.
        if (!NextActionsOnly) return;

        SelectedArea = string.IsNullOrWhiteSpace(area) ? null : area == NoArea ? NoArea : area.Trim().ToLowerInvariant();
        ApplyFilter();
    }

    /// <summary>Turns the Next actions slice on or off. See
    /// <see cref="NextActionsOnly"/> for what it keeps and how it is grouped.
    /// Turning it on lets go of the Waiting slice: a next action waits on nobody, so
    /// the two pressed together could only ever list nothing.</summary>
    public void SetNextActionsFilter(bool only)
    {
        NextActionsOnly = only;
        if (only) WaitingForOnly = false;
        else SelectedArea = null;
        ApplyFilter();
    }

    /// <summary>Whether a row is filed under <paramref name="area"/>, where
    /// <see cref="NoArea"/> means filed under none.</summary>
    private static bool IsInArea(EntryRow row, string area) =>
        area == NoArea
            ? string.IsNullOrWhiteSpace(row.PreviewArea)
            : string.Equals(row.PreviewArea?.Trim(), area, StringComparison.OrdinalIgnoreCase);

    private void RebuildAreaFilters(IReadOnlyCollection<EntryRow> slice)
    {
        var counts = slice.Where(row => row.IsPersisted)
            .GroupBy(row => string.IsNullOrWhiteSpace(row.PreviewArea) ? NoArea : row.PreviewArea!.Trim().ToLowerInvariant())
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        if (SelectedArea is { } selected) counts.TryAdd(selected, 0);

        AreaFilters = counts.Count < 2 && SelectedArea is null
            ? []
            : [.. counts.Keys
                .Where(area => area != NoArea)
                .Order(StringComparer.OrdinalIgnoreCase)
                .Select(area => new AreaFilterOption(area, area, counts[area]))
                .Concat(counts.TryGetValue(NoArea, out var unfiled)
                    ? [new AreaFilterOption(NoArea, "No area", unfiled)]
                    : [])];
    }

    /// <summary>
    /// What the open task's Area picker suggests (<c>.devbook/domain/work/domain.md#area</c>):
    /// the Brain's area names first, in its tab order, then the areas already used on
    /// a task, in name order — each once, without regard to case. Suggestions only:
    /// an area is whatever the person types.
    /// </summary>
    public IReadOnlyList<string> AreaSuggestions(IEnumerable<string>? brainAreas)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var suggestions = new List<string>();

        foreach (var area in (brainAreas ?? []).Select(area => area?.Trim()))
        {
            if (!string.IsNullOrEmpty(area) && seen.Add(area)) suggestions.Add(area);
        }

        foreach (var area in Rows
            .Select(row => row.PreviewArea?.Trim())
            .Where(area => !string.IsNullOrEmpty(area))
            .Select(area => area!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase))
        {
            if (seen.Add(area)) suggestions.Add(area);
        }

        return suggestions;
    }

    /// <summary>Whether a row is in the Waiting slice <see cref="WaitingForOnly"/>
    /// keeps: open and waiting on someone. Read by the chip for its count.</summary>
    public bool IsWaitingForSomeone(EntryRow row) =>
        row.PreviewWaitingFor is not null && !IsFinished(row);

    /// <summary>Where a row sorts in the Waiting slice: by its follow-up date, and
    /// after every dated row when it has none.</summary>
    private static DateOnly WaitingForSortKey(EntryRow row) =>
        row.PreviewWaitingFor?.FollowUpOn ?? DateOnly.MaxValue;

    /// <summary>Whether a row is the ready plan work <see cref="ReadyInPlanOnly"/>
    /// keeps. Read by the chip for its count, so the chip and the filter are one
    /// question. Off the preview, the reader the status filter uses.</summary>
    public bool IsReadyInPlan(EntryRow row) =>
        row.PreviewStatus is EntryStatus.Ready && !IsFinished(row) && HasPlan(row);

    /// <summary>
    /// True while the view is narrowed to the plan rail's <b>Now, across plans</b>: the
    /// entries in a session in any plan (local ADR 0097 §13), read as
    /// <see cref="IsInPlanSession"/>.
    /// </summary>
    public bool NowAcrossPlansOnly { get; private set; }

    /// <summary>Whether a row is plan work in a session: open, filed under a plan and
    /// In progress — the status a session moves an entry to when it picks it up.</summary>
    public bool IsInPlanSession(EntryRow row) =>
        row.PreviewStatus is EntryStatus.InProgress && !IsFinished(row) && HasPlan(row);

    /// <summary>Whether a row is filed under no plan, as the rail's Without plan and the
    /// "No plan" chip read it.</summary>
    public static bool IsUnplanned(EntryRow row) => !HasPlan(row);

    /// <summary>
    /// True while the view is narrowed to the plan rail's <b>Without plan</b>: the open
    /// entries that carry no <c>+plan</c> tag (local ADR 0097 §13), read as
    /// <see cref="IsOpenUnplanned"/>.
    /// </summary>
    public bool WithoutPlanOnly { get; private set; }

    /// <summary>Whether a row is what Without plan lists, and counts: open, and filed
    /// under no plan.</summary>
    public static bool IsOpenUnplanned(EntryRow row) => !IsFinished(row) && IsUnplanned(row);

    /// <summary>Whether the plan rail's <paramref name="item"/> is the one selected:
    /// the scope or the plan it stands for is the one in force.</summary>
    /// <param name="item">The rail item.</param>
    /// <param name="planTag">The plan's tag, <c>+</c> and all, for
    /// <see cref="PlanRailItem.Plan"/>; ignored otherwise.</param>
    public bool IsRailItemSelected(PlanRailItem item, string? planTag = null) => item switch
    {
        PlanRailItem.NowAcrossPlans => NowAcrossPlansOnly,
        PlanRailItem.Plan => IsTagSelected(planTag),
        PlanRailItem.WithoutPlan => WithoutPlanOnly,
        _ => false,
    };

    /// <summary>Whether the rail has been drawn in this window yet; see
    /// <see cref="OpenRail"/>.</summary>
    private bool _railOpened;

    /// <summary>
    /// The rail is drawn for the first time in this window: it opens on Now, across
    /// plans (local ADR 0097 §13), unless something already picked what the list shows —
    /// a plan shown from elsewhere, a rail item, My Day, a queue item, or an entry opened
    /// from elsewhere, which Now would hide. Once per window, so a pane drawn again keeps
    /// what the person selected since.
    /// </summary>
    public void OpenRail()
    {
        if (_railOpened) return;

        _railOpened = true;

        if (_shownPlan is not null
            || NowAcrossPlansOnly
            || WithoutPlanOnly
            || _selectedTags.Any(IsPlanFilter)
            || MyDayOn is not null
            || QueueFocusEntry is not null
            || SelectedRow is not null)
        {
            return;
        }

        NowAcrossPlansOnly = true;
        ApplyFilter();
    }

    /// <summary>
    /// Selects one item of the plan rail (local ADR 0097 §13): the list then shows that
    /// plan, the plan work in a session, or the open work in no plan. One item at a
    /// time, so selecting one lets go of the others, and of the header's My Day;
    /// selecting the one already selected lets go of it, and the list is everything
    /// again. People and general tags stay pressed, as a plan chip's press leaves them.
    /// </summary>
    /// <param name="item">The rail item.</param>
    /// <param name="planTag">The plan's tag, <c>+</c> and all, for
    /// <see cref="PlanRailItem.Plan"/>.</param>
    public void SelectRailItem(PlanRailItem item, string? planTag)
    {
        if (item is PlanRailItem.Plan && TagText.Kind(planTag) is not TagKind.Plan)
        {
            throw new ArgumentException($"'{planTag}' is not a plan tag.", nameof(planTag));
        }

        var wasSelected = IsRailItemSelected(item, planTag);

        LetGoOfShownPlan();
        _selectedTags.RemoveWhere(IsPlanFilter);
        MyDayOn = null;
        NowAcrossPlansOnly = false;
        WithoutPlanOnly = false;

        if (!wasSelected)
        {
            switch (item)
            {
                case PlanRailItem.NowAcrossPlans: NowAcrossPlansOnly = true; break;
                case PlanRailItem.Plan: _selectedTags.Add(planTag!.ToLowerInvariant()); break;
                case PlanRailItem.WithoutPlan: WithoutPlanOnly = true; break;
            }
        }

        ApplyFilter();
    }

    /// <summary>
    /// The state <paramref name="row"/> shows because its plan is queued only as a
    /// whole (local ADR 0097 §14), or null when the row is in no plan. The one answer
    /// the row, the plan sections and My Day read: waiting is this state's own
    /// <see cref="IsNotWaiting"/>, and <paramref name="run"/> is the plan's session
    /// request and run — see <see cref="PlanEntryState.For"/>.
    /// </summary>
    public PlanEntryState? PlanEntryStateOf(EntryRow row, PlanRun? run = null)
    {
        ArgumentNullException.ThrowIfNull(row);

        return PlanEntryState.For(row, waiting: !IsNotWaiting(row), run);
    }

    /// <summary>
    /// The plan <paramref name="row"/> is queued with, <c>+</c> and all, or null: its
    /// plan tag when a roadmap item carries it (<see cref="RoadmapTags"/>). Such an
    /// entry's own queue is refused, since the plan is queued only as a whole (local ADR
    /// 0097 §14); a plan tag no roadmap item carries has no plan queue to send it to, so
    /// its entry keeps its own.
    /// </summary>
    public string? QueuedOnlyWithPlan(EntryRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        return PlanEntryState.PlanTagOf(row) is { } tag
            ? SessionStartRules.QueuedOnlyWithPlan([tag], RoadmapTags)
            : null;
    }

    /// <summary>
    /// Every entry of the plan <paramref name="plan"/> — with or without its <c>+</c>,
    /// matched without regard to case — with its <see cref="PlanEntryStateOf"/>, in
    /// the store's order: what a plan section groups into Now, Next and Later.
    /// </summary>
    public IReadOnlyList<(EntryRow Row, PlanEntryState State)> PlanEntryStatesOf(string plan, PlanRun? run = null)
    {
        var bare = PlanQueueOffer.Bare(plan);
        if (bare.Length == 0) return [];

        var states = new List<(EntryRow Row, PlanEntryState State)>();

        foreach (var row in Rows)
        {
            if (PlanEntryState.PlanTagOf(row) is not { } tag
                || !string.Equals(PlanQueueOffer.Bare(tag), bare, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (PlanEntryStateOf(row, run) is { } state) states.Add((row, state));
        }

        return states;
    }

    /// <summary>Whether a row is open and waiting on nothing. Answered from
    /// <see cref="TaskChain"/> over every row the store holds rather than worked
    /// out here again, so the open-work report and the "Waiting for" line on the
    /// row are one derivation. Rebuilt on every <see cref="ApplyFilter"/>, which
    /// every change to the rows passes through.</summary>
    public bool IsNotWaiting(EntryRow row) => _readyTaskIds.Contains(row.TaskId);

    private HashSet<string> _readyTaskIds = new(StringComparer.Ordinal);

    private readonly HashSet<string> _selectedTags = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The tags being filtered by, as a union, bare and lower-cased the way
    /// <c>EntryTextParser.NormalizeTags</c> stores them; empty means every tag.
    /// <see cref="UntaggedTag"/> is a member like any other and asks for the entries
    /// carrying no tag at all.</summary>
    public IReadOnlySet<string> SelectedTags => _selectedTags;

    /// <summary>Whether a tag is in the selection — read by the chip in the bar, to
    /// draw it pressed and to word its tooltip. The tag on a row drives the same
    /// selection but reads nothing back: it is a stateless way in and out, and the
    /// bar is the one place the selection is shown.</summary>
    public bool IsTagSelected(string? tag) =>
        !string.IsNullOrEmpty(tag) && _selectedTags.Contains(tag);

    /// <summary>The plan tag pressed on the bar, <c>+</c> and all, or null while none
    /// is — "No plan" names no plan. At most one: pressing a plan lets go of the
    /// other, see <see cref="ToggleTagFilter"/>.</summary>
    public string? SelectedPlan =>
        _selectedTags.FirstOrDefault(tag => TagText.Kind(tag) is TagKind.Plan);

    /// <summary>Sentinel for "entries with no tags" — a real tag can never be this
    /// because the parser strips the leading <c>#</c>, lower-cases, and would never
    /// produce a leading space.</summary>
    public const string UntaggedTag = " untagged";

    /// <summary>Sentinel for "entries filed under no plan" — every entry wearing no
    /// <c>+</c> tag, tagged otherwise or not at all. A member of the union like
    /// <see cref="UntaggedTag"/>, and for the same reason it is a chip rather than a
    /// way to unpress plans: the group can only ever say "these", never "not
    /// these", so excluding every plan needs a chip of its own.</summary>
    public const string NoPlanTag = " no-plan";

    /// <summary>The date the My Day scope is narrowing to, or null while the scope is off.
    /// Told by the pane, which owns the clock, rather than worked out here.</summary>
    /// <remarks>Rule: .devbook/domain/work/features.task.md#my-day</remarks>
    public DateOnly? MyDayOn { get; private set; }

    /// <summary>The tags actually in use, in alphabetical order, and empty when nothing in
    /// scope carries one. A row is counted under every tag it wears, over the same pool
    /// as the My Day chip (<see cref="ScopedRows"/>).</summary>
    public List<TagFilterOption> TagFilters { get; private set; } = [];

    /// <summary>
    /// The repositories the scope chips, the Board's columns and the pickers offer, in
    /// the configured order: every one while <see cref="ShowArchivedRepositories"/> is
    /// on, the active ones otherwise (local ADR 0102 §2). An archived one stays
    /// configured either way: its tasks still resolve, wear its hue and count. It is
    /// only not offered. In Work's own terms, since the shell reads this list too and
    /// sees no GitHub type (local ADR 0085 §5).
    /// </summary>
    public IReadOnlyList<TasksRepositoryRef> Repositories =>
        [.. (ShowArchivedRepositories ? _gitHub.Repositories : _gitHub.ActiveRepositories).Select(SettingsRepositoryDirectory.ToTasks)];

    /// <summary>Whether any configured repository is archived: the show archived switch
    /// has something to show only then.</summary>
    public bool HasArchivedRepositories => _gitHub.Repositories.Any(repository => repository.Archived);

    /// <summary>
    /// Show archived (local ADR 0102 §2): whether the archived repositories, and the
    /// tasks filed only under them, are offered where they are otherwise hidden. Read
    /// from the device's choice on every access rather than held, so a shell the Router
    /// built afresh draws what was left.
    /// </summary>
    public bool ShowArchivedRepositories => _showArchived?.Shown ?? _showArchivedHere;

    /// <summary>
    /// Turns show archived on or off on this device. Turning it off takes an archived
    /// repository out of the scope (<see cref="ForgetStaleRepositoryScope"/>) and the
    /// tasks filed only under it out of the list, the Board and the Calendar.
    /// </summary>
    public void SetShowArchivedRepositories(bool shown)
    {
        if (shown == ShowArchivedRepositories) return;

        if (_showArchived is not null)
        {
            // The port announces the change, and OnShowArchivedChanged applies it.
            _showArchived.SetShown(shown);
            return;
        }

        _showArchivedHere = shown;
        OnShowArchivedChanged();
    }

    private void OnShowArchivedChanged()
    {
        ApplyFilter();
        Changed?.Invoke();
    }

    /// <summary>Whether <paramref name="repository"/> is offered right now: active, or
    /// archived while <see cref="ShowArchivedRepositories"/> is on.</summary>
    public bool IsRepositoryShown(GitHubRepositoryRef repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        return !repository.Archived || ShowArchivedRepositories;
    }

    /// <summary>The first of the row's repositories that is offered right now, which is
    /// the column the Board's by-repository layout files it in; null when it names
    /// none.</summary>
    public GitHubRepositoryRef? ShownRepositoryFor(EntryRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        return row.PreviewRepoIds
            .Select(_gitHub.ResolveRepository)
            .FirstOrDefault(repository => repository is not null && IsRepositoryShown(repository));
    }

    /// <summary>
    /// Whether the row is filed only under archived repositories while show archived is
    /// off. Such a task leaves the list, the Board and the Calendar with its repository
    /// (local ADR 0102; the person's answer on the task list). A row that also names an
    /// active repository stays, under that one; a row that resolves to none is the
    /// Brain's.
    /// </summary>
    private bool RowHiddenWithArchivedRepository(EntryRow row)
    {
        if (ShowArchivedRepositories) return false;

        var resolved = false;
        foreach (var target in row.PreviewRepoIds)
        {
            if (_gitHub.ResolveRepository(target) is not { } repository) continue;
            if (!repository.Archived) return false;

            resolved = true;
        }

        return resolved;
    }

    /// <summary>Which identity hue each configured repository wears, keyed by alias,
    /// and empty while the visualization is off. Read from the settings store rather
    /// than worked out here, so the filter, the list and the roadmap are all reading one
    /// answer — see <c>.devbook/design/color-scheme.md#band-identity-tokens</c>. The gated
    /// answer rather than the raw one, because a surface is exactly what the gate is
    /// for: this is the hue somebody may be shown, not the hue they chose.</summary>
    public IReadOnlyDictionary<string, int> RepositoryColours => _gitHub.Settings.Current.VisibleColours();

    /// <summary>The hue for a repository named any way the settings store recognises —
    /// its alias, or the <c>owner/name</c> a session records. Null when nothing
    /// configured answers to it, and null for everything while the visualization is
    /// off.</summary>
    public int? RepositoryColourFor(string? repository) => _gitHub.Settings.Current.VisibleColourFor(repository);

    /// <summary>
    /// The configured alias for a repository named the way a session names one —
    /// <c>owner/name</c>, or the alias itself where a record arrived that way — or
    /// null for a repository this workspace does not know and for no name at all.
    /// The same lookup the hue goes through, so the two answers cannot name
    /// different repositories for one row.
    /// </summary>
    public string? RepositoryAliasFor(string? repository) => _gitHub.Settings.Current.Find(repository)?.Alias;

    /// <summary>The <c>owner/name</c> of a repository registered here, named by its
    /// full name or its alias, or null for one this workspace does not know: the
    /// check the Backlog server makes before it records a link.</summary>
    public string? RegisteredRepository(string? repository) => _gitHub.Settings.Current.Find(repository)?.FullName;

    /// <summary>Whether the repository identity hues are being drawn. The shell's header
    /// carries the control, so the shell has to be able to read the state it is
    /// showing.</summary>
    public bool RepositoryColoursVisible => _gitHub.Settings.Current.ShowRepositoryColours;

    /// <summary>
    /// Shows or hides the repository identity hues everywhere at once. Returns the
    /// store's message when the choice could not be persisted; it applies to this
    /// session regardless.
    /// <para>
    /// Through here rather than the shell reaching for the settings store itself, for
    /// the same reason the hues are read through here: the shell knows about this class
    /// and this class knows where the answer lives.
    /// </para>
    /// </summary>
    public string? SetRepositoryColoursVisible(bool visible)
    {
        if (visible == RepositoryColoursVisible) return null;

        var saved = _gitHub.Settings.SetShowRepositoryColours(visible);
        Changed?.Invoke();
        return saved is Failure { Error: var error } ? error.Message : null;
    }

    /// <summary>
    /// Whether a task filed under <paramref name="repositoryIds"/> — the ids its text
    /// names, as a row's <c>PreviewRepoIds</c> — is in this window's repository scope,
    /// by the rules the list itself narrows by: one filed only under archived
    /// repositories is out while show archived is off (local ADR 0102); an empty scope
    /// takes every other; the Brain takes one that resolves to no repository (local ADR
    /// 0092 §9); a repository takes one that names it. What the Calendar asks of the window
    /// (local ADR 0099 §2), which has ids rather than a row.
    /// </summary>
    public bool RepositoriesInScope(IReadOnlyList<string> repositoryIds)
    {
        ArgumentNullException.ThrowIfNull(repositoryIds);

        var resolved = repositoryIds
            .Select(_gitHub.ResolveRepository)
            .OfType<GitHubRepositoryRef>()
            .ToList();

        if (!ShowArchivedRepositories && resolved.Count > 0 && resolved.All(repository => repository.Archived)) return false;
        if (_selectedRepositoryAliases.Count == 0) return true;

        return (BrainInScope && resolved.Count == 0)
            || resolved.Any(repository => _selectedRepositoryAliases.Contains(repository.Alias, StringComparer.Ordinal));
    }

    /// <summary>The band colour of the first of <paramref name="repositories"/> — ids,
    /// aliases or <c>owner/name</c> — that the window colours, or null when none does and
    /// for every one while the colours are hidden. What the Calendar marks a chip, an
    /// hours block and a plan bar with (local ADR 0099 §2).</summary>
    public int? RepositoryColourForAny(IReadOnlyList<string> repositories)
    {
        ArgumentNullException.ThrowIfNull(repositories);

        return repositories
            .Select(repository => _gitHub.Settings.Current.VisibleColourFor(repository))
            .FirstOrDefault(colour => colour is not null);
    }

    /// <summary>The identity mark for a row, as classes, or null when the row targets
    /// no configured repository. The classes are the shared
    /// <c>repo-mark</c> utility; nothing here knows what colour that turns out to
    /// be.</summary>
    public string? RepositoryMarkClass(EntryRow row) =>
        RepositoryFor(row) is { } repository && RepositoryColours.TryGetValue(repository.Alias, out var colour)
            ? $"repo-mark repo-mark--{colour}"
            : null;

    /// <summary>What the save-state band is currently saying. Starts quiet: a
    /// backlog that has just been opened has nothing to report, and asserting
    /// "Saved" over a list nobody has touched is a claim about a write that never
    /// happened.</summary>
    public AppSaveState SaveState { get; private set; } = AppSaveState.Idle;

    /// <summary>The same fact in the indicator's vocabulary, for the app shell's footer, which
    /// reads through <see cref="ISaveStatusSource"/>.</summary>
    /// <remarks>Explicit, because the property above and the library's <c>SaveState</c> type
    /// share a name.</remarks>
    SaveState ISaveStatusSource.Current => SaveState switch
    {
        AppSaveState.Saving => Backlog.UI.Components.Feedback.SaveState.Saving,
        AppSaveState.Saved => Backlog.UI.Components.Feedback.SaveState.Saved,
        AppSaveState.Error => Backlog.UI.Components.Feedback.SaveState.Failed,
        _ => Backlog.UI.Components.Feedback.SaveState.Idle
    };

    /// <summary>The one row currently showing its raw markdown. Everything else
    /// shows the rendered document.</summary>
    public EntryRow? EditingRow { get; private set; }

    /// <summary>The entry the detail pane is open on, or null when nothing is selected. A
    /// separate fact from <see cref="EditingRow"/>: it survives the raw hatch closing.</summary>
    public EntryRow? SelectedRow { get; private set; }

    /// <summary>Opens an entry in the detail pane, or closes the pane when handed null.
    /// Flushes whatever the previous selection had open in the raw hatch, and drops the
    /// outgoing row when it was a draft nobody wrote in.</summary>
    public async Task SelectAsync(EntryRow? row)
    {
        if (ReferenceEquals(SelectedRow, row)) return;

        var leaving = SelectedRow;

        // Whatever caret was owed was owed to the row being left. An intent that
        // outlives the surface that asked for it lands in whichever one renders
        // next, which is a caret jumping into an entry nobody opened.
        PendingCaret = PendingCaret.None;

        // Set before the flush, so EndEditAsync sees a row the pane has left
        // and can drop it itself rather than saving an empty draft first.
        SelectedRow = row;

        if (EditingRow is { } editing && !ReferenceEquals(editing, row)) await EndEditAsync(editing);

        if (leaving is { IsPersisted: false, IsUntouched: true } draft && Rows.Remove(draft)) ApplyFilter();

        Changed?.Invoke();
    }

    // --- The rows picked out to be changed together ------------------------
    //
    // A set beside SelectedRow rather than an extension of it. The two are
    // different questions and are live at the same time: SelectedRow is "which
    // entry am I reading", a single answer that drives the detail pane, and this
    // is "which entries am I about to retag", which is a set and drives no pane
    // at all. Folding them together would mean opening an entry every time a box
    // was ticked, or losing the open one every time a second row joined.
    //
    // Held by the list's own id — `Id ?? Key` — rather than by row object, so a
    // reload that replaces every EntryRow does not silently empty the selection
    // of everything already persisted. See EntryRow.TaskId.

    private readonly HashSet<string> _selection = new(StringComparer.Ordinal);

    private bool _selectionMode;

    /// <summary>Whether the list is offering a box on every row, because the reader asked it
    /// to. Never off with rows picked: leaving the mode empties the selection
    /// (<see cref="SetSelectionMode"/>), and a selection arriving turns it on.</summary>
    /// <remarks>Rule: .devbook/design/design-principles.md#low-chrome-content-first. Held here,
    /// not on <c>TasksPane</c>, because the <c>Router</c> remounts the pane on every route change.</remarks>
    public bool SelectionMode => _selectionMode;

    /// <summary>Turns the gutter on, or off and empty. Off takes the selection
    /// with it — a picked set the reader has no boxes to inspect would still be
    /// what the next bulk act wrote to.</summary>
    public void SetSelectionMode(bool on)
    {
        if (_selectionMode == on) return;

        _selectionMode = on;

        if (!on) _selection.Clear();

        Changed?.Invoke();
    }

    /// <summary>The picked rows, as the list names them.</summary>
    public IReadOnlyCollection<string> SelectedIds => _selection;

    public int SelectionCount => _selection.Count;

    /// <summary>The picked rows themselves, in the order the list is drawing them, as a
    /// snapshot: a bulk edit calls <see cref="ApplyFilter"/> per row, which may take a row
    /// out of the live selection mid-batch.</summary>
    public IReadOnlyList<EntryRow> SelectedRows =>
        [.. FilteredRows.Where(row => _selection.Contains(row.TaskId))];

    /// <summary>Whether every row in view is picked. Zero of zero is an empty
    /// list rather than a full one.</summary>
    public bool AllVisibleSelected =>
        FilteredRows.Count > 0 && _selection.Count >= FilteredRows.Count;

    /// <summary>Replaces the selection with the whole set the list reported (the list owns
    /// the Shift-range gesture), pruned to the rows in view, and turns
    /// <see cref="SelectionMode"/> on when anything is picked.</summary>
    public void SetSelection(IEnumerable<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);

        var visible = FilteredRows.Select(row => row.TaskId).ToHashSet(StringComparer.Ordinal);

        _selection.Clear();

        foreach (var id in ids.Where(visible.Contains))
        {
            _selection.Add(id);
        }

        // A row can only have been picked by a box, and the boxes are the mode.
        // Anything that reports a selection is therefore reporting from inside it,
        // and the flag says so rather than leaving a bar over a column with
        // nothing ticked in it. Pruning to nothing leaves the mode alone: an empty
        // selection is not a reason to put the gutter away.
        if (_selection.Count > 0) _selectionMode = true;

        Changed?.Invoke();
    }

    /// <summary>Takes every row in view, or gives them all back. Everything in
    /// view rather than everything the store holds: "select all" on a filtered
    /// list means the list, which is also what the count beside it is
    /// counting.</summary>
    public void SetSelectAllVisible(bool selected)
    {
        _selection.Clear();

        if (selected)
        {
            foreach (var row in FilteredRows)
            {
                _selection.Add(row.TaskId);
            }

            // Same invariant as SetSelection: taking every row is picking rows.
            // Giving them all back is not leaving the mode, though — the box that
            // does this is on the bar, and unticking it is not the same act as
            // putting the whole thing down.
            _selectionMode = true;
        }

        Changed?.Invoke();
    }

    /// <summary>Puts the whole thing down: the picked rows and the mode that drew
    /// the boxes. The bar's own way out, and the toggle's — unlike
    /// <see cref="SetSelectAllVisible"/> with <c>false</c>, which leaves Select on.</summary>
    public void ClearSelection()
    {
        _selection.Clear();
        _selectionMode = false;
        Changed?.Invoke();
    }

    /// <summary>Whether the selected entry is showing its canonical markdown rather than its
    /// fields: derived, since the hatch is the selected row being the row with an editor open.</summary>
    /// <remarks>Rule: .devbook/design/content-editing.md#raw-markdown-escape-hatch</remarks>
    public bool RawHatchOpen => SelectedRow is { } row && ReferenceEquals(EditingRow, row);

    /// <summary>Shows or hides the selected entry's canonical markdown — the whole document,
    /// sub-items included, unlike <see cref="BeginEdit"/>. Closing flushes through
    /// <see cref="EndEditAsync"/>, as every other editor here does.</summary>
    /// <remarks>Rule: .devbook/design/content-editing.md#raw-markdown-escape-hatch</remarks>
    public async Task ToggleRawHatchAsync()
    {
        if (SelectedRow is not { } row) return;

        if (ReferenceEquals(EditingRow, row))
        {
            await EndEditAsync(row);
            Changed?.Invoke();
            return;
        }

        if (row.IsReadOnly) return;

        EditingRow = row;

        // Zero, not CountSubItems: the hatch hands over the entry entire, so there
        // are no chapters to hold back. See ChildStartLine — a count of zero is
        // what says "the boundary is the end of the document".
        _editingSubItemCount = 0;
        PendingCaret = PendingCaret.RawMarkdown;
        Changed?.Invoke();
    }

    /// <summary>Which control is owed the caret once the render that creates it has happened,
    /// and <see cref="PendingCaret.None"/> when nothing is. Set here, where the change is
    /// known; cleared by the component, which knows when the element is on screen.</summary>
    public PendingCaret PendingCaret { get; set; }

    /// <summary>The band's sentence, or nothing at all when there is no band. The
    /// Idle arm is spelled out rather than left to the default: a state that has
    /// just been constructed has nothing to report, and inheriting "Saved" would
    /// have it claim a write that never happened.</summary>
    public string SaveStateLabel => SaveState switch
    {
        AppSaveState.Saving => "Saving…",
        AppSaveState.Error => "Couldn't save",
        AppSaveState.Saved => "Saved",
        _ => string.Empty
    };

    /// <summary>Placeholder text shown (via the native textarea placeholder,
    /// never as literal boilerplate to delete) teaching the plain-text format in
    /// the raw hatch while there is nothing in it. A new entry opens on its title
    /// instead (<see cref="NewRow"/>).</summary>
    public const string NewEntryPlaceholder =
        "Title\n`task` `*medium` `!draft`\n\nWrite the details here… use #tags,\n- [ ] a checklist,\n\n## or a heading for a sub-item.";

    /// <summary>Ensures the first line of an entry is a top-level heading. The
    /// first thing typed is always the title, so it is written as one rather
    /// than leaving someone to remember the <c>#</c> — and doing it as text
    /// keeps the markdown honest instead of hiding a title field behind it.
    /// Text inside a leading fence is left alone.</summary>
    public static string EnsureTitleHeading(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return raw;

        var normalized = raw.Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = normalized.Split('\n');

        var first = -1;
        for (var i = 0; i < lines.Length; i++)
        {
            if (lines[i].Trim().Length == 0) continue;
            first = i;
            break;
        }

        if (first < 0) return raw;

        var line = lines[first];
        var trimmed = line.TrimStart();

        if (trimmed.StartsWith('#') || trimmed.StartsWith("```", StringComparison.Ordinal)) return raw;

        lines[first] = "# " + trimmed;
        return string.Join('\n', lines);
    }

    /// <summary>Loads the backlog for a freshly opened view, with <see cref="IsLoading"/> up for
    /// the length of it, and announces the load like any other.</summary>
    /// <remarks>Announced because the shell starts the load, and Blazor does not re-render the
    /// parameterless list just because its parent did.</remarks>
    public async Task InitializeAsync()
    {
        int folder;

        do
        {
            IsLoading = true;
            folder = Volatile.Read(ref _folderMoves);

            try
            {
                await ReconcileRepositoryIdsAsync();
                await ReloadRowsAsync();
            }
            finally
            {
                IsLoading = false;

                // A folder that moved during the read left nothing loaded.
                if (folder == Volatile.Read(ref _folderMoves)) HasLoaded = true;
            }
        }
        while (folder != Volatile.Read(ref _folderMoves) && FollowsTaskList);

        Changed?.Invoke();

        _ = ReadSessionStatesAsync();
    }

    /// <summary>The last known state of each agent session a task links to, with whether the
    /// desktop app archived it, keyed by session id without regard to case; a session never
    /// read, or missing from the record, is absent. Not persisted: the Sessions record owns
    /// it. Held on the list, not each row, so a reload has nothing to carry across.</summary>
    public IReadOnlyDictionary<string, LinkedSession> SessionStates { get; private set; } =
        new Dictionary<string, LinkedSession>(StringComparer.OrdinalIgnoreCase);

    /// <summary>What was last read of one linked session — its state, and whether the
    /// desktop app archived it — or null when nothing is known.</summary>
    public LinkedSession? SessionOf(string sessionId) =>
        SessionStates.TryGetValue(sessionId, out var session) ? session : null;

    /// <summary>
    /// Reads the state of every session the rows link to, in one ask, and redraws.
    /// Started after the first load and after every reload somebody else asked for,
    /// and never awaited there: the list is already on screen, and a session record
    /// that cannot be read leaves the badges as they were. Ends quietly at
    /// <see cref="Dispose"/>.
    /// </summary>
    public async Task ReadSessionStatesAsync()
    {
        if (_sessionStates is null || _untilDisposed.IsCancellationRequested) return;

        var ids = Rows.SelectMany(row => row.SessionLinks)
            .Select(link => link.SessionId)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (ids.Count == 0) return;

        IReadOnlyDictionary<string, LinkedSession> read;
        try
        {
            read = await _sessionStates.StatesOfAsync(ids, _untilDisposed);
        }
        catch (Exception)
        {
            return;
        }

        if (_untilDisposed.IsCancellationRequested) return;

        SessionStates = new Dictionary<string, LinkedSession>(read, StringComparer.OrdinalIgnoreCase);
        Changed?.Invoke();
    }

    /// <summary>Whether the first load of a freshly opened view is still out.
    /// Only that one: a reload over rows already on screen keeps them there.</summary>
    public bool IsLoading { get; private set; }

    /// <summary>Whether <see cref="InitializeAsync"/> has read the list once in this
    /// window. A surface shown in a window whose shell loads nothing — a popped-out
    /// one (local ADR 0098 §6) — loads it while this is false.</summary>
    public bool HasLoaded { get; private set; }

    /// <summary>Whether this window follows the task list; true until a window that draws no
    /// task turns it off. While false nothing but a save already typed reaches the store: a
    /// reload asked for is owed (<see cref="ReloadFromStoreAsync"/>), a changed plan is not
    /// read, and a moved workspace folder only empties the list and unsets
    /// <see cref="HasLoaded"/>.</summary>
    /// <remarks>Setting it reads nothing and clears nothing. Whoever turns it on again loads
    /// the list: <see cref="InitializeAsync"/> while <see cref="HasLoaded"/> is false, else
    /// <see cref="ReloadFromStoreAsync"/>.</remarks>
    public bool FollowsTaskList { get; set; } = true;

    public void SetStatusFilter(string? wire)
    {
        SelectedStatusFilterWire = wire ?? string.Empty;
        ApplyFilter();
    }

    /// <summary>True while the status filter is set aside rather than applied — the Board by
    /// status, where every status is a column. Set aside, not cleared, so the list's choice
    /// survives a visit to the Board; every other part of the filter still applies.</summary>
    public bool StatusFilterSuspended { get; private set; }

    public void SetStatusFilterSuspended(bool suspended)
    {
        if (StatusFilterSuspended == suspended) return;

        StatusFilterSuspended = suspended;
        ApplyFilter();
        Changed?.Invoke();
    }

    /// <summary>Scopes the backlog to one repository, replacing whatever the scope
    /// held — or to every repository, when handed nothing or an alias that is not
    /// configured. The plain press on a scope chip; <see cref="ToggleRepositoryInScope"/>
    /// is the one with a modifier held.</summary>
    public void SetRepositoryFilter(string? repositoryAlias)
    {
        var alias = ResolveAlias(repositoryAlias);

        if (alias.Length == 0
            ? _selectedRepositoryAliases.Count == 0
            : _selectedRepositoryAliases is [var only] && string.Equals(only, alias, StringComparison.Ordinal))
        {
            return;
        }

        _selectedRepositoryAliases.Clear();
        if (alias.Length > 0) _selectedRepositoryAliases.Add(alias);

        ApplyFilter();
        Changed?.Invoke();
    }

    /// <summary>Takes a repository into the scope beside the ones already there, or
    /// back out of it when it is there already. Additive in both directions, the
    /// way <see cref="ToggleTagFilter"/> is: taking the last one out is how the
    /// reader gets back to every repository. An alias nothing is configured under
    /// changes nothing, since there is no chip it could correspond to.</summary>
    public void ToggleRepositoryInScope(string? repositoryAlias)
    {
        var alias = ResolveAlias(repositoryAlias);
        if (alias.Length == 0) return;

        ToggleInScope(alias);
    }

    /// <summary>
    /// Widens the repository scope so <paramref name="row"/> is in it: its repository —
    /// or the Brain, for an entry filed against none — joins the ones already scoped,
    /// and every one already there stays. What an entry opened from outside the list
    /// asks for (local ADR 0098 §9, <c>entry=</c>). Nothing changes, and nothing is
    /// announced, when the scope is every repository or already holds the row; any
    /// other filter in the row's way is <see cref="Reveal"/>'s.
    /// </summary>
    /// <returns>Whether the scope changed.</returns>
    public bool WidenRepositoryScopeTo(EntryRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (_selectedRepositoryAliases.Count == 0 || RowInRepositoryScope(row)) return false;

        _selectedRepositoryAliases.Add(RepositoryFor(row)?.Alias ?? BrainScope.Value);

        ApplyFilter();
        Changed?.Invoke();
        return true;
    }

    /// <summary>Scopes the backlog to the Brain alone — the entries filed against no
    /// repository — replacing whatever the scope held. The plain press on the Brain
    /// chip; nothing to do, and nothing announced, when the Brain is already alone.
    /// <see cref="SetRepositoryFilter"/> with nothing clears the scope instead.</summary>
    public void SetBrainFilter()
    {
        if (_selectedRepositoryAliases is [var only] && BrainScope.Is(only)) return;

        _selectedRepositoryAliases.Clear();
        _selectedRepositoryAliases.Add(BrainScope.Value);

        ApplyFilter();
        Changed?.Invoke();
    }

    /// <summary>Takes the Brain into the scope beside the repositories already there,
    /// or back out of it — the Ctrl-press on the Brain chip, the same gesture
    /// <see cref="ToggleRepositoryInScope"/> is for a repository.</summary>
    public void ToggleBrainInScope() => ToggleInScope(BrainScope.Value);

    private void ToggleInScope(string member)
    {
        if (!_selectedRepositoryAliases.Remove(member)) _selectedRepositoryAliases.Add(member);

        ApplyFilter();
        Changed?.Invoke();
    }

    /// <summary>Drops every scoped repository but the anchor. More than one at a
    /// time is a list affordance — the backlog list is the only reader that can
    /// show several — so the shell asks for this when that list leaves the screen,
    /// and the readers still on it get the one repository each of them can take.
    /// Nothing to do, and nothing announced, with one or none scoped.</summary>
    public void NarrowRepositoryScopeToAnchor()
    {
        if (_selectedRepositoryAliases.Count <= 1) return;

        _selectedRepositoryAliases.RemoveRange(1, _selectedRepositoryAliases.Count - 1);

        ApplyFilter();
        Changed?.Invoke();
    }

    /// <summary>Replaces the scope with a remembered one, in its order, so its anchor comes back
    /// first. The Brain's value (<see cref="BrainScope.Value"/>) comes back as the Brain; an
    /// alias nothing is configured under is dropped, a repeat kept once, and nothing left
    /// means every repository. Filters and announces once, and not at all when unchanged.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-the-repository-scope-is-remembered-on-this-device</remarks>
    public void RestoreRepositoryScope(IReadOnlyList<string> repositoryAliases)
    {
        ArgumentNullException.ThrowIfNull(repositoryAliases);

        // An alias that resolves to nothing is only stale when the list of what is
        // configured was actually read. With the registry unreadable nothing is
        // dropped, because nothing is known to be gone; the caller keeps the
        // remembered scope until it can be resolved.
        if (!RepositoryRegistryReadable) return;

        // A repository archived since is dropped the same way while show archived is
        // off (local ADR 0102 §2): there is no chip for it to be pressed on.
        if (!ReplaceRepositoryScope(FollowedRepositoryScope(repositoryAliases))) return;

        ApplyFilter();
        Changed?.Invoke();
    }

    /// <summary>
    /// The scope as the registry names it now: each alias as its repository answers
    /// to it, so one relabelled since (local ADR 0102) is named by its new alias in
    /// its place, and one that resolves to nothing, or is archived and not shown, is
    /// left out. <see cref="SelectedRepositoryAliases"/> follows a relabel only at the
    /// next filter; this is what to write down before then, so a superseded alias is
    /// not written back over a scope the relabel re-keyed.
    /// </summary>
    public IReadOnlyList<string> FollowedRepositoryAliases => FollowedRepositoryScope(_selectedRepositoryAliases);

    /// <summary><paramref name="aliases"/> resolved through the registry, in order,
    /// each once: the Brain kept, an alias that resolves to no shown repository
    /// dropped.</summary>
    private List<string> FollowedRepositoryScope(IEnumerable<string> aliases) =>
        aliases
            .Select(alias => BrainScope.Is(alias) ? BrainScope.Value : ResolveAliasOrNull(alias))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();

    /// <summary>Makes <paramref name="scope"/> the scope, and says whether that
    /// changed it.</summary>
    private bool ReplaceRepositoryScope(List<string> scope)
    {
        if (scope.SequenceEqual(_selectedRepositoryAliases, StringComparer.Ordinal)) return false;

        _selectedRepositoryAliases.Clear();
        _selectedRepositoryAliases.AddRange(scope);
        return true;
    }

    /// <summary>Whether the shared repository registry (<c>config/repos.json</c>)
    /// was read. False while it is there but unreadable: the configured list is
    /// then not known, so a scope written earlier is neither restored nor
    /// overwritten — see <see cref="RestoreRepositoryScope"/>.</summary>
    public bool RepositoryRegistryReadable => _gitHub.Settings.RegistryError is null;

    /// <summary>The configured spelling of an alias, or empty when nothing is
    /// configured under it.</summary>
    private string ResolveAlias(string? repositoryAlias) => ResolveAliasOrNull(repositoryAlias) ?? string.Empty;

    /// <summary>The configured spelling of an alias, or null when nothing is
    /// configured under it, or when what is configured under it is archived and not
    /// shown, since there is no chip for it then. Never the Brain's empty value, which
    /// no alias is.</summary>
    private string? ResolveAliasOrNull(string? repositoryAlias) =>
        string.IsNullOrEmpty(repositoryAlias)
            ? null
            : _gitHub.Settings.Current.Find(repositoryAlias) is { } repository && IsRepositoryShown(repository)
                ? repository.Alias
                : null;

    /// <summary>Turns the "ready in a plan" scope on or off. See
    /// <see cref="ReadyInPlanOnly"/> for what it keeps.</summary>
    public void SetReadyInPlanFilter(bool only)
    {
        ReadyInPlanOnly = only;
        ApplyFilter();
    }

    /// <summary>Turns the rail's Now, across plans on or off. See
    /// <see cref="NowAcrossPlansOnly"/> for what it keeps.</summary>
    public void SetNowAcrossPlansFilter(bool only)
    {
        if (NowAcrossPlansOnly == only) return;

        NowAcrossPlansOnly = only;
        ApplyFilter();
    }

    /// <summary>Turns the rail's Without plan on or off. See
    /// <see cref="WithoutPlanOnly"/> for what it keeps.</summary>
    public void SetWithoutPlanFilter(bool only)
    {
        if (WithoutPlanOnly == only) return;

        WithoutPlanOnly = only;
        ApplyFilter();
    }

    /// <summary>The list bar's <b>In the queue</b> view: which rows wait for a session.
    /// The pane holds the session queue, so it hands the question over rather than a
    /// list of ids that the next poll would leave stale.</summary>
    private Func<EntryRow, bool>? _isQueued;

    /// <summary>True while the list is narrowed to the entries waiting for a session.</summary>
    public bool QueuedOnly => _isQueued is not null;

    /// <summary>Narrows the list to the rows <paramref name="isQueued"/> says wait for a
    /// session, or lets go of that with null.</summary>
    public void SetQueuedFilter(Func<EntryRow, bool>? isQueued)
    {
        if (_isQueued is null && isQueued is null) return;

        _isQueued = isQueued;
        ApplyFilter();
    }

    /// <summary>The entry a docked session queue item was selected for (local ADR 0097 §14),
    /// or null: while set the list holds that entry alone.</summary>
    public Guid? QueueFocusEntry { get; private set; }

    /// <summary>Narrows the list to the entry <paramref name="entryId"/> a session queue
    /// item names, or lets go of that with null.</summary>
    public void SetQueueFocusEntry(Guid? entryId)
    {
        if (QueueFocusEntry == entryId) return;

        QueueFocusEntry = entryId;
        ApplyFilter();
    }

    /// <summary>Turns the Waiting slice on or off. See
    /// <see cref="WaitingForOnly"/> for what it keeps and how it is ordered.</summary>
    public void SetWaitingForFilter(bool only)
    {
        WaitingForOnly = only;

        // A waiting task is never a next action, so the two slices are one of a pair.
        if (only)
        {
            NextActionsOnly = false;
            SelectedArea = null;
        }

        ApplyFilter();
    }

    /// <summary>Adds a tag to the selection, or takes it back out when it is
    /// already there. Bare and lower-cased the way the parser stores one;
    /// <see cref="UntaggedTag"/> asks for the entries with no tags. Additive in
    /// both directions, so an empty selection — every tag unpressed — is how the
    /// reader gets back to all of them.
    /// <para>
    /// Plans are the exception: a reader looks at one plan at a time, so pressing a
    /// plan — or <see cref="NoPlanTag"/>, which is a plan chip too — lets go of any
    /// other plan pressed before it. People and general tags beside it stay.
    /// </para></summary>
    public void ToggleTagFilter(string? tag)
    {
        if (string.IsNullOrEmpty(tag)) return;

        // Any press in the plan group is the reader taking the plan back, so a plan
        // ShowPlan held on the bar is let go.
        if (IsPlanFilter(tag)) LetGoOfShownPlan();

        if (!_selectedTags.Remove(tag))
        {
            if (IsPlanFilter(tag)) _selectedTags.RemoveWhere(IsPlanFilter);

            _selectedTags.Add(tag);
        }

        ApplyFilter();
    }

    private static bool IsPlanFilter(string tag) =>
        tag == NoPlanTag || TagText.Kind(tag) is TagKind.Plan;

    /// <summary>
    /// Lets go of the plan rail's selection — a pressed plan, No plan, a plan
    /// <see cref="ShowPlan"/> holds, Now across plans and Without plan — for My Day,
    /// which shows over the whole of today rather than one rail item (local ADR 0097 §13).
    /// People and general tags, and My Day, stay.
    /// </summary>
    public void LetGoOfPlanSelection()
    {
        if (_shownPlan is null && !NowAcrossPlansOnly && !WithoutPlanOnly && !_selectedTags.Any(IsPlanFilter)) return;

        LetGoOfShownPlan();
        _selectedTags.RemoveWhere(IsPlanFilter);
        NowAcrossPlansOnly = false;
        WithoutPlanOnly = false;
        ApplyFilter();
    }

    /// <summary>Shows one plan's work, for a roadmap item's "Open in Tasks":
    /// <paramref name="planTag"/> becomes the one plan chip pressed, and the list shows
    /// every entry the roadmap gathers under the item (<see cref="InShownPlan"/>). Every
    /// other scope that could hide that work goes back to all, never the Brain alone;
    /// people and general tags stay pressed. The plan is held on the bar until the reader
    /// lets go of it, even at a count of 0 (<see cref="RebuildTagFilters"/>).</summary>
    /// <remarks>Rule: .devbook/domain/work/domain.md#roadmap-item-gathering</remarks>
    /// <param name="planTag">The plan tag with its <c>+</c>, as a chip's value.</param>
    /// <param name="linkedTaskId">The task the roadmap item links, when it links one;
    /// listed whether or not it carries the tag.</param>
    public void ShowPlan(string planTag, Guid? linkedTaskId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(planTag);

        if (TagText.Kind(planTag) is not TagKind.Plan)
        {
            throw new ArgumentException($"'{planTag}' is not a plan tag.", nameof(planTag));
        }

        _shownPlan = planTag.ToLowerInvariant();
        _shownPlanTask = linkedTaskId;
        _selectedTags.RemoveWhere(IsPlanFilter);
        _selectedTags.Add(_shownPlan);

        _selectedRepositoryAliases.Clear();
        MyDayOn = null;
        ReadyInPlanOnly = false;
        NowAcrossPlansOnly = false;
        WithoutPlanOnly = false;
        WaitingForOnly = false;
        NextActionsOnly = false;
        QueueFocusEntry = null;
        SelectedArea = null;
        SelectedSource = null;
        SelectedType = null;
        SelectedStatusFilterWire = string.Empty;

        ApplyFilter();
        Changed?.Invoke();
    }

    /// <summary>Turns the My Day scope on for a date, or off when handed null. The
    /// caller supplies the date because the caller is what has the clock; see
    /// <see cref="MyDayOn"/>.</summary>
    public void SetMyDayFilter(DateOnly? date)
    {
        MyDayOn = date;
        ApplyFilter();
    }

    /// <summary>Widens exactly the scopes hiding <paramref name="row"/> until it is in view,
    /// each asked the question <see cref="ApplyFilter"/> asks, in one pass and one
    /// <see cref="ApplyFilter"/>; raises no <see cref="Changed"/>. Answers whether
    /// anything had to change.</summary>
    public bool Reveal(EntryRow row)
    {
        if (FilteredRows.Any(visible => ReferenceEquals(visible, row))) return false;

        var widened = false;

        if (_selectedRepositoryAliases.Count > 0 && !RowInRepositoryScope(row))
        {
            _selectedRepositoryAliases.Clear();
            widened = true;
        }

        if (MyDayOn is { } myDay && !IsInMyDay(row, myDay))
        {
            MyDayOn = null;
            widened = true;
        }

        // The scope most likely to be the one in the way here: a "waiting for"
        // name is followed off a ready row, and the step it names is often a
        // draft, or in no plan.
        if (ReadyInPlanOnly && !IsReadyInPlan(row))
        {
            ReadyInPlanOnly = false;
            widened = true;
        }

        if (NowAcrossPlansOnly && !IsInPlanSession(row))
        {
            NowAcrossPlansOnly = false;
            widened = true;
        }

        if (WithoutPlanOnly && !IsOpenUnplanned(row))
        {
            WithoutPlanOnly = false;
            widened = true;
        }

        if (_isQueued is { } isQueued && !isQueued(row))
        {
            _isQueued = null;
            widened = true;
        }

        if (QueueFocusEntry is { } focused && row.Id != focused)
        {
            QueueFocusEntry = null;
            widened = true;
        }

        if (WaitingForOnly && !IsWaitingForSomeone(row))
        {
            WaitingForOnly = false;
            widened = true;
        }

        if (NextActionsOnly && !IsNextAction(row))
        {
            NextActionsOnly = false;
            SelectedArea = null;
            widened = true;
        }

        if (NextActionsOnly && SelectedArea is { } area && !IsInArea(row, area))
        {
            SelectedArea = null;
            widened = true;
        }

        if (SelectedSource is { } source && !IsFromSource(row, source))
        {
            SelectedSource = null;
            widened = true;
        }

        if (SelectedType is { } type && row.PreviewType != type)
        {
            SelectedType = null;
            widened = true;
        }

        if (!string.IsNullOrWhiteSpace(SelectedStatusFilterWire)
            && !MatchesStatusWire(row, SelectedStatusFilterWire))
        {
            SelectedStatusFilterWire = string.Empty;
            widened = true;
        }

        if (_selectedTags.Count > 0
            && !MatchesSelectedTags(row))
        {
            _selectedTags.Clear();
            widened = true;
        }

        if (widened) ApplyFilter();

        return widened;
    }

    /// <summary>Appends a new, unsaved draft row at the end of the list and opens it in the
    /// detail pane, on its title; it is persisted once it has a title line. It is seeded
    /// with the scope's anchor repository (<see cref="RowBelongsToSelectedRepository"/>)
    /// and My Day date, so it stays in view once saved — never an area, nor a
    /// <c>`repo:`</c> for the Brain. A <paramref name="status"/> other than Draft seeds
    /// that status, for the Board's "+ New entry" at the foot of a column.</summary>
    /// <remarks>Term: .devbook/domain/work/domain.task.md#task</remarks>
    public void NewRow(EntryStatus? status = null, string? planTag = null)
    {
        var row = new EntryRow();

        var seedRepository = AnchorRepositoryAlias.Length > 0 ? AnchorRepositoryAlias : null;
        var seedStatus = status is { } wanted && wanted != EntryStatus.Draft ? wanted : (EntryStatus?)null;
        // The plan selected on the rail, which the new entry joins (local ADR 0097 §13).
        var seedPlan = TagText.Kind(planTag) is TagKind.Plan ? planTag : null;

        if (seedRepository is not null || MyDayOn is not null || seedStatus is not null || SelectedType is not null || seedPlan is not null)
        {
            var tokens = $"`{EntryTextParser.TypeToken(SelectedType ?? EntryType.Task)}` `*medium` `!draft`";
            if (seedRepository is not null) tokens += $" `repo:{seedRepository}`";

            row.RawText = $"# \n{tokens}\n";
            if (MyDayOn is { } myDay) row.RawText = EntryTextParser.WithMyDay(row.RawText, myDay);
            if (seedStatus is { } seeded) row.RawText = EntryTextParser.WithStatus(row.RawText, seeded);
            if (seedPlan is not null) row.RawText = EntryTextParser.WithTags(row.RawText, [seedPlan]);
            row.SeedText = row.RawText;
        }

        Rows.Add(row);

        // Selected, and no editor opened on it. The canonical markdown stays behind
        // Ctrl+Shift+M, because that is what makes it the escape hatch
        // `.devbook/design/content-editing.md#raw-markdown-escape-hatch` describes rather
        // than "the primary surface #editing-model rules out" — and opening it here
        // put two writing surfaces on one entry: a mono textarea holding the
        // placeholder template, under the entry's own empty body editor.
        //
        // The caret goes in the title instead. It is the one thing a new entry
        // cannot do without — nothing saves until there is a title line — so it is
        // also the field a reader was going to type in next either way.
        SelectedRow = row;
        PendingCaret = PendingCaret.EntryTitle;
        ApplyFilter();
    }

    /// <summary>Appends a new, unsaved draft row that waits on <paramref name="parent"/> and opens
    /// it on its empty title, as <see cref="NewRow"/> does. It seeds the text a person would have
    /// typed, so every save goes through the one grammar. Does nothing for a parent with no id,
    /// which no <c>after:</c> token can name.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-a-follow-up-made-from-an-entry-takes-only-where-it-is-filed</remarks>
    public void NewFollowUpRow(EntryRow parent)
    {
        ArgumentNullException.ThrowIfNull(parent);

        if (parent.Id is not { } parentId)
        {
            // Nothing to point at. The pane disables the act for exactly this and
            // says why, so reaching here means the caller went around it.
            return;
        }

        var row = new EntryRow();

        var seedArea = string.IsNullOrWhiteSpace(parent.PreviewArea) ? null : parent.PreviewArea;

        var tokens = "`task` `*medium` `!draft`";
        if (seedArea is not null) tokens += $" `@{seedArea}`";
        foreach (var repo in parent.PreviewRepoIds) tokens += $" `repo:{repo}`";
        tokens += $" `after:{parentId}`";

        row.RawText = $"# \n{tokens}\n";
        row.SeedText = row.RawText;

        Rows.Add(row);

        SelectedRow = row;
        PendingCaret = PendingCaret.EntryTitle;
        ApplyFilter();
    }

    /// <summary>Saves a new task titled <paramref name="title"/> and answers with its id, for
    /// the Goals view's "New task" row (local ADR 0097 §2), which attaches it to the goal
    /// itself. It starts as <see cref="NewRow"/> starts an entry, filed in the anchored
    /// repository, its title on one line with line breaks folded to spaces. The row is in
    /// <see cref="Rows"/> when this answers; a refusal leaves no row behind.</summary>
    public async Task<Result<Guid>> CreateTaskAsync(string title)
    {
        var line = string.Join(' ', (title ?? string.Empty).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).Trim();

        var tokens = "`task` `*medium` `!draft`";
        if (AnchorRepositoryAlias.Length > 0) tokens += $" `repo:{AnchorRepositoryAlias}`";
        var text = EntryTextParser.WithTitle($"# \n{tokens}\n", line);

        var row = new EntryRow { RawText = text };
        Rows.Add(row);

        var saved = await ApplySegmentAsync(row, text, rewriteText: true);
        if (saved is Failure || row.Id is not { } id)
        {
            Rows.Remove(row);
            ApplyFilter();
            Changed?.Invoke();
            return Result.Failure<Guid>(saved switch
            {
                Failure { Error: var error } => error,
                _ => Error.Unexpected("entry.save_failed", "The task was not saved."),
            });
        }

        ApplyFilter();
        Changed?.Invoke();
        return id;
    }

    /// <summary>Brings in a plan — a block of entry text naming one or more prompts — as
    /// backlog entries in one step, through the module's use case (local ADR 0096), then
    /// reloads the rows so they show. The dialog's repository matches and default
    /// repository pass through untouched.</summary>
    /// <returns>The sentence the dialog reports, on failure and on success alike.</returns>
    /// <remarks>Rule: .devbook/domain/work/features.task.md#import</remarks>
    public async Task<string> ImportPlanAsync(
        string rawText,
        string? defaultRepo = null,
        IReadOnlyDictionary<string, string>? repoMatches = null,
        bool layOutOnRoadmap = false)
    {
        SetSaveState(AppSaveState.Saving);

        Result<ImportPlan.Response> result;
        try
        {
            result = await WritingHereAsync("importing a plan", () => _tasks.ImportPlan.Handle(new ImportPlan.Command(rawText, defaultRepo, repoMatches, LayOutOnRoadmap: layOutOnRoadmap)));
        }
        catch
        {
            SetSaveState(AppSaveState.Error);
            return "Import failed.";
        }

        SetSaveState(AppSaveState.Saved);

        return result switch
        {
            Ok<ImportPlan.Response>(var imported) => await ImportedAsync(imported),
            Failure { Error: var error } => error.Message,
        };

        async Task<string> ImportedAsync(ImportPlan.Response imported)
        {
            await ReloadRowsAsync();
            Changed?.Invoke();

            return ImportPlanResultSentence.Describe(imported);
        }
    }

    // --- Editing ---------------------------------------------------------

    /// <summary>Swaps a row from its rendered form to raw markdown.</summary>
    public void BeginEdit(EntryRow row)
    {
        // Reserved for future truly read-only sources; local and repository
        // backlog rows are both editable.
        if (row.IsReadOnly) return;
        if (ReferenceEquals(EditingRow, row)) return;
        EditingRow = row;

        // The editor shows the entry without its sub-items, so it has to be
        // agreed up front which chapters those are. Working it out afresh from
        // the text on every keystroke means a `##` heading somebody has just
        // typed counts as one, and the chapter below it is handed back a second
        // time — once per keystroke.
        _editingSubItemCount = EntryTextParser.CountSubItems(row.RawText);
        PendingCaret = PendingCaret.RawMarkdown;
    }

    public string EntryEditText(EntryRow row) =>
        ReferenceEquals(EditingRow, row)
            ? EntryTextParser.GetParentText(row.RawText, _editingSubItemCount)
            : row.RawText;

    /// <summary>Called on every keystroke; schedules a debounced parse+save.</summary>
    public void OnRawTextInput(EntryRow row, string value)
    {
        row.RawText = ReferenceEquals(EditingRow, row)
            ? EntryTextParser.ReplaceParentText(row.RawText, value, _editingSubItemCount)
            : value;
        ScheduleDebouncedSave(row);
    }

    /// <summary>Leaves the editor: flushes any pending debounce immediately and
    /// returns the row to its rendered form. This is what makes tabbing out of
    /// an entry save it.</summary>
    public async Task EndEditAsync(EntryRow row)
    {
        CancelDebounce(row);

        // The editor is closing, and with it any caret it had not been given yet —
        // for the reason SelectAsync gives. A flush is also what turns a brand-new
        // draft into an entry with text in it, so the caret its creation asked for
        // is not owed either.
        PendingCaret = PendingCaret.None;

        if (ReferenceEquals(EditingRow, row))
        {
            EditingRow = null;
            _editingSubItemCount = -1;
        }

        // An entry someone opened and left untouched was never an entry. Drop
        // it rather than leaving an "Untitled" husk in the list.
        //
        // Once they have actually left it, though: with the detail pane still open
        // on this row, closing the raw hatch is a move between two surfaces on the
        // same entry, and deleting the entry out from under it would answer a
        // keystroke about one control by discarding the document. SelectAsync says
        // the same sentence for the row the pane moves off.
        if (!row.IsPersisted && row.IsUntouched && !ReferenceEquals(SelectedRow, row))
        {
            Rows.Remove(row);
            ApplyFilter();
            Changed?.Invoke();
            return;
        }

        // Whatever went on line one is the title, so it is written as a heading
        // now rather than silently treated as one. Done on flush, not on every
        // keystroke, so the caret never jumps mid-word.
        row.RawText = EnsureTitleHeading(row.RawText);

        await SaveRowAsync(row, isFlush: true);

        // What was just typed can change which area an entry belongs to, so the
        // area chips are rebuilt against the text as it now stands.
        ApplyFilter();
        Changed?.Invoke();

        // The caret is gone and the flush has landed: a reload that arrived
        // while either was true is owed now. After the render above rather
        // than instead of it, so the row shows what was typed before it shows
        // what somebody else wrote.
        await DrainDeferredReloadAsync();

        // A merge that finished this entry while its editor was open waited for the
        // editor to close — after the reload, so it acts on the rows as they now
        // stand. Here and not in the drain above: that one also runs after a
        // debounced save, on the timer's thread, and a move made there would race
        // the dispatcher's next keystroke on the same row.
        await FinishOwedOnMergeAsync();
    }

    /// <summary>Explicit, deliberate destructive action — distinct from the
    /// forbidden "Save" gesture, so it stays as a confirmed button.</summary>
    public async Task DeleteRowAsync(EntryRow row)
    {
        if (row.IsReadOnly) return;

        // The delete and the renumbering after it are one gesture, so one change set
        // (local ADR 0086 §7), as they are one Ctrl+Z.
        using var change = ChangeContext.BeginIfNone(ChangeActor.Person, $"deleting “{row.PreviewTitle}”");

        if (await DeleteOneAsync(row) is Failure) return;

        await NormalizeOrderAsync();
        ApplyFilter();
    }

    /// <summary>Takes one row out of the store and the list, with no renumbering or refilter:
    /// those are the batch work <see cref="DeleteRowAsync"/> and <see cref="BulkDeleteAsync"/>
    /// do. A store that throws comes back as a failed result, so a batch can carry on; a row
    /// never saved simply leaves the list.</summary>
    private async Task<Result> DeleteOneAsync(EntryRow row)
    {
        CancelDebounce(row);

        // Taken before the row leaves, because undoing the delete puts this text
        // back in this place.
        var index = Rows.IndexOf(row);
        var text = row.RawText;

        if (row.Id is { } id)
        {
            SetSaveState(AppSaveState.Saving);
            try
            {
                // Somebody saved the entry between the read the delete was made on
                // and its write, so nothing was deleted: the row stays, reloaded as
                // the store holds it, and says so, as a stale save does.
                var deleted = await WritingHereAsync("deleting an entry", () => _tasks.Delete.Handle(new DeleteTask.Command(id)));
                Error? refusal = deleted switch
                {
                    Failure failure => failure.Error,
                    _ => null,
                };
                if (refusal is { } refused)
                {
                    if (refused.Code == TaskEntryErrorCodes.StaleWrite)
                    {
                        await ReloadAfterStaleWriteAsync(row);
                        if (_entries.TryGetValue(id, out var stored)) RefreshRowFromEntry(row, stored, rewriteText: false);
                    }
                    else
                    {
                        SetSaveState(AppSaveState.Error);
                    }

                    return deleted;
                }

                _entries.Remove(id);
                _persistedOrder.Remove(id);
                SetSaveState(AppSaveState.Saved);

                if (!_replaying)
                {
                    _history.Record(new TaskDeletedUndoStep($"deleting “{row.PreviewTitle}”", id, text, index));
                }
            }
            catch (Exception exception)
            {
                SetSaveState(AppSaveState.Error);
                return Result.Failure(Error.Unexpected("entry.delete_failed", exception.Message));
            }
        }

        // Closed only once the row is really leaving: a delete the store refused
        // keeps the row, and its editor stays open on it so the typing the
        // cancelled debounce carried — merged onto the reloaded entry — still goes
        // out with the editor's close.
        if (ReferenceEquals(EditingRow, row))
        {
            EditingRow = null;
            _editingSubItemCount = -1;
        }

        // A detail pane open on a deleted entry is a pane about nothing. Closed
        // here rather than left to the view to notice, so there is one answer to
        // "what is selected" and the list is it.
        if (ReferenceEquals(SelectedRow, row)) SelectedRow = null;

        Rows.Remove(row);
        return Result.Success();
    }

    // --- Undo and redo ---------------------------------------------------
    //
    // `.devbook/design/interaction-guidelines.md#undo-and-history`: there is no
    // save gate, so every change lands the moment it is made and Ctrl+Z is how a
    // reader takes one back. The history records what the store saw — the text
    // before and after a save, an entry made or deleted, an order replaced — at
    // the three places every write on this pane already passes through:
    // ApplySegmentAsync, DeleteOneAsync and NormalizeOrderAsync. Inside a text
    // field the browser's own undo stays in charge of the keystrokes; this is
    // what the reader reaches from everywhere else.

    /// <summary>Whether Ctrl+Z has anything to take back.</summary>
    public bool CanUndo => _history.CanUndo;

    /// <summary>Whether Ctrl+Shift+Z has anything to put back.</summary>
    public bool CanRedo => _history.CanRedo;

    /// <summary>Takes back the last change and says so in a toast. A save still waiting on its
    /// debounce is written first, so its typing is on the history. A text change is undone
    /// as a merge (<see cref="EntryTextMerge"/>), so a write somebody else made since stays.</summary>
    /// <remarks>Rule: .devbook/design/interaction-guidelines.md#undo-and-history</remarks>
    /// <returns>Whether a change was taken back: false when there was nothing to
    /// undo, or the store refused it.</returns>
    public async Task<bool> UndoAsync()
    {
        await FlushPendingSavesAsync();

        if (_history.TakeUndo() is not { } step)
        {
            _toasts?.Publish(ToastMessage.Info("Nothing to undo", UndoTestId));
            return false;
        }

        bool undone;
        _replaying = true;
        try
        {
            // One change set for the whole step, however many entries it puts back.
            using var change = ChangeContext.BeginIfNone(ChangeActor.Person, $"undoing {step.Label}");
            var reverted = await RevertAsync(step);

            // An add whose delete the store turned down took nothing back: the step
            // goes back where Ctrl+Z finds it, not to redo, where redoing it would
            // make a second entry beside the one never deleted. The refusal has
            // said so already.
            undone = !(step is TaskCreatedUndoStep created && RowFor(created.Id) is not null);
            if (undone) _history.Undone(reverted);
            else _history.Redone(step);
        }
        finally
        {
            _replaying = false;
        }

        if (undone) _toasts?.Publish(ToastMessage.Info($"Undid {step.Label}", UndoTestId));
        ApplyFilter();
        Changed?.Invoke();
        return undone;
    }

    /// <summary>Puts back the last change <see cref="UndoAsync"/> took back. Any
    /// new change in between empties what there is to redo.</summary>
    /// <returns>Whether a change was put back: false when there was nothing to
    /// redo, or the store refused it.</returns>
    public async Task<bool> RedoAsync()
    {
        await FlushPendingSavesAsync();

        if (_history.TakeRedo() is not { } step)
        {
            _toasts?.Publish(ToastMessage.Info("Nothing to redo", UndoTestId));
            return false;
        }

        bool redone;
        _replaying = true;
        try
        {
            using var change = ChangeContext.BeginIfNone(ChangeActor.Person, $"redoing {step.Label}");
            var reapplied = await ReapplyAsync(step);

            // The mirror of UndoAsync's refused add: a delete the store refused
            // stays to redo, or undoing it would recreate an entry never deleted.
            redone = !(step is TaskDeletedUndoStep deleted && RowFor(deleted.Id) is not null);
            if (redone) _history.Redone(reapplied);
            else _history.Undone(step);
        }
        finally
        {
            _replaying = false;
        }

        if (redone) _toasts?.Publish(ToastMessage.Info($"Redid {step.Label}", UndoTestId));
        ApplyFilter();
        Changed?.Invoke();
        return redone;
    }

    /// <summary>
    /// Puts one successful save on the history.
    /// <para>
    /// A debounced save is <paramref name="open"/>: the reader is still typing,
    /// and the next save of the same entry joins this step. The flush that ends
    /// the editor closes it, so one typing session is one Ctrl+Z.
    /// </para>
    /// </summary>
    private void RecordSave(TaskView entry, bool created, string? before, bool open)
    {
        if (_replaying || _outsideHistory.Value) return;

        var after = EntryTextParser.ToRawText(entry);
        var label = $"editing “{entry.Title}”";

        if (created)
        {
            _history.Record(new TaskCreatedUndoStep($"adding “{entry.Title}”", entry.Id, after, open));
            return;
        }

        if (before is not null) _history.RecordText(label, entry.Id, before, after, open);
    }

    /// <summary>Where a just-created entry stands among the entries the store
    /// already ranks: it is saved with its list position as its rank.</summary>
    private int PersistedRowsBefore(EntryRow row) =>
        Math.Min(
            Rows.TakeWhile(other => !ReferenceEquals(other, row)).Count(other => other.Id is not null),
            _persistedOrder.Count);

    /// <summary>
    /// Records <paramref name="ids"/> as the order now stored, and the order it
    /// replaced as an undo step when the same entries simply moved. An order that
    /// changed because an entry arrived or left is that arrival's or departure's
    /// own step, not a reorder.
    /// </summary>
    private void RecordOrder(List<Guid> ids)
    {
        var before = _persistedOrder;
        _persistedOrder = ids;

        if (_replaying || _outsideHistory.Value || before.SequenceEqual(ids) || !before.ToHashSet().SetEquals(ids)) return;

        _history.Record(new TaskOrderUndoStep("reordering", before, ids));
    }

    /// <summary>Writes every save still waiting on its debounce and waits for the saves already
    /// running, until there is neither.</summary>
    /// <remarks>Reads no <see cref="Rows"/>: a quit runs this off the renderer's thread, which
    /// may be changing the list.</remarks>
    private async Task FlushPendingSavesAsync()
    {
        while (true)
        {
            Task[] running;
            EntryRow[] waiting;
            EntryRow[] free;
            lock (_debounceTimers)
            {
                running = [.. _runningSaves];
                waiting = [.. _debounceTimers.Values.Select(armed => armed.Row)];
                free = [.. waiting.Where(row => !_rowSaves.ContainsKey(row.Key))];
            }

            if (running.Length == 0 && waiting.Length == 0) return;

            // At a sign-out a save begun on the UI thread cannot finish before the app answers:
            // only its own row waits for it.
            if (free.Length == 0) await Task.WhenAny(running);

            foreach (var row in free)
            {
                // Saved only while its arm was still waiting: one that came due in the
                // meantime has been saved by its own callback.
                if (CancelDebounce(row)) await SaveRowAsync(row, isFlush: false);
            }
        }
    }

    /// <summary>Applies the opposite of <paramref name="step"/> and returns the
    /// step to keep for redo — the same one, or one that knows what the undo
    /// found (the text an entry had when its creation was taken back).</summary>
    private async Task<TaskUndoStep> RevertAsync(TaskUndoStep step)
    {
        switch (step)
        {
            case TaskTextUndoStep text:
                await RewriteTowardsAsync(text.Id, from: text.After, to: text.Before);
                return step;

            case TaskCreatedUndoStep created:
                return await RemoveRecordedAsync(created.Id) is { } gone
                    ? created with { Text = gone.Text, Index = gone.Index }
                    : step;

            case TaskDeletedUndoStep deleted:
                await RecreateAsync(deleted.Id, deleted.Text, deleted.Index);
                return step;

            case TaskOrderUndoStep order:
                await PutInOrderAsync(order.Before);
                return step;

            case TaskGroupUndoStep group:
                var reverted = new List<TaskUndoStep>(group.Steps.Count);
                for (var i = group.Steps.Count - 1; i >= 0; i--)
                {
                    reverted.Insert(0, await RevertAsync(group.Steps[i]));
                }

                return group with { Steps = reverted };

            default:
                return step;
        }
    }

    /// <summary>Applies <paramref name="step"/> again and returns the step to
    /// keep for the next undo.</summary>
    private async Task<TaskUndoStep> ReapplyAsync(TaskUndoStep step)
    {
        switch (step)
        {
            case TaskTextUndoStep text:
                await RewriteTowardsAsync(text.Id, from: text.Before, to: text.After);
                return step;

            case TaskCreatedUndoStep created:
                await RecreateAsync(created.Id, created.Text, created.Index);
                return step;

            case TaskDeletedUndoStep deleted:
                return await RemoveRecordedAsync(deleted.Id) is { } gone
                    ? deleted with { Text = gone.Text, Index = gone.Index }
                    : step;

            case TaskOrderUndoStep order:
                await PutInOrderAsync(order.After);
                return step;

            case TaskGroupUndoStep group:
                var reapplied = new List<TaskUndoStep>(group.Steps.Count);
                foreach (var inner in group.Steps)
                {
                    reapplied.Add(await ReapplyAsync(inner));
                }

                return group with { Steps = reapplied };

            default:
                return step;
        }
    }

    private EntryRow? RowFor(Guid recordedId)
    {
        var id = _history.Resolve(recordedId);
        return Rows.FirstOrDefault(row => row.Id == id);
    }

    /// <summary>
    /// Takes the change from <paramref name="from"/> to <paramref name="to"/>
    /// out of — or puts it into — the entry as it stands. A three-way merge with
    /// <paramref name="from"/> as the base, so an outside write since the change
    /// is kept and only this change moves.
    /// </summary>
    private async Task RewriteTowardsAsync(Guid recordedId, string from, string to)
    {
        if (RowFor(recordedId) is not { } row || row.Id is not { } id) return;

        var current = _entries.TryGetValue(id, out var stored) ? EntryTextParser.ToRawText(stored) : row.RawText;
        var target = string.Equals(current, from, StringComparison.Ordinal)
            ? to
            : EntryTextMerge.Merge(from, to, current).Text;

        row.RawText = target;
        await ApplySegmentAsync(row, target, rewriteText: true);
    }

    /// <summary>Deletes the entry a step recorded and answers with the text and
    /// place it had, or null when it has left the list.</summary>
    private async Task<(string Text, int Index)?> RemoveRecordedAsync(Guid recordedId)
    {
        if (RowFor(recordedId) is not { } row) return null;

        var text = row.RawText;
        var index = Rows.IndexOf(row);

        if (await DeleteOneAsync(row) is Failure) return null;

        await NormalizeOrderAsync();
        return (text, index);
    }

    /// <summary>Saves <paramref name="text"/> as a new entry at
    /// <paramref name="index"/>. The store hands out a new id, which the history
    /// learns as the recorded one's successor.</summary>
    private async Task RecreateAsync(Guid recordedId, string text, int index)
    {
        var row = new EntryRow { RawText = text };
        Rows.Insert(index < 0 ? Rows.Count : Math.Min(index, Rows.Count), row);

        await ApplySegmentAsync(row, text, rewriteText: true);

        if (row.Id is { } id)
        {
            _history.Alias(recordedId, id);
        }
        else
        {
            Rows.Remove(row);
        }

        await NormalizeOrderAsync();
    }

    /// <summary>Puts the recorded entries back in <paramref name="recordedIds"/>'
    /// order, among the slots they hold now, so an entry added since keeps its
    /// place.</summary>
    private async Task PutInOrderAsync(IReadOnlyList<Guid> recordedIds)
    {
        var rank = new Dictionary<Guid, int>();
        foreach (var recorded in recordedIds)
        {
            rank.TryAdd(_history.Resolve(recorded), rank.Count);
        }

        var moving = Rows.Where(row => row.Id is { } id && rank.ContainsKey(id)).ToList();
        var slots = moving.Select(row => Rows.IndexOf(row)).Order().ToList();
        var ordered = moving.OrderBy(row => rank[row.Id!.Value]).ToList();

        for (var i = 0; i < slots.Count; i++)
        {
            Rows[slots[i]] = ordered[i];
        }

        await NormalizeOrderAsync();
    }

    // --- Reordering ------------------------------------------------------
    //
    // No drag state here any more. The shared task list owns the whole gesture —
    // which row is moving, which one it is over, the previewed order, the keyboard
    // equivalent and the announcement — and tells the host one thing: this row
    // landed on that one. Holding a DraggedRow beside that would be the same fact
    // twice, with the pane's copy able to disagree with the list's.

    /// <summary>
    /// Moves <paramref name="row"/> into <paramref name="target"/>'s place.
    /// <para>
    /// A destination rather than a direction, because that is what a drop is: the
    /// moved row takes the target's slot. "Before" and "after" stop meaning what
    /// the reader saw at the ends of a list, which is why the shared list reports
    /// a target and nothing else.
    /// </para>
    /// </summary>
    public async Task MoveEntryAsync(EntryRow row, EntryRow target)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(target);

        if (row.IsReadOnly || ReferenceEquals(row, target)) return;

        using var change = ChangeContext.BeginIfNone(ChangeActor.Person, $"moving “{row.PreviewTitle}”");

        // The Waiting slice draws the rows in follow-up order, not rank order, so a
        // neighbour there is no neighbour in the rank: a move would change a rank the
        // reader cannot see and change nothing they can. The Next actions slice draws
        // them by context, for the same reason.
        if (InGroupedSlice) return;

        var from = Rows.IndexOf(row);
        var to = Rows.IndexOf(target);
        if (from < 0 || to < 0 || from == to) return;

        // Remove first, then insert at the index the target held *before* the
        // removal. That is exactly what TaskMove.ApplyTo does, and it has to be:
        // the list previews a drop by applying that method to the rows it was
        // handed, so any other arithmetic here would put the row somewhere the
        // reader had not been shown.
        Rows.RemoveAt(from);
        Rows.Insert(to, row);

        await NormalizeOrderAsync();
        ApplyFilter();
        Changed?.Invoke();
    }

    /// <summary>True when sorting by status would move something the filters
    /// show — the button is offered disabled rather than as a press that does
    /// nothing.</summary>
    public bool CanSortVisibleByStatus
    {
        get
        {
            // Not in the Waiting slice: the rows it shows are in follow-up order, and
            // the sort reads its input as rank order (see MoveEntryAsync). Nor in Next
            // actions, which shows them by context.
            if (InGroupedSlice) return false;

            var shown = FilteredRows;
            return Read(
                _canSortVisibleByStatus,
                _ =>
                {
                    var visible = SortableRows(shown).ToList();
                    return !visible.SequenceEqual(StatusSortOrder(visible));
                },
                alsoFrom: shown);
        }
    }

    private readonly RowsReading<bool> _canSortVisibleByStatus = new();

    /// <summary>Re-ranks the rows the filters show by status — done, in progress, ready, draft,
    /// archived — then by title number, then hand-made order, never above a row they wait
    /// for (<see cref="StatusSortOrder"/>). Only among the slots those rows already hold:
    /// hidden rows and unsaved drafts keep their exact position.</summary>
    public async Task SortVisibleByStatusAsync()
    {
        var visible = SortableRows(FilteredRows).ToList();
        if (visible.Count < 2 || !CanSortVisibleByStatus) return;

        using var change = ChangeContext.BeginIfNone(ChangeActor.Person, "sorting by status");

        var slots = visible.Select(row => Rows.IndexOf(row)).Order().ToList();
        var sorted = StatusSortOrder(visible);
        for (var i = 0; i < slots.Count; i++)
        {
            Rows[slots[i]] = sorted[i];
        }

        await NormalizeOrderAsync();
        ApplyFilter();
        Changed?.Invoke();
    }

    private static IEnumerable<EntryRow> SortableRows(IEnumerable<EntryRow> rows) =>
        rows.Where(row => row.IsPersisted && !row.IsReadOnly);

    /// <summary>The status order of <paramref name="visible"/> (given in list order), held to
    /// one constraint: a row comes after every open row it waits for through the resolved
    /// <c>after:</c> chain, hidden rows included. A predecessor takes the best rank of
    /// anything waiting on it; ties go by <see cref="TitleNumber"/>, then the hand-made
    /// order; a cycle is broken at its best-ranked row.</summary>
    private List<EntryRow> StatusSortOrder(List<EntryRow> visible)
    {
        var dependencies = DependencyIndex();
        var byId = new Dictionary<string, EntryRow>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in Rows.Where(row => row.Id is not null))
        {
            byId.TryAdd(row.Id!.Value.ToString(), row);
        }

        var visibleSet = visible.ToHashSet();
        var waitsFor = visible.ToDictionary(
            row => row,
            row => OpenVisiblePredecessors(row, byId, visibleSet, dependencies));

        var rank = visible.ToDictionary(row => row, row => StatusSortRank(row.PreviewStatus));
        foreach (var (row, predecessors) in waitsFor)
        {
            foreach (var predecessor in predecessors)
            {
                rank[predecessor] = Math.Min(rank[predecessor], StatusSortRank(row.PreviewStatus));
            }
        }

        var best = visible
            .OrderBy(row => rank[row])
            .ThenBy(row => TitleNumber(row.PreviewTitle), Comparer<int[]?>.Create(CompareTitleNumbers))
            .ToList();

        var position = best.Index().ToDictionary(entry => entry.Item, entry => entry.Index);
        var waitingOn = visible
            .SelectMany(row => waitsFor[row], (row, predecessor) => (Row: row, Predecessor: predecessor))
            .ToLookup(wait => wait.Predecessor, wait => wait.Row);
        var outstanding = visible.ToDictionary(row => row, row => waitsFor[row].Count);
        var unblocked = new PriorityQueue<EntryRow, int>(
            best.Where(row => outstanding[row] == 0).Select(row => (row, position[row])));

        var placed = new HashSet<EntryRow>();
        var sorted = new List<EntryRow>(visible.Count);
        var bestLeft = 0;
        while (sorted.Count < visible.Count)
        {
            if (!unblocked.TryDequeue(out var next, out _))
            {
                // Every row left is in a cycle or behind one: the best-ranked goes first.
                while (placed.Contains(best[bestLeft])) bestLeft++;
                next = best[bestLeft];
            }

            placed.Add(next);
            sorted.Add(next);

            foreach (var waiting in waitingOn[next])
            {
                if (--outstanding[waiting] == 0 && !placed.Contains(waiting)) unblocked.Enqueue(waiting, position[waiting]);
            }
        }

        return sorted;
    }

    /// <summary>The visible rows <paramref name="row"/> waits for, directly or
    /// through any chain of open predecessors, hidden ones included.</summary>
    private static HashSet<EntryRow> OpenVisiblePredecessors(
        EntryRow row,
        Dictionary<string, EntryRow> byId,
        HashSet<EntryRow> visibleSet,
        DependencyResolution.CandidateIndex dependencies)
    {
        var found = new HashSet<EntryRow>();
        var seen = new HashSet<EntryRow> { row };
        var pending = new Stack<EntryRow>([row]);
        while (pending.TryPop(out var current))
        {
            var dependsOn = ResolvedDependsOn(current, dependencies);

            foreach (var id in dependsOn)
            {
                if (!byId.TryGetValue(id, out var predecessor)
                    || predecessor.PreviewStatus is EntryStatus.Done or EntryStatus.Archived
                    || !seen.Add(predecessor))
                {
                    continue;
                }

                if (visibleSet.Contains(predecessor)) found.Add(predecessor);
                pending.Push(predecessor);
            }
        }

        return found;
    }

    private static int StatusSortRank(EntryStatus status) => status switch
    {
        EntryStatus.Done => 0,
        EntryStatus.InProgress => 1,
        EntryStatus.Ready => 2,
        EntryStatus.Draft => 3,
        _ => 4,
    };

    /// <summary>
    /// The number <paramref name="title"/> starts with, as its dot-separated
    /// parts — "9 - Land" is [9], "1.2. Step" is [1, 2] — or null when it starts
    /// with none. The number must end at a space, punctuation or the title's
    /// end, so "3D printer" is unnumbered.
    /// </summary>
    private static int[]? TitleNumber(string? title)
    {
        var text = (title ?? string.Empty).TrimStart().TrimStart('#');
        var parts = new List<int>();
        var i = 0;
        while (true)
        {
            var start = i;
            while (i < text.Length && char.IsAsciiDigit(text[i])) i++;
            if (i == start || !int.TryParse(text.AsSpan(start, i - start), NumberStyles.None, CultureInfo.InvariantCulture, out var part))
            {
                return null;
            }

            parts.Add(part);
            if (i + 1 < text.Length && text[i] == '.' && char.IsAsciiDigit(text[i + 1]))
            {
                i++;
                continue;
            }

            return i == text.Length || char.IsWhiteSpace(text[i]) || char.IsPunctuation(text[i]) || char.IsSymbol(text[i])
                ? [.. parts]
                : null;
        }
    }

    /// <summary>Orders title numbers part by part, a prefix first; a numbered
    /// title before an unnumbered one; two unnumbered titles as equal.</summary>
    private static int CompareTitleNumbers(int[]? left, int[]? right)
    {
        if (left is null || right is null) return (left is null ? 1 : 0) - (right is null ? 1 : 0);

        for (var i = 0; i < Math.Min(left.Length, right.Length); i++)
        {
            var compared = left[i].CompareTo(right[i]);
            if (compared != 0) return compared;
        }

        return left.Length.CompareTo(right.Length);
    }

    // --- Sub-items -------------------------------------------------------

    public async Task ChangeTypeAsync(EntryRow row, EntryType type) =>
        await RewriteMetadataAsync(row, EntryTextParser.WithType(row.RawText, type));

    public async Task ChangePriorityAsync(EntryRow row, Priority priority) =>
        await RewriteMetadataAsync(row, EntryTextParser.WithPriority(row.RawText, priority));

    /// <summary>Estimates the entry at a number of story points, or clears the
    /// estimate. Null clears for the same reason the scheduling fields do: absent
    /// means absent, so an unset effort carries no token rather than an
    /// <c>effort:</c> with nothing after it. Written through the same rewrite path
    /// as priority — the number ends up on the canonical metadata line, which is
    /// the entry.</summary>
    public async Task ChangeEffortAsync(EntryRow row, int? effort) =>
        await RewriteMetadataAsync(row, EntryTextParser.WithEffort(row.RawText, effort));

    public async Task ChangeStatusAsync(EntryRow row, EntryStatus status) =>
        await RewriteMetadataAsync(row, EntryTextParser.WithStatus(row.RawText, status, cascadeSubItems: true), forceWhenEqual: row.Status != status);

    /// <summary>Ticks the entry off on <paramref name="today"/>, or unticks it. Ticking an entry
    /// not yet Done or Archived also moves it to Done in the same save, through the status
    /// picker's rewrite so the steps follow; unticking clears the date and reopens nothing.</summary>
    /// <remarks>Rule: .devbook/domain/work/features.task.md#archive-and-lifecycle</remarks>
    public async Task ToggleCompletedAsync(EntryRow row, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (row.IsPreviewCompleted)
        {
            await ChangeCompletedAsync(row, null);
            return;
        }

        if (row.PreviewStatus is EntryStatus.Done or EntryStatus.Archived)
        {
            await ChangeCompletedAsync(row, today);
            return;
        }

        await RewriteMetadataAsync(
            row,
            EntryTextParser.WithStatus(
                EntryTextParser.WithCompletedOn(row.RawText, today),
                EntryStatus.Done,
                cascadeSubItems: true),
            forceWhenEqual: true);
    }

    /// <summary>A plan task row's check-off: the box reads <see cref="EntryRow.IsPreviewFinished"/>.
    /// Unticking a finished entry clears the date and moves Done back to Ready in one save;
    /// Archived keeps its status. Ticking an open entry is <see cref="ToggleCompletedAsync"/>'s tick.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-a-task-row-in-a-plan-is-checked-off-like-any-task
    /// (local ADR 0097 §13).</remarks>
    public async Task TogglePlanEntryFinishedAsync(EntryRow row, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (!row.IsPreviewFinished)
        {
            await ToggleCompletedAsync(row, today);
            return;
        }

        var reopened = EntryTextParser.WithCompletedOn(row.RawText, null);
        if (row.PreviewStatus is EntryStatus.Done) reopened = EntryTextParser.WithStatus(reopened, EntryStatus.Ready);

        await RewriteMetadataAsync(row, reopened, forceWhenEqual: true);
    }

    /// <summary>Ticks the entry off on a day, or unticks it with null — the
    /// non-toggling form, for a caller that knows which it means. Written the way
    /// <see cref="ChangeMyDayAsync"/> is: the metadata line, then the save.</summary>
    public async Task ChangeCompletedAsync(EntryRow row, DateOnly? completedOn) =>
        await RewriteMetadataAsync(
            row,
            EntryTextParser.WithCompletedOn(row.RawText, completedOn),
            // Forced through when the text already says it but the store does not
            // yet — a tick typed into the editor and then confirmed is a save,
            // not a no-op. The same guard <see cref="ChangeStatusAsync"/> keeps.
            forceWhenEqual: row.CompletedOn != completedOn);

    /// <summary>Renames the entry — its first line, which is its title. A discrete
    /// change rather than a keystroke, so it saves immediately.</summary>
    public async Task RenameEntryAsync(EntryRow row, string title)
    {
        ArgumentNullException.ThrowIfNull(row);

        await RewriteMetadataAsync(row, EntryTextParser.WithTitle(row.RawText, title));
    }

    // ChangeNote was here: the entry's prose, scoped to the region in front of the
    // first chapter. It is gone because the pane's markdown block is a view of the
    // whole body rather than of that region — see ChangeBody below — which left this
    // method with no caller and no test. An orphan that still compiles reads as a
    // supported way in, so it went with its caller rather than after it.

    // No step writes here. A step is a `##` chapter, so it is renamed, added,
    // moved, deleted and finished (`!done` on its line, or `[x]` in its heading)
    // in the body's editor, through ChangeBody. A sub-item carries a title, a
    // status, notes and an order and nothing else, so there are no per-step type,
    // priority or tag edits either: TaskTextSync would discard them on the next save.

    public async Task ChangeAreaAsync(EntryRow row, string? area) =>
        await RewriteMetadataAsync(row, EntryTextParser.WithArea(row.RawText, area));

    /// <summary>Points the entry at a repository, or at none when handed nothing, as a
    /// <c>`repo:`</c> write (see <see cref="RepositoryFor"/>). Only the target the picker
    /// shows changes; any other target stays as the text wrote it.</summary>
    /// <remarks>Rule: .devbook/domain/work/features.task.md#multi-repo-targeting</remarks>
    public async Task ChangeRepositoryAsync(EntryRow row, string? repositoryAlias)
    {
        ArgumentNullException.ThrowIfNull(row);

        var chosen = string.IsNullOrWhiteSpace(repositoryAlias) ? null : repositoryAlias.Trim();

        // The repository the picker shows, which is the one a pick replaces: the first
        // one offered right now, so an archived repository hidden by show archived is
        // kept rather than silently swapped out (local ADR 0102 §2).
        var shown = ShownRepositoryFor(row) ?? RepositoryFor(row);

        var targets = new List<string>();
        var replaced = false;

        foreach (var target in row.PreviewRepoIds)
        {
            if (!replaced
                && shown is not null
                && _gitHub.ResolveRepository(target) is { } resolved
                && string.Equals(resolved.Alias, shown.Alias, StringComparison.Ordinal))
            {
                replaced = true;
                if (chosen is not null) targets.Add(chosen);
                continue;
            }

            targets.Add(target);
        }

        // Nothing to replace means the entry named no repository this workspace
        // knows, so the choice is an addition rather than an edit.
        if (!replaced && chosen is not null) targets.Add(chosen);

        await RewriteMetadataAsync(row, EntryTextParser.WithRepoIds(row.RawText, targets));
    }

    public async Task ChangeTagsAsync(EntryRow row, IEnumerable<string> tags) =>
        await RewriteMetadataAsync(row, EntryTextParser.WithTags(row.RawText, tags));

    public async Task ChangeTagsAsync(EntryRow row, string tags) =>
        await RewriteMetadataAsync(row, EntryTextParser.WithTags(row.RawText, tags));

    // The five scheduling and dependency fields, each written the same way every
    // other control on this pane writes: rewrite the metadata line, save the
    // text. Null clears, because absent means absent and an unset field carries
    // no token rather than an empty one.
    //
    // Deliberately no "today" anywhere below. Which day it is belongs to whatever
    // is reading a clock, and a state object that took DateTime.Now would be one
    // no test could pin down.

    public async Task ChangeDueAsync(EntryRow row, DateOnly? dueOn) =>
        await RewriteMetadataAsync(row, EntryTextParser.WithDue(row.RawText, dueOn));

    public async Task ChangeReminderAsync(EntryRow row, DateTime? remindAt) =>
        await RewriteMetadataAsync(row, EntryTextParser.WithReminder(row.RawText, remindAt));

    public async Task ChangeRepeatAsync(EntryRow row, Recurrence? recurrence) =>
        await RewriteMetadataAsync(row, EntryTextParser.WithRepeat(row.RawText, recurrence));

    /// <summary>Stamps the entry for a particular day, or clears the stamp.
    /// Taking an entry out of My Day is clearing the date rather than writing a
    /// different one: the entry is in My Day exactly while the stamp is the
    /// reader's current local date, so there is no "not today" to write.</summary>
    public async Task ChangeMyDayAsync(EntryRow row, DateOnly? inMyDayOn) =>
        await RewriteMetadataAsync(row, EntryTextParser.WithMyDay(row.RawText, inMyDayOn));

    /// <summary>Places the entry at a time within its My Day, or clears the agenda
    /// time with null. Written the way <see cref="ChangeMyDayAsync"/> is — the
    /// metadata line, then the save — and only meaningful beside a <c>myday:</c>
    /// date: <see cref="EntryTextParser.WithAgendaTime"/> writes nothing for an
    /// entry without one (<c>.devbook/domain/work/domain.task.md#agenda-time</c>).</summary>
    public async Task ChangeAgendaTimeAsync(EntryRow row, AgendaTime? agendaTime) =>
        await RewriteMetadataAsync(row, EntryTextParser.WithAgendaTime(row.RawText, agendaTime));

    /// <summary>Marks the entry blocked by hand as of <paramref name="today"/>, or unblocks it,
    /// writing the <c>blocked:</c> date. An entry already marked keeps the day it was
    /// marked. The status, the tick and the dependency chain are left as they were.</summary>
    /// <remarks>Rule: .devbook/domain/work/features.task.md#marking-a-task-blocked</remarks>
    public async Task ChangeBlockedAsync(EntryRow row, bool blocked, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(row);

        await RewriteMetadataAsync(row, BlockedText(row, blocked, today));
    }

    /// <summary>
    /// Records who the entry waits on and its follow-up date, or clears the
    /// waiting-for with null — which takes the <c>followup:</c> token with it and
    /// takes the task out of the Waiting slice. Written the way every other field here
    /// is: the metadata line, then the save.
    /// </summary>
    public async Task ChangeWaitingForAsync(EntryRow row, WaitingFor? waitingFor)
    {
        ArgumentNullException.ThrowIfNull(row);

        await RewriteMetadataAsync(row, EntryTextParser.WithWaitingFor(row.RawText, waitingFor));
    }

    public async Task ChangeDependsOnAsync(EntryRow row, IEnumerable<string>? dependsOn) =>
        await RewriteMetadataAsync(row, EntryTextParser.WithDependsOn(row.RawText, dependsOn));

    /// <summary>What a row waits on, as real ids wherever the text's <c>after:</c> values can be
    /// read as one (<see cref="DependencyResolution"/>); a value nothing can name comes
    /// through as written, and still blocks. Every dependency reader reads this rather
    /// than <see cref="EntryRow.PreviewDependsOn"/>, so a stored slug still names its entry.</summary>
    /// <remarks>Rule: .devbook/domain/work/features.task.md#readiness-and-chain-order</remarks>
    public IReadOnlyList<string> ResolvedDependsOn(EntryRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        return row.PreviewDependsOn.Count == 0
            ? row.PreviewDependsOn
            : ResolvedDependsOn(row, DependencyIndex());
    }

    private static IReadOnlyList<string> ResolvedDependsOn(EntryRow row, DependencyResolution.CandidateIndex index)
    {
        var dependsOn = row.PreviewDependsOn;
        if (dependsOn.Count == 0) return dependsOn;

        return DependencyResolution.ResolveAll(dependsOn, index, row.ImportPlanId, row.PreviewTags);
    }

    /// <summary>One value built over the rows, kept until anything it was built from may have
    /// moved: a row's text, id or plan (<see cref="EntryRow.EditStamp"/>), the list itself,
    /// <see cref="_rowsVersion"/>, or whatever else the reader names as its own input.</summary>
    /// <remarks>The stamps are read before the build and stored with it as one object, so a
    /// change on another thread mid-build forces a rebuild and no reader pairs one change's
    /// value with another's stamps.</remarks>
    internal sealed class RowsReading<T>
    {
        private sealed record Reading(List<EntryRow> Rows, int Count, int Version, int EditStamp, object? AlsoFrom, T Value);

        private volatile Reading? _last;

        public T Of(List<EntryRow> rows, int version, object? alsoFrom, Func<List<EntryRow>, T> build)
        {
            var count = rows.Count;
            var edits = EntryRow.EditStamp;

            var last = _last;
            if (last is not null
                && last.Version == version
                && last.EditStamp == edits
                && ReferenceEquals(last.Rows, rows)
                && last.Count == count
                && Equals(last.AlsoFrom, alsoFrom))
            {
                return last.Value;
            }

            var value = build(rows);
            _last = new Reading(rows, count, version, edits, alsoFrom, value);
            return value;
        }
    }

    /// <summary>Moved on by every <see cref="Changed"/>, every <see cref="ApplyFilter"/>
    /// and every reorder in place; a <see cref="RowsReading{T}"/> built under an earlier
    /// value is not read again.</summary>
    private int _rowsVersion;

    private void ForgetRowReadings() => Interlocked.Increment(ref _rowsVersion);

    /// <summary>Builds <paramref name="reading"/>'s value over the rows as they stand,
    /// or hands back the one it kept. <paramref name="alsoFrom"/> is what
    /// <paramref name="build"/> reads besides the rows, compared by value.</summary>
    internal T Read<T>(RowsReading<T> reading, Func<List<EntryRow>, T> build, object? alsoFrom = null) =>
        reading.Of(Rows, Volatile.Read(ref _rowsVersion), alsoFrom, build);

    private readonly RowsReading<Dictionary<string, EntryRow>> _rowsByTaskId = new();

    /// <summary>The row a list names by <paramref name="taskId"/> (<see cref="EntryRow.TaskId"/>),
    /// or null when no row goes by it. The first row wins a duplicate.</summary>
    internal EntryRow? RowByTaskId(string taskId) =>
        Read(_rowsByTaskId, static rows =>
        {
            var byId = new Dictionary<string, EntryRow>(rows.Count, StringComparer.Ordinal);
            foreach (var row in rows) byId.TryAdd(row.TaskId, row);
            return byId;
        }).GetValueOrDefault(taskId);

    private readonly RowsReading<DependencyResolution.CandidateIndex> _dependencyIndex = new();

    /// <summary>The resolver's index over the rows as they stand, built at most once per
    /// change rather than once per row asked (<see cref="RowsReading{T}"/>), so a render
    /// stays linear in the rows. A reorder in place counts: it moves which of two
    /// same-named steps is the first.</summary>
    private DependencyResolution.CandidateIndex DependencyIndex() =>
        Read(_dependencyIndex, static rows => new DependencyResolution.CandidateIndex(DependencyCandidates(rows)));

    /// <summary>Every persisted row as the resolver sees it.</summary>
    private static List<DependencyResolution.Candidate> DependencyCandidates(List<EntryRow> rows) =>
        [.. rows
            .Where(row => row.Id is not null)
            .Select(row => new DependencyResolution.Candidate(row.Id!.Value, row.PreviewImportItemId, row.ImportPlanId))];

    private readonly RowsReading<IReadOnlyList<TaskLookupCandidate>> _lookupCandidates = new();

    /// <summary>The rows as the Tasks lookup matches over them, for the screens that ask which
    /// task a session or a pull request belongs to (local ADR 0102). The same list instance
    /// until something it was read from may have moved (<see cref="RowsReading{T}"/>);
    /// every <see cref="Changed"/> counts, since links, source or status change in place.</summary>
    IReadOnlyList<TaskLookupCandidate> ITaskLookupCandidates.Candidates =>
        Read(_lookupCandidates, static rows => TaskLookupCandidates.Of(rows));

    /// <summary>Attaches a place, or detaches what was attached. A path and never a
    /// copy, and one place and never a list — both decisions live on
    /// <see cref="Attachment"/>, which also turns a blank path into "nothing
    /// attached" so this method does not have to.</summary>
    public async Task ChangeAttachmentAsync(EntryRow row, string? path) =>
        await RewriteMetadataAsync(row, EntryTextParser.WithAttachment(row.RawText, Attachment.From(path)));

    /// <summary>The whole body — prose and the steps' <c>##</c> chapters together — per
    /// keystroke, debounced. Raises no <see cref="Changed"/>, as
    /// <see cref="OnRawTextInput"/> raises none; the save after the pause does.</summary>
    /// <remarks>Rule: .devbook/design/interaction-guidelines.md#auto-save-no-save-buttons</remarks>
    public void ChangeBody(EntryRow row, string body)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (row.IsReadOnly) return;

        var rewritten = EntryTextParser.WithBody(row.RawText, body);
        if (string.Equals(rewritten, row.RawText, StringComparison.Ordinal)) return;

        row.RawText = rewritten;
        ScheduleDebouncedSave(row);
    }

    /// <remarks>The choke point every field on this pane goes through. The result is for the
    /// bulk methods, which count; a skipped rewrite (read-only, or unchanged text) answers
    /// success, and the bulk methods tell the two apart before they call.</remarks>
    private async Task<Result> RewriteMetadataAsync(
        EntryRow row,
        string rewritten,
        bool forceWhenEqual = false,
        DateTimeOffset? expectedUpdatedAt = null)
    {
        if (row.IsReadOnly) return Result.Success();
        if (string.Equals(rewritten, row.RawText, StringComparison.Ordinal) && !forceWhenEqual) return Result.Success();

        CancelDebounce(row);
        row.RawText = rewritten;

        var saved = await SaveRowAsync(row, isFlush: true, expectedUpdatedAt);

        ApplyFilter();
        Changed?.Invoke();

        return saved;
    }

    // --- One field, across the picked rows ---------------------------------
    //
    // Every one of these is the matching single-row method run down a list, and
    // that shape is the whole point rather than a shortcut. There is no field
    // setter anywhere behind this pane: a change rewrites the entry's metadata
    // line and saves the text (ADR 0096 — the module owns the entry text
    // language), and TaskEntryFields.ApplyToExisting reads an absent token as
    // "clear that field". So each row is rewritten from *its own* RawText. One
    // metadata line built once and applied to twenty rows would silently wipe
    // every other field on nineteen of them, which is the single most expensive
    // mistake available here.
    //
    // N saves, deliberately. There is no batch write and no new module command:
    // the store is local SQLite for one person, and a bulk path of its own would
    // be a second way to write an entry — a second place for the parse, the
    // recurrence spawn and the rank to be got right.

    /// <summary>Points every picked entry at one repository, replacing whatever each of them
    /// targeted before — unlike <see cref="ChangeRepositoryAsync"/>, which edits the one
    /// target it shows. Does nothing for a null or empty alias: the bar only sets a repository.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-a-bulk-change-sets-only-its-field</remarks>
    public Task<BulkEditOutcome> BulkChangeRepositoryAsync(string? repositoryAlias)
    {
        if (string.IsNullOrWhiteSpace(repositoryAlias)) return Task.FromResult(BulkEditOutcome.Nothing);

        var chosen = repositoryAlias.Trim();

        return ApplyToSelectionAsync(row => EntryTextParser.WithRepoIds(row.RawText, [chosen]));
    }

    /// <summary>Moves every picked entry to one status. Cascades to each row's own
    /// steps exactly as the single-row control does, and forces the write on a row
    /// whose text already says the status but whose last save did not — the same
    /// term <see cref="ChangeStatusAsync"/> passes, for the same reason.</summary>
    public Task<BulkEditOutcome> BulkChangeStatusAsync(EntryStatus status) =>
        ApplyToSelectionAsync(
            row => EntryTextParser.WithStatus(row.RawText, status, cascadeSubItems: true),
            forceWhenEqual: row => row.Status != status);

    public Task<BulkEditOutcome> BulkChangePriorityAsync(Priority priority) =>
        ApplyToSelectionAsync(row => EntryTextParser.WithPriority(row.RawText, priority));

    public Task<BulkEditOutcome> BulkChangeTypeAsync(EntryType type) =>
        ApplyToSelectionAsync(row => EntryTextParser.WithType(row.RawText, type));

    /// <summary>Stamps every picked entry for a day, or clears the stamp. Which
    /// day it is stays the caller's to know, the same as it is for one row.</summary>
    public Task<BulkEditOutcome> BulkChangeMyDayAsync(DateOnly? inMyDayOn) =>
        ApplyToSelectionAsync(row => EntryTextParser.WithMyDay(row.RawText, inMyDayOn));

    /// <summary>Marks every picked entry blocked, or unblocks every one of them.
    /// The single-row rule holds per row: an entry already marked keeps the day it
    /// was marked, so it counts as unchanged rather than being re-dated.</summary>
    public Task<BulkEditOutcome> BulkChangeBlockedAsync(bool blocked, DateOnly today) =>
        ApplyToSelectionAsync(row => BlockedText(row, blocked, today));

    /// <summary>The row's text with the hand-set block written as asked. One
    /// place, so the single-row and bulk paths cannot disagree about whether a
    /// second "mark as blocked" re-dates the first.</summary>
    private static string BlockedText(EntryRow row, bool blocked, DateOnly today) =>
        blocked
            ? row.IsPreviewBlocked ? row.RawText : EntryTextParser.WithBlocked(row.RawText, today)
            : EntryTextParser.WithBlocked(row.RawText, null);

    public Task<BulkEditOutcome> BulkChangeDueAsync(DateOnly? dueOn) =>
        ApplyToSelectionAsync(row => EntryTextParser.WithDue(row.RawText, dueOn));

    public Task<BulkEditOutcome> BulkChangeReminderAsync(DateTime? remindAt) =>
        ApplyToSelectionAsync(row => EntryTextParser.WithReminder(row.RawText, remindAt));

    /// <summary>Adds tags to every picked entry, leaving each row's own where they were: the
    /// union with <see cref="EntryRow.PreviewEditableTags"/>, handed per row to the parser's
    /// <c>WithTags</c>, so the UI composes no token and no person tag is dropped.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-bulk-tags-add-or-withdraw-without-replacing</remarks>
    public Task<BulkEditOutcome> BulkAddTagsAsync(IEnumerable<string> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);

        var added = tags
            .Where(tag => !string.IsNullOrWhiteSpace(tag))
            .Select(tag => tag.Trim())
            .ToList();

        if (added.Count == 0) return Task.FromResult(BulkEditOutcome.Nothing);

        return ApplyToSelectionAsync(row => EntryTextParser.WithTags(
            row.RawText,
            row.PreviewEditableTags
                .Concat(added)
                .Distinct(StringComparer.OrdinalIgnoreCase)));
    }

    /// <summary>Takes one named tag off every picked entry — a person off the
    /// title, anything else off the metadata line. A row that never had it is
    /// unchanged rather than rewritten, which is what keeps the count honest when
    /// a tag is only on half the selection.</summary>
    public Task<BulkEditOutcome> BulkRemoveTagAsync(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return Task.FromResult(BulkEditOutcome.Nothing);

        var removed = tag.Trim();

        return ApplyToSelectionAsync(row => EntryTextParser.WithTags(
            row.RawText,
            row.PreviewEditableTags.Where(existing =>
                !string.Equals(existing, removed, StringComparison.OrdinalIgnoreCase))));
    }

    /// <summary>Deletes every picked entry, each through <see cref="DeleteOneAsync"/>, then
    /// renumbers and refilters once, which empties the selection. Answers as
    /// <see cref="ApplyToSelectionAsync"/> does: <c>Updated</c> is the count deleted,
    /// <c>Unchanged</c> the read-only rows skipped, and a refusal is counted, not thrown.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-a-task-that-fails-to-save-does-not-stop-the-batch</remarks>
    public async Task<BulkEditOutcome> BulkDeleteAsync()
    {
        // Snapshotted for the same reason ApplyToSelectionAsync snapshots: the
        // rows leave the list as they go, and the live selection with them.
        var rows = SelectedRows;

        if (rows.Count == 0) return BulkEditOutcome.Nothing;

        // One gesture, one undo: Ctrl+Z puts every row of the batch back.
        using var undoStep = _history.Group($"deleting {rows.Count} tasks");

        var deleted = 0;
        var skipped = 0;
        var failures = new List<BulkEditFailure>();

        foreach (var row in rows)
        {
            if (row.IsReadOnly)
            {
                skipped++;
                continue;
            }

            var removed = await DeleteOneAsync(row);

            if (removed is Failure { Error: var failed }) failures.Add(new BulkEditFailure(row.TaskId, row.PreviewTitle, failed));
            else deleted++;
        }

        await NormalizeOrderAsync();

        // A later row's delete that landed set Saved over the refusal before it;
        // a row on screen was not deleted, so the band ends where the toast does.
        if (failures.Count > 0) SetSaveState(AppSaveState.Error);

        ApplyFilter();
        Changed?.Invoke();

        return new BulkEditOutcome(deleted, skipped, failures);
    }

    /// <summary>One field's rewrite, run down the picked rows. <paramref name="rewrite"/> returns
    /// a row's text with the field changed; a row whose text comes back identical is
    /// counted as unchanged and not saved. A refusal on one row does not stop the rest and
    /// does not throw: the outcome counts written, skipped and refused.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-a-task-that-fails-to-save-does-not-stop-the-batch</remarks>
    private async Task<BulkEditOutcome> ApplyToSelectionAsync(
        Func<EntryRow, string> rewrite,
        Func<EntryRow, bool>? forceWhenEqual = null)
    {
        // Snapshotted before the first write. Each save calls ApplyFilter, which
        // may take a row out of view and so out of the selection, and a foreach
        // over the live set would throw part-way through the batch.
        var rows = SelectedRows;

        if (rows.Count == 0) return BulkEditOutcome.Nothing;

        using var undoStep = _history.Group($"editing {rows.Count} tasks");

        var updated = 0;
        var unchanged = 0;
        var failures = new List<BulkEditFailure>();

        foreach (var row in rows)
        {
            if (row.IsReadOnly)
            {
                unchanged++;
                continue;
            }

            // Pinned to the version the row was read at, as an agent's write is: a
            // row another device saved since the list read it is refused and
            // reloaded, never written over with text built on the older read.
            var (changedElsewhere, version) = await ReadVersionAsReadAsync(row);

            if (changedElsewhere)
            {
                await ReloadAfterStaleWriteAsync(row);
                failures.Add(new BulkEditFailure(row.TaskId, row.PreviewTitle, StaleTaskWrites.StaleWrite));
                continue;
            }

            var rewritten = rewrite(row);
            var force = forceWhenEqual?.Invoke(row) ?? false;

            if (!force && string.Equals(rewritten, row.RawText, StringComparison.Ordinal))
            {
                unchanged++;
                continue;
            }

            var saved = await RewriteMetadataAsync(row, rewritten, force, version);

            if (saved is Failure { Error: var failed }) failures.Add(new BulkEditFailure(row.TaskId, row.PreviewTitle, failed));
            else updated++;
        }

        Changed?.Invoke();

        return new BulkEditOutcome(updated, unchanged, failures);
    }

    /// <summary>Whether the store still holds the entry as this list read it, and the version
    /// it holds, so the save that follows can be pinned to it. Not changed and no version
    /// for a row with nothing stored, a store without versions, or one that cannot be read.</summary>
    /// <remarks>The version is read before the entry, so a write between the two reads shows
    /// as changed text and one after them as a version the pinned save refuses.</remarks>
    private async Task<(bool ChangedElsewhere, DateTimeOffset? Version)> ReadVersionAsReadAsync(EntryRow row)
    {
        if (row.Id is not { } id || !_entries.TryGetValue(id, out var loaded)) return (false, null);

        try
        {
            var version = await _tasks.Version.Handle(new GetTaskVersion.Query(id));
            if (version is null) return (false, null);

            var stored = await _tasks.Get.Handle(new GetTask.Query(id));
            if (stored is null) return (false, null);

            var changed = !string.Equals(
                EntryTextParser.ToRawText(loaded),
                EntryTextParser.ToRawText(stored),
                StringComparison.Ordinal);

            return (changed, version);
        }
        catch (Exception)
        {
            return (false, null);
        }
    }

    /// <summary>Writes every save still waiting on its debounce, then disposes whether or not
    /// the flush did: the end a window's scope gives its state (local ADR 0098 §7).
    /// <see cref="Dispose"/> alone is the synchronous end and writes nothing.</summary>
    /// <remarks>A quit does not count on this: MAUI ends the scopes without waiting, so the
    /// head has <see cref="PendingEdits"/> write first.</remarks>
    public async ValueTask DisposeAsync()
    {
        // Once: the state is registered under more than one service type, and a
        // second call arriving during the flush would write the same rows again.
        if (_disposed || Interlocked.Exchange(ref _disposeStarted, 1) == 1) return;

        try
        {
            await FlushPendingSavesAsync();
        }
        finally
        {
            Dispose();
        }
    }

    /// <summary>Hands back everything that outlives the gesture that started it: the
    /// store subscription, every armed debounce, and the timed callbacks already in flight.</summary>
    /// <remarks>Cancel, then dispose: disposing an <see cref="ITimer"/> does not stop a callback
    /// already begun, and the save flash has no timer at all, so both read the token.</remarks>
    public void Dispose()
    {
        // A host may register this state with a container and dispose it by hand,
        // and which of the two gets there first is not something either can see.
        if (_disposed) return;
        _disposed = true;

        _store.RootChanged -= OnRootChanged;
        if (_taskWrites is not null) _taskWrites.Changed -= OnTaskWritten;
        if (_showArchived is not null) _showArchived.Changed -= OnShowArchivedChanged;
        _myDayPreferences.Changed -= OnMyDayPreferencesChanged;
        _roadmapTags.Changed -= OnRoadmapPlanChanged;
        if (_pullRequestStates is not null) _pullRequestStates.Changed -= OnPullRequestsChanged;

        _lifetime.Cancel();

        lock (_pullRequestRecheckLock)
        {
            _pullRequestRecheck?.Dispose();
            _pullRequestRecheck = null;
        }

        lock (_debounceTimers)
        {
            foreach (var (_, timer) in _debounceTimers.Values)
            {
                timer.Dispose();
            }

            _debounceTimers.Clear();
        }

        // Cancelling the lifetime above already ended the wait, since the settle's
        // token is linked to it; this only gives back the source it was waiting on.
        _saveStateSettle?.Dispose();
        _saveStateSettle = null;

        _pendingEdits?.Dispose();
        _lifetime.Dispose();
    }

    // --- Picking up somebody else's writes --------------------------------

    /// <summary>Starts over from the store because something else wrote to it: the Inbox, a
    /// sync pull, or anything on this machine that raised <see cref="WrittenElsewhere"/>.
    /// Called by the shell, the one place that sees both the pane and the writer.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-a-synced-change-waits-for-the-editing-to-end.
    /// Owed, not dropped, while the raw hatch is open (<see cref="EditingRow"/>) or a
    /// debounced save is pending (<see cref="ChangeBody"/>); it runs once that ends. Owed too
    /// while the window does not follow the list (<see cref="FollowsTaskList"/>).</remarks>
    public async Task ReloadFromStoreAsync()
    {
        if (_untilDisposed.IsCancellationRequested) return;

        // A sync pull's writes are not heard through OnTaskWritten; this is the
        // first the list knows of them.
        _storeMayBeAhead = true;

        if (EditingRow is not null || SaveIsPending || !FollowsTaskList)
        {
            _reloadDeferred = true;
            return;
        }

        _reloadDeferred = false;

        await ReloadRowsAsync();

        // Asked again on the way out. A reload is a trip to the store, and a
        // workspace can be closed while it is in flight — raising Changed then
        // would render rows nobody asked for into a circuit that is gone.
        if (_untilDisposed.IsCancellationRequested) return;

        Changed?.Invoke();

        // A reload is how an agent's link_session reaches the list, so a session just
        // linked is read here rather than waiting for the next launch.
        _ = ReadSessionStatesAsync();
    }

    /// <summary>A task was written on this machine. Passed on as
    /// <see cref="WrittenElsewhere"/> unless the write was this list's own.</summary>
    /// <remarks>Never answered here: the signal arrives on the writer's thread, and a reload
    /// replaces the rows the renderer reads, so it belongs on the shell's dispatcher.</remarks>
    private void OnTaskWritten()
    {
        if (_writingHere.Value || _untilDisposed.IsCancellationRequested) return;

        // Here rather than when the shell's reload arrives: a keystroke's save
        // can fire between the two, and it has to know.
        _storeMayBeAhead = true;

        WrittenElsewhere?.Invoke();
    }

    /// <summary>Whether a reload is owed and waiting for the caret to go. The
    /// only way a test can tell "deferred" from "dropped".</summary>
    internal bool ReloadIsDeferred => _reloadDeferred;

    /// <summary>Runs the reload <see cref="ReloadFromStoreAsync"/> put off, if
    /// there is one. Called wherever a caret goes away or a save lands; a call
    /// that finds nothing owed costs a field read.</summary>
    private Task DrainDeferredReloadAsync() =>
        _reloadDeferred ? ReloadFromStoreAsync() : Task.CompletedTask;

    // --- GitHub -----------------------------------------------------------

    /// <summary>True once at least one repository is configured. Until then the
    /// list shows nothing about GitHub at all.</summary>
    public bool GitHubConfigured => _gitHub.IsConfigured;

    /// <summary>The first repository this row's <c>`repo:`</c> tokens name that the workspace
    /// knows, or null when none resolves. Never the entry's <c>`@area`</c>.</summary>
    /// <remarks>Rule: .devbook/domain/work/features.task.md#multi-repo-targeting;
    /// term: .devbook/domain/work/domain.md#area.</remarks>
    public GitHubRepositoryRef? RepositoryFor(EntryRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        return row.PreviewRepoIds
            .Select(_gitHub.ResolveRepository)
            .FirstOrDefault(repository => repository is not null);
    }

    // --- Devbook references ------------------------------------------------
    //
    // An entry's references are its own field, written as a whole list through the
    // module's use case and never through the text. What each one points at is
    // asked of the Devbook port, and only for the entry that is open: the list row
    // needs a count, which is the stored list's length and costs no read.

    /// <summary>The one answer held for the open entry, keyed by what it was
    /// asked about, so a render that asks again is a lookup.</summary>
    private DevbookResolution? _devbookResolution;

    /// <summary>The question in flight, so the renders while it is answered do not
    /// ask it again.</summary>
    private string? _devbookResolving;

    /// <summary>What each repository's devbook offers a picker, by alias; the empty
    /// string for no repository. Guarded by itself: an empty answer's retry is
    /// armed from a timer, off the render thread that reads it.</summary>
    private readonly Dictionary<string, DevbookTargetList> _devbookTargets = new(StringComparer.Ordinal);

    private readonly HashSet<string> _devbookTargetsLoading = new(StringComparer.Ordinal);

    /// <summary>Moved on by <see cref="ForgetDevbookTargets"/>, so an answer or a
    /// retry that set out before the picker was reopened lands nowhere.</summary>
    private int _devbookTargetsGeneration;

    /// <summary>How long an empty answer stands before it is asked again, and how
    /// many times. A devbook whose database is still being built answers empty and
    /// then, a few seconds later, in full; one with no devbook at all answers empty
    /// every time, and stops being asked after this many.</summary>
    private static readonly TimeSpan DevbookTargetsRetryDelay = TimeSpan.FromSeconds(2);

    private const int DevbookTargetsMaxRetries = 15;

    private sealed record DevbookResolution(string Key, IReadOnlyList<ResolvedDevbookReference> References);

    /// <summary>One repository's answer, how many empty answers in a row it is, and
    /// whether the wait before asking again is over.</summary>
    private sealed record DevbookTargetList(IReadOnlyList<DevbookReferenceTarget> Targets, int EmptyAnswers, bool RetryDue);

    /// <summary>
    /// The repository whose devbook an entry's references are read against: the
    /// first <c>repo:</c> it names that resolves, else the repository the list is
    /// anchored to, else none. The entry's own repository first, because a
    /// reference is a path inside one repository and the entry says which; the
    /// anchor only stands in for an entry filed nowhere, where it is the devbook
    /// the reader is working beside.
    /// </summary>
    public string? DevbookRepositoryAliasFor(EntryRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (RepositoryFor(row) is { } repository) return repository.Alias;

        return AnchorRepositoryAlias.Length > 0 ? AnchorRepositoryAlias : null;
    }

    /// <summary>What each of the entry's references points at now, in the stored order. Asked
    /// of the Devbook once per repository and reference list, and held until either moves;
    /// until the answer lands the references are drawn as unverified, under their own text.</summary>
    public IReadOnlyList<ResolvedDevbookReference> DevbookReferencesFor(EntryRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        var references = row.DevbookReferences;
        if (references.Count == 0) return [];

        var alias = DevbookRepositoryAliasFor(row);
        var key = $"{alias}\n{string.Join('\n', references)}";

        if (_devbookResolution is { } held && string.Equals(held.Key, key, StringComparison.Ordinal)) return held.References;

        if (!string.Equals(_devbookResolving, key, StringComparison.Ordinal))
        {
            _devbookResolving = key;
            _ = ResolveDevbookReferencesAsync(key, alias, references);
        }

        return [.. references.Select(UnavailableDevbookReferenceResolver.Unverified)];
    }

    private async Task ResolveDevbookReferencesAsync(string key, string? alias, IReadOnlyList<string> references)
    {
        IReadOnlyList<ResolvedDevbookReference> resolved;
        try
        {
            resolved = await _devbookReferences.ResolveAsync(alias, references, _untilDisposed);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception)
        {
            // The port promises an answer per reference rather than an exception,
            // so this is a devbook that could not be read at all. The chips still
            // draw — as unverified, which is the truth: nobody could look.
            resolved = [.. references.Select(UnavailableDevbookReferenceResolver.Unverified)];
        }

        if (_disposed || !string.Equals(_devbookResolving, key, StringComparison.Ordinal)) return;

        _devbookResolution = new DevbookResolution(key, resolved);
        _devbookResolving = null;
        Changed?.Invoke();
    }

    /// <summary>Every page and chapter the entry's repository offers a picker, in reading
    /// order, read once per repository and held until <see cref="ForgetDevbookTargets"/>.
    /// Empty while the read is in flight and for a repository with no devbook to list.</summary>
    /// <remarks>An empty answer arms a retry, raising <see cref="Changed"/> up to
    /// <see cref="DevbookTargetsMaxRetries"/> times, since a devbook database still being
    /// built answers empty first. The alias is read on every call.</remarks>
    public IReadOnlyList<DevbookReferenceTarget> DevbookTargetsFor(EntryRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        var alias = DevbookRepositoryAliasFor(row) ?? string.Empty;
        int generation;

        lock (_devbookTargets)
        {
            if (_devbookTargets.TryGetValue(alias, out var held) && !held.RetryDue) return held.Targets;
            if (!_devbookTargetsLoading.Add(alias)) return held?.Targets ?? [];
            generation = _devbookTargetsGeneration;
        }

        _ = LoadDevbookTargetsAsync(alias, generation);

        // A port that answers without waiting has answered by now, and this render
        // can draw it rather than leave it to the next one.
        lock (_devbookTargets)
        {
            return _devbookTargets.TryGetValue(alias, out var answered) ? answered.Targets : [];
        }
    }

    /// <summary>Drops what the pickers were offered, so the next one opened reads
    /// the devbook as it is now.</summary>
    public void ForgetDevbookTargets()
    {
        lock (_devbookTargets)
        {
            _devbookTargetsGeneration++;
            _devbookTargets.Clear();
            _devbookTargetsLoading.Clear();
        }
    }

    private async Task LoadDevbookTargetsAsync(string alias, int generation)
    {
        IReadOnlyList<DevbookReferenceTarget> targets;
        try
        {
            targets = await _devbookReferences.ListTargetsAsync(alias.Length == 0 ? null : alias, _untilDisposed);
        }
        catch (OperationCanceledException)
        {
            lock (_devbookTargets)
            {
                if (generation == _devbookTargetsGeneration) _devbookTargetsLoading.Remove(alias);
            }

            return;
        }
        catch (Exception)
        {
            // Nothing to offer is still a working picker: a path typed into it is
            // accepted, and the write is where a bad one is refused. Held as empty,
            // so it is asked again like any other empty answer.
            targets = [];
        }

        bool changed;
        bool retry;

        lock (_devbookTargets)
        {
            if (_disposed || generation != _devbookTargetsGeneration) return;

            _devbookTargetsLoading.Remove(alias);

            _devbookTargets.TryGetValue(alias, out var previous);
            var emptyAnswers = targets.Count == 0 ? (previous?.EmptyAnswers ?? 0) + 1 : 0;
            _devbookTargets[alias] = new DevbookTargetList(targets, emptyAnswers, RetryDue: false);

            changed = previous is null || !previous.Targets.SequenceEqual(targets);

            // No repository has no devbook to wait for: the port answers empty for
            // one by definition, and asking again would only ever hear that.
            retry = targets.Count == 0 && alias.Length > 0 && emptyAnswers <= DevbookTargetsMaxRetries;
        }

        if (changed) Changed?.Invoke();
        if (retry) _ = RetryDevbookTargetsAsync(alias, generation);
    }

    /// <summary>Waits out <see cref="DevbookTargetsRetryDelay"/>, then marks the
    /// repository's empty answer as due and says so. The read itself is left to the
    /// next render that wants the list, so a picker closed in the meantime asks
    /// nothing.</summary>
    private async Task RetryDevbookTargetsAsync(string alias, int generation)
    {
        try
        {
            await Task.Delay(DevbookTargetsRetryDelay, _timeProvider, _untilDisposed);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        lock (_devbookTargets)
        {
            if (_disposed || generation != _devbookTargetsGeneration) return;
            if (!_devbookTargets.TryGetValue(alias, out var held) || held.Targets.Count > 0) return;

            _devbookTargets[alias] = held with { RetryDue = true };
        }

        Changed?.Invoke();
    }

    /// <summary>Points the entry at one more page or chapter, after the ones it
    /// already names. A reference it already holds, in any spelling, changes nothing.</summary>
    public Task AddDevbookReferenceAsync(EntryRow row, string reference)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(reference);

        var normalized = NormalizeDevbookReference(row, reference);

        return WriteDevbookReferencesAsync(
            row,
            current => current.Any(held => string.Equals(DevbookPaths.ConventionalPath(held), DevbookPaths.ConventionalPath(normalized), StringComparison.Ordinal))
                ? null
                : [.. current, normalized]);
    }

    /// <summary>Drops one reference and keeps the rest in their order.</summary>
    public Task RemoveDevbookReferenceAsync(EntryRow row, string reference)
    {
        ArgumentNullException.ThrowIfNull(row);

        return WriteDevbookReferencesAsync(
            row,
            current => current.Contains(reference, StringComparer.Ordinal)
                ? [.. current.Where(existing => !string.Equals(existing, reference, StringComparison.Ordinal))]
                : null);
    }

    /// <summary>Replaces the entry's references with <paramref name="references"/>, through
    /// the module, and shows what it kept. Saved at once rather than debounced; a refusal
    /// (a value that names no page) is said on the entry until the next write lands and on
    /// a toast, and the band reads Error. Does nothing for a row the store has not seen.</summary>
    public Task SetDevbookReferencesAsync(EntryRow row, IEnumerable<string> references)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(references);

        IReadOnlyList<string> whole = [.. references.Select(reference => NormalizeDevbookReference(row, reference))];
        return WriteDevbookReferencesAsync(row, _ => whole);
    }

    /// <summary>One write of the entry's own fields at a time — its Devbook references
    /// and its planned hours. See <see cref="WriteDevbookReferencesAsync"/>.</summary>
    private readonly SemaphoreSlim _devbookWrites = new(1, 1);

    /// <summary>Writes the list <paramref name="change"/> makes of the entry's references as
    /// they stand once every earlier write has landed, or nothing when it answers null.</summary>
    /// <remarks>One at a time, each from the list the store last answered, not from
    /// <paramref name="row"/>: a pick made while another saves must not put back a list
    /// without it, and a reload builds a new row for the same entry.</remarks>
    private async Task WriteDevbookReferencesAsync(EntryRow row, Func<IReadOnlyList<string>, IReadOnlyList<string>?> change)
    {
        if (row.IsReadOnly || row.Id is not { } id) return;

        try
        {
            await _devbookWrites.WaitAsync(_untilDisposed);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            var current = _entries.TryGetValue(id, out var known) ? known.DevbookReferences : row.DevbookReferences;
            if (change(current) is not { } next) return;

            await SaveDevbookReferencesAsync(row, id, next);
        }
        finally
        {
            _devbookWrites.Release();
        }
    }

    private async Task SaveDevbookReferencesAsync(EntryRow row, Guid id, IReadOnlyList<string> references)
    {
        SetSaveState(AppSaveState.Saving);

        Result<TaskView> saved;
        try
        {
            saved = EntryOf(await WritingHereAsync("setting Devbook references", () => _tasks.SetDevbookReferences.Handle(new SetDevbookReferences.Command(id, references), _untilDisposed)), answered => answered.Entry);
        }
        catch (OperationCanceledException) when (_untilDisposed.IsCancellationRequested)
        {
            return;
        }
        catch (Exception)
        {
            RefuseDevbookReferences(row, "Couldn't save the Devbook references.");
            return;
        }

        await (saved switch
        {
            Ok<TaskView>(var entry) => Saved(entry),
            Failure { Error: var error } => Refused(error),
        });

        Task Saved(TaskView entry)
        {
            _entries[entry.Id] = entry;

            // The row the write was made on, and the one a reload since may have put
            // in its place.
            foreach (var shown in Rows.Where(candidate => candidate.Id == id).Append(row).Distinct())
            {
                shown.DevbookReferences = entry.DevbookReferences;
                shown.DevbookReferenceError = null;
            }

            SetSaveState(AppSaveState.Saved);
            FlashSaved(row);
            Changed?.Invoke();
            return Task.CompletedTask;
        }

        Task Refused(Error error)
        {
            RefuseDevbookReferences(row, error.Message);
            return Task.CompletedTask;
        }
    }

    /// <summary>A reference typed without its devbook root, in the form this repository's
    /// own pages are listed in (<c>.devbook/</c>, or a root-level <c>.domain/</c> on the
    /// legacy layout); anything else, or anything with no listed page, exactly as typed.</summary>
    /// <remarks>Here, not in <c>TaskDevbookReference</c>: only the picker's offered pages show
    /// which layout a repository is on.</remarks>
    public string NormalizeDevbookReference(EntryRow row, string reference)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(reference);

        // A Brain address (#brain:…, local ADR 0092 §13) names no repository page; it is
        // compared in its one spelling, the one the task stores.
        if (Backlog.SharedKernel.BrainNoteAddress.TryParse(reference, out var brain)) return brain.Value;
        if (reference.Length == 0 || reference[0] is '.' or '/' or '#') return reference;

        var hash = reference.IndexOf('#');
        var path = hash < 0 ? reference : reference[..hash];
        var anchor = hash < 0 ? string.Empty : reference[hash..];

        var typed = DevbookPaths.ConventionalPath(DevbookRoot + path);
        var page = CachedDevbookTargets(DevbookRepositoryAliasFor(row) ?? string.Empty)
            .FirstOrDefault(target => target.Level == 0
                && (string.Equals(DevbookPaths.ConventionalPath(target.Reference), typed, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(target.Reference, "." + path, StringComparison.OrdinalIgnoreCase)));

        return page is null ? reference : page.Reference + anchor;
    }

    private const string DevbookRoot = ".devbook/";

    /// <summary>What the picker was last offered for a repository, without asking
    /// the devbook again.</summary>
    private IReadOnlyList<DevbookReferenceTarget> CachedDevbookTargets(string alias)
    {
        lock (_devbookTargets)
        {
            return _devbookTargets.TryGetValue(alias, out var held) ? held.Targets : [];
        }
    }

    // --- Planned hours -------------------------------------------------------

    /// <summary>The test id of the toast a refused planned-hours write raises.</summary>
    private const string PlannedHoursRefusedTestId = "entry-planned-hours-refused";

    /// <summary>Sets aside <paramref name="hours"/> for the entry on <paramref name="on"/> — a new
    /// block, or a new figure for the day's block — or, for null, takes the day's block
    /// away; the other days' blocks stand. Saved at once; a refusal is said on the entry
    /// and on a toast, and the band reads Error. Does nothing for an unsaved or read-only row.</summary>
    /// <returns>The module's refusal, for the form to put on its field (local ADR 0079);
    /// success for anything that wrote nothing.</returns>
    /// <remarks>Term: .devbook/domain/work/domain.md#planned-hours</remarks>
    public async Task<Result> SetPlannedHoursAsync(EntryRow row, DateOnly on, decimal? hours)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.IsReadOnly || row.Id is not { } id) return Result.Success();

        try
        {
            // The same gate as the Devbook references: both are written by loading and
            // saving the whole entry, so two in flight would each save the other's
            // field as it was before.
            await _devbookWrites.WaitAsync(_untilDisposed);
        }
        catch (OperationCanceledException)
        {
            return Result.Success();
        }

        try
        {
            var current = _entries.TryGetValue(id, out var known) ? known.PlannedHours : row.PlannedHours;
            if (PlannedHoursMerge.WithDay(current, on, hours) is not { } next) return Result.Success();

            return await SavePlannedHoursAsync(row, id, next);
        }
        finally
        {
            _devbookWrites.Release();
        }
    }

    private async Task<Result> SavePlannedHoursAsync(EntryRow row, Guid id, IReadOnlyList<PlannedHoursDto> blocks)
    {
        SetSaveState(AppSaveState.Saving);

        Result<TaskView> saved;
        try
        {
            saved = EntryOf(await WritingHereAsync("planning hours", () => _tasks.SetPlannedHours.Handle(new SetPlannedHours.Command(id, blocks), _untilDisposed)), answered => answered.Entry);
        }
        catch (OperationCanceledException) when (_untilDisposed.IsCancellationRequested)
        {
            return Result.Success();
        }
        catch (Exception)
        {
            // The same sentence on the field as on the row: an exception's own text is not
            // something to put in front of a person.
            const string Message = "Couldn't save the planned hours.";
            RefusePlannedHours(row, Message);
            return Result.Failure(Error.Unexpected("entry.save_failed", Message));
        }

        return saved switch
        {
            Ok<TaskView>(var entry) => Saved(entry),
            Failure { Error: var error } => Refused(error),
        };

        Result Saved(TaskView entry)
        {
            _entries[entry.Id] = entry;

            foreach (var shown in Rows.Where(candidate => candidate.Id == id).Append(row).Distinct())
            {
                shown.PlannedHours = entry.PlannedHours;
                shown.PlannedHoursError = null;
            }

            SetSaveState(AppSaveState.Saved);
            FlashSaved(row);
            Changed?.Invoke();
            return Result.Success();
        }

        Result Refused(Error error)
        {
            RefusePlannedHours(row, error.Message);
            return error;
        }
    }

    private void RefusePlannedHours(EntryRow row, string message)
    {
        row.PlannedHoursError = message;
        SetSaveState(AppSaveState.Error);
        AnnounceRowFailure(row, message, PlannedHoursRefusedTestId);
        Changed?.Invoke();
    }

    private void RefuseDevbookReferences(EntryRow row, string message)
    {
        row.DevbookReferenceError = message;
        SetSaveState(AppSaveState.Error);
        AnnounceRowFailure(row, message, DevbookRefusedTestId);
        Changed?.Invoke();
    }

    /// <summary>True when the rows currently on screen include anything linked
    /// to GitHub — an issue, or a pull request its work recorded — which is what
    /// makes a whole-list sync worth offering.</summary>
    public bool HasLinkedRows => Rows.Any(r => r.IssueLink is not null || r.PullRequestLinks.Count > 0);

    /// <summary>Links an AI session or a pull request to an entry, by hand, through the use
    /// case the Backlog server's <c>link_session</c> and <c>link_change</c> write through,
    /// so both are one kind of record. A link the entry already holds is answered as done
    /// and not written again. Returns null on success, else the sentence to show.</summary>
    /// <param name="repository">The repository as <c>owner/name</c>.</param>
    /// <param name="externalId">The session id, or the pull request number.</param>
    /// <param name="targetType"><see cref="EntryProjectionDto.SessionTargetType"/> or
    /// <see cref="EntryProjectionDto.PullRequestTargetType"/>.</param>
    public async Task<string?> LinkWorkAsync(EntryRow row, string repository, string externalId, string targetType)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (row.Id is not { } id) return "Save the entry before linking work to it.";

        var key = (externalId ?? string.Empty).Trim();
        var repo = (repository ?? string.Empty).Trim();
        if (key.Length == 0 || repo.Length == 0) return "There is nothing to link.";

        var already = string.Equals(targetType, EntryProjectionDto.SessionTargetType, StringComparison.OrdinalIgnoreCase)
            ? row.SessionLinks.Any(link => string.Equals(link.SessionId, key, StringComparison.OrdinalIgnoreCase))
            : row.PullRequestLinks.Any(link =>
                string.Equals(link.Repository, repo, StringComparison.OrdinalIgnoreCase)
                && string.Equals(link.Number.ToString(System.Globalization.CultureInfo.InvariantCulture), key, StringComparison.Ordinal));
        if (already) return null;

        if (await FlushBeforeWorkLinkAsync(row, "Save the entry before linking work to it.") is { } refused) return refused;

        Result<TaskView> linked;
        try
        {
            linked = EntryOf(await WritingHereAsync("linking an entry", () => _tasks.Link.Handle(new LinkTaskToIssue.Command(id, repo, key, targetType), _untilDisposed)), answered => answered.Entry);
        }
        catch (Exception) when (!_untilDisposed.IsCancellationRequested)
        {
            const string failed = "Couldn't link it to the entry.";
            AnnounceRowFailure(row, failed, WorkLinkFailureTestId);
            return failed;
        }

        return linked switch
        {
            Ok<TaskView>(var updated) => Linked(updated),
            Failure { Error: var error } => NotLinked(error),
        };

        string? Linked(TaskView updated)
        {
            _entries[id] = updated;

            // LinkToIssueAsync may have added the repository to the entry's `repo:`
            // tokens, off to the side of the parse-and-save path — the same catch-up
            // PushToGitHubAsync makes, for the same reason.
            RefreshRowFromEntry(row, updated, rewriteText: true);
            SetSaveState(AppSaveState.Saved);
            ApplyFilter();
            Changed?.Invoke();

            if (string.Equals(targetType, EntryProjectionDto.SessionTargetType, StringComparison.OrdinalIgnoreCase))
            {
                _ = ReadSessionStatesAsync();
            }

            return null;
        }

        string NotLinked(Error error)
        {
            var message = string.IsNullOrWhiteSpace(error.Message) ? "Couldn't link it to the entry." : error.Message;
            AnnounceRowFailure(row, message, WorkLinkFailureTestId);
            return message;
        }
    }

    /// <summary>Takes an AI session or a pull request off an entry, by hand, through
    /// the <c>UnlinkTaskFromIssue</c> handler, the counterpart of
    /// <see cref="LinkWorkAsync"/>. A link the entry does not hold is answered as done.
    /// Returns null on success, else the sentence to show.</summary>
    /// <param name="repository">The repository the link was recorded under, as
    /// <c>owner/name</c>.</param>
    /// <param name="externalId">The session id, or the pull request number.</param>
    /// <param name="targetType"><see cref="EntryProjectionDto.SessionTargetType"/> or
    /// <see cref="EntryProjectionDto.PullRequestTargetType"/>.</param>
    public async Task<string?> UnlinkWorkAsync(EntryRow row, string repository, string externalId, string targetType)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (row.Id is not { } id) return "Save the entry before unlinking work from it.";

        var key = (externalId ?? string.Empty).Trim();
        var repo = (repository ?? string.Empty).Trim();
        if (key.Length == 0) return "There is nothing to unlink.";

        if (await FlushBeforeWorkLinkAsync(row, "Save the entry before unlinking work from it.") is { } refused) return refused;

        Result<TaskView> unlinked;
        try
        {
            unlinked = EntryOf(await WritingHereAsync("unlinking an entry", () => _tasks.Unlink.Handle(new UnlinkTaskFromIssue.Command(id, repo, key, targetType), _untilDisposed)), answered => answered.Entry);
        }
        catch (Exception) when (!_untilDisposed.IsCancellationRequested)
        {
            const string failed = "Couldn't unlink it from the entry.";
            AnnounceRowFailure(row, failed, WorkLinkFailureTestId);
            return failed;
        }

        return unlinked switch
        {
            Ok<TaskView>(var updated) => Unlinked(updated),
            Failure { Error: var error } => NotUnlinked(error),
        };

        string? Unlinked(TaskView updated)
        {
            _entries[id] = updated;
            RefreshRowFromEntry(row, updated, rewriteText: true);
            SetSaveState(AppSaveState.Saved);
            ApplyFilter();
            Changed?.Invoke();

            return null;
        }

        string NotUnlinked(Error error)
        {
            var message = string.IsNullOrWhiteSpace(error.Message) ? "Couldn't unlink it from the entry." : error.Message;
            AnnounceRowFailure(row, message, WorkLinkFailureTestId);
            return message;
        }
    }

    /// <summary>Whatever is typed into the entry and not yet saved goes first: a link
    /// or an unlink rewrites the row's text from the store, and an edit still waiting
    /// on its debounce would otherwise be replaced by the text from before it. Null
    /// when the write may go ahead, else why not.</summary>
    private async Task<string?> FlushBeforeWorkLinkAsync(EntryRow row, string refusal)
    {
        bool pending;
        lock (_debounceTimers)
        {
            pending = _debounceTimers.ContainsKey(row.Key);
        }

        if (!pending) return null;

        CancelDebounce(row);
        var saved = await SaveRowAsync(row, isFlush: true);

        // A refused save keeps the text on screen; writing the link now would replace
        // it with the stored text, which is the loss the flush is here to prevent.
        return saved switch
        {
            Ok => null,
            Failure { Error: var error } => string.IsNullOrWhiteSpace(error.Message) ? refusal : error.Message,
        };
    }

    private const string WorkLinkFailureTestId = "tasks-work-link-failed";

    public bool GitHubSyncing { get; private set; }

    /// <summary>Creates the GitHub issue for an entry and remembers the link on
    /// the entry itself, so the association survives a restart and travels with
    /// the markdown file.</summary>
    public async Task PushToGitHubAsync(EntryRow row, GitHubRepositoryRef? repositoryOverride = null)
    {
        if (row.GitHubBusy) return;
        if (row.Id is not { } id || !_entries.TryGetValue(id, out var entry)) return;

        var repository = repositoryOverride ?? RepositoryFor(row);
        if (repository is null) return;

        // The busy mark rides across a reload (CarryGitHubRead), so it is let go on the
        // row on screen as well as this one, or a reload mid-push leaves it busy for good.
        var live = LiveRow(row);

        row.GitHubBusy = true;
        row.GitHubError = null;
        Changed?.Invoke();

        try
        {
            var link = await _issues.PushAsync(entry, repository);

            // GitHub made the issue; the module is what remembers it, and hands
            // back the entry with the projection already on it.
            var linked = await WritingHereAsync("linking an entry", () => _tasks.Link.Handle(new LinkTaskToIssue.Command(
                id,
                link.RepoFullName,
                link.IssueNumber.ToString(),
                EntryProjectionDto.IssueTargetType)));

            if (linked is Ok<LinkTaskToIssue.Response>({ Entry: var updated }))
            {
                _entries[id] = updated;

                // `repo:` round-trips through the canonical text like every other
                // named token now, so the row's raw text has to catch up here —
                // LinkToIssueAsync set RepoIds on the aggregate directly, off to
                // the side of the ordinary parse-and-save path, and a row left
                // holding the text from before the push would silently lose that
                // on its next edit: SaveTaskFromText parses what is on screen,
                // and a `repo:` token that was never written is a `repo:` token
                // that edit clears.
                RefreshRowFromEntry(row, updated, rewriteText: true);
            }

            row.IssueLink = link;
            SetSaveState(AppSaveState.Saved);
        }
        catch (Exception ex) when (ex is GitHubException or GitHubNotConfiguredException)
        {
            row.GitHubError = ex.Message;
            AnnounceRowFailure(row, ex.Message, GitHubFailureTestId);
        }
        catch (Exception)
        {
            row.GitHubError = "Couldn't push to GitHub.";
            AnnounceRowFailure(row, row.GitHubError, GitHubFailureTestId);
        }
        finally
        {
            row.GitHubBusy = false;
            if (live() is { } onScreen) onScreen.GitHubBusy = false;
            Changed?.Invoke();
        }

        // The issue exists now; showing it open straight away saves a round of
        // "did that work?".
        if (row.IssueLink is not null && row.GitHubError is null)
        {
            await RefreshGitHubAsync(row);
        }
    }

    /// <summary>Re-reads one entry's issue state and the pull requests that reference it, onto
    /// the row the list holds when the answer comes back (<see cref="LiveRow"/>).</summary>
    /// <param name="row">The row to refresh.</param>
    /// <param name="announce">Whether a failure raises a toast; false for a sweep, which
    /// counts failures into one sentence instead (<see cref="SyncGitHubAsync"/>). The row's
    /// inline line is written either way.</param>
    public Task RefreshGitHubAsync(EntryRow row, bool announce = true) => RefreshGitHubCoreAsync(row, announce, readPullRequests: true);

    /// <summary>One row's refresh; true when its issue could not be read, so the
    /// sweep can count failures without asking a row that may since have been
    /// replaced.</summary>
    /// <param name="row">The row to refresh.</param>
    /// <param name="announce">Whether a failure raises a toast of its own.</param>
    /// <param name="readPullRequests">Whether its pull requests are read here too, one by
    /// one — false for the sweep, which reads every row's together after the issues.</param>
    private async Task<bool> RefreshGitHubCoreAsync(EntryRow row, bool announce, bool readPullRequests)
    {
        if (row.IssueLink is not { } link || row.GitHubBusy) return false;

        var live = LiveRow(row);

        row.GitHubBusy = true;
        row.GitHubError = null;
        Changed?.Invoke();

        GitHubIssueSnapshot? snapshot = null;
        string? error = null;

        try
        {
            snapshot = await _gitHub.RefreshAsync(link);
        }
        catch (Exception ex) when (ex is GitHubException or GitHubNotConfiguredException)
        {
            error = ex.Message;
        }
        catch (Exception)
        {
            error = "Couldn't read that issue from GitHub.";
        }
        finally
        {
            row.GitHubBusy = false;
            if (live() is { } onScreen) onScreen.GitHubBusy = false;
        }

        // Onto the row on screen now, while it still names the issue that was read.
        // One the list has dropped keeps the answer itself, so a caller holding
        // it sees what happened.
        var target = live() ?? row;
        if (target.IssueLink == link)
        {
            if (error is null)
            {
                target.Snapshot = snapshot;
                target.GitHubError = null;
            }
            else
            {
                target.GitHubError = error;
                if (announce) AnnounceRowFailure(target, error, GitHubFailureTestId);
            }
        }

        Changed?.Invoke();

        if (readPullRequests) await RefreshPullRequestStatesAsync(target);
        return error is not null;
    }

    /// <summary>
    /// How to find <paramref name="row"/> again after an await: the row the list holds
    /// under its id at that moment, or null once the entry is gone. A row with no id
    /// has nothing to be found by and stays itself.
    /// </summary>
    private Func<EntryRow?> LiveRow(EntryRow row) =>
        row.Id is { } id ? () => RowById(id) : () => row;

    /// <summary>
    /// The rows a sweep over the list should visit: those that match
    /// <paramref name="predicate"/> now, each handed out as the list holds it when its
    /// turn comes — looked up by id, and skipped if it is gone or has stopped matching.
    /// A sweep awaits GitHub between rows, and a reload in the meantime replaces every
    /// one of them.
    /// </summary>
    /// <param name="predicate">Which rows the sweep is for, asked now and again at each turn.</param>
    /// <param name="count">How many rows matched now — what the sweep set out to visit.</param>
    private IEnumerable<EntryRow> LiveRowsWhere(Func<EntryRow, bool> predicate, out int count)
    {
        var ids = Rows
            .Where(row => row.Id is not null && predicate(row))
            .Select(row => row.Id!.Value)
            .Distinct()
            .ToList();

        count = ids.Count;
        return Visit();

        IEnumerable<EntryRow> Visit()
        {
            foreach (var id in ids)
            {
                if (RowById(id) is { } row && predicate(row)) yield return row;
            }
        }
    }

    /// <summary>Reads, fresh, whether each pull request the entry's work recorded is open,
    /// merged or closed, with its checks and auto-merge, onto the row the list holds when it
    /// comes back; a merge is what moves a prompt entry to Done
    /// (<see cref="FinishOwedOnMergeAsync"/>). Quiet per pull request: one that cannot be
    /// read keeps what was last known, since the issue beside it already reports the failure.</summary>
    private async Task RefreshPullRequestStatesAsync(EntryRow row)
    {
        if (row.PullRequestLinks.Count == 0) return;

        var live = LiveRow(row);

        // Merged is final, so there is nothing a re-read could change. Asking anyway
        // is what kept the sync's toast up for minutes on a list of long-merged work.
        List<EntryPullRequestLink> asked = [.. row.PullRequestLinks.Where(pr => !KnownFinal(row, pr))];
        if (asked.Count == 0) return;

        var read = await ReadPullRequestStatesTogetherAsync(asked, fresh: true);

        // Each pull request is written into the row's maps as they are at that moment.
        // A copy taken when the read began and written over the row at its end would put
        // back what was read before a merge act that landed in the meantime — undoing
        // the act's own, newer re-read.
        foreach (var pr in asked)
        {
            if (AnswerFor(read, pr) is not { } answer) continue;

            if (live() is not { } current) break;
            if (!current.PullRequestLinks.Contains(pr)) continue;

            await RecordPullRequestReadAsync(current, pr, PullRequestRead.From(answer));
        }

        Changed?.Invoke();
    }

    /// <summary>Reads, in the background and quietly, the due pull requests
    /// (<see cref="PullRequestDue"/>) of every entry, so a merged one shows merged without
    /// the sync button: never asked, or last read open or draft once
    /// <see cref="PullRequestRecheckInterval"/> has passed. Merged and closed are not asked
    /// again. The first check arms <see cref="ArmPullRequestRecheck"/>.</summary>
    /// <returns>The pass that will cover this request: one check runs at a time, and a
    /// request arriving meanwhile is owed one further pass. Ends at <see cref="Dispose"/>,
    /// between reads.</returns>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-a-merge-moves-a-prompt-entry-to-done-once</remarks>
    public Task CheckPullRequestsAsync()
    {
        if (_disposed || !GitHubConfigured) return Task.CompletedTask;

        ArmPullRequestRecheck();

        _pullRequestCheckOwed = true;
        if (_pullRequestCheckRunning) return _pullRequestCheck;

        // The running flag and the task are both in place before the first read
        // starts. A read that answers synchronously raises Changed from inside the
        // run, and a re-render that asks again from there must be handed this run,
        // not the one before it.
        _pullRequestCheckRunning = true;
        var completion = new TaskCompletionSource();
        _pullRequestCheck = completion.Task;
        _ = RunPullRequestChecksAsync(completion);
        return completion.Task;
    }

    private async Task RunPullRequestChecksAsync(TaskCompletionSource completion)
    {
        Exception? failure = null;

        try
        {
            while (_pullRequestCheckOwed && !_untilDisposed.IsCancellationRequested)
            {
                _pullRequestCheckOwed = false;

                // A load owes the moves of remembered merges no entry has had yet
                // (RestoreRememberedOutcomes); the shell asks for a check after every
                // load, so this is where they land.
                await FinishOwedOnMergeAsync();
                if (_untilDisposed.IsCancellationRequested) break;

                await ReadDuePullRequestsAsync();
            }
        }
        catch (Exception ex)
        {
            // Handed on to whoever awaits the check rather than kept: every read
            // already has its own catch, so what lands here came from somewhere else.
            failure = ex;
        }
        finally
        {
            _pullRequestCheckRunning = false;
        }

        // After the flag is down, so a continuation that asks again starts a run.
        if (failure is null) completion.SetResult();
        else completion.SetException(failure);
    }

    /// <summary>
    /// One pass of <see cref="CheckPullRequestsAsync"/>: every pull request that is due
    /// (<see cref="PullRequestDue"/>), read through <see cref="ReadPullRequestsAsync"/>.
    /// Quiet: a repository that cannot be read is that repository's alone and waits out
    /// the interval. A pull request a merge act changed since the last read — on this
    /// list or in the Pull requests pane — is due at once (<see cref="OnPullRequestsChanged"/>).
    /// </summary>
    private Task ReadDuePullRequestsAsync()
    {
        ForgetAsksChangedElsewhere();
        return ReadPullRequestsAsync(PullRequestDue, fresh: false);
    }

    /// <summary>Reads the pull requests <paramref name="wanted"/> picks out of the list in one
    /// read through <see cref="ILinkedPullRequestStates"/>, and writes each answer onto every
    /// row that records it, looked up again by id after every write. A pull request of an
    /// archived repository is not read (local ADR 0102), nor a number GitHub does not know;
    /// a read another overtook while it was out is dropped.</summary>
    /// <remarks>Decision: local ADR 0102 §11. One read per repository, never one per pull
    /// request in list order, so a new merge never waits behind every older one.</remarks>
    /// <param name="wanted">Which of each row's pull requests to read.</param>
    /// <param name="fresh">True when a person asked — the sync button: GitHub is asked
    /// again whatever another reader kept, except about a merged pull request.</param>
    private async Task ReadPullRequestsAsync(Func<EntryRow, EntryPullRequestLink, bool> wanted, bool fresh)
    {
        List<EntryPullRequestLink> asked =
        [
            .. Rows
                .Where(row => row.Id is not null)
                .SelectMany(row => row.PullRequestLinks.Where(pr => wanted(row, pr)))
                .Distinct()
        ];

        if (asked.Count == 0) return;

        var landedBefore = asked.ToDictionary(pr => pr, pr => _pullRequestReadStamps.GetValueOrDefault(pr));
        var read = await ReadPullRequestStatesTogetherAsync(asked, fresh);
        if (_untilDisposed.IsCancellationRequested) return;

        // Endings first, so a merged or closed link never waits behind the writes of the
        // open ones listed before it — a merge's own write is the move to Done.
        foreach (var pr in asked.OrderBy(pr => AnswerFor(read, pr)?.State is LinkedPullRequestState.Merged or LinkedPullRequestState.Closed ? 0 : 1))
        {
            // Unread, or unknown to GitHub: the ask is already stamped, so it waits out
            // the interval.
            if (AnswerFor(read, pr) is not { } answer) continue;

            if (!await LandPullRequestReadAsync(pr, PullRequestRead.From(answer), landedBefore[pr])) return;
        }
    }

    /// <summary>
    /// Writes one pull request's read onto every row the list holds that records it —
    /// unless somebody else's read, the sync button's or a merge act's, landed while
    /// this one was out: that one is no older. False once the list is disposed.
    /// </summary>
    private async Task<bool> LandPullRequestReadAsync(EntryPullRequestLink pr, PullRequestRead read, long landedBefore)
    {
        if (_pullRequestReadStamps.GetValueOrDefault(pr) != landedBefore) return true;

        foreach (var row in LiveRowsWhere(row => row.PullRequestLinks.Contains(pr), out _))
        {
            await RecordPullRequestReadAsync(row, pr, read);
            if (_untilDisposed.IsCancellationRequested) return false;
        }

        Changed?.Invoke();
        return true;
    }

    /// <summary>What a read answered for <paramref name="pr"/>, or null when it did not.</summary>
    private static LinkedPullRequest? AnswerFor(LinkedPullRequestRead read, EntryPullRequestLink pr) =>
        read.States.GetValueOrDefault(Key(pr));

    private static LinkedPullRequestKey Key(EntryPullRequestLink pr) => new(pr.Repository, pr.Number);

    /// <summary>A read that answered nothing and named no repository.</summary>
    private static readonly LinkedPullRequestRead NothingRead = new(
        new Dictionary<LinkedPullRequestKey, LinkedPullRequest>(),
        new HashSet<string>(StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// The one read of <paramref name="pullRequests"/>, every one stamped as asked —
    /// answered or not, which is what spaces out the retries of an unreadable one. The
    /// port never throws for GitHub's sake; anything else it throws reads as nothing,
    /// so every pull request waits out the interval.
    /// </summary>
    private async Task<LinkedPullRequestRead> ReadPullRequestStatesTogetherAsync(IReadOnlyCollection<EntryPullRequestLink> pullRequests, bool fresh)
    {
        var now = _timeProvider.GetUtcNow();
        foreach (var pr in pullRequests) _pullRequestAskedAt[pr] = now;

        try
        {
            return _pullRequestStates is null
                ? NothingRead
                : await _pullRequestStates.StatesOfAsync([.. pullRequests.Select(Key).Distinct()], fresh);
        }
        catch (Exception) when (!_untilDisposed.IsCancellationRequested)
        {
            // Nobody asked for this read by name and the state has no logger; it is
            // retried like any other failure.
            return NothingRead;
        }
    }

    /// <summary>
    /// A merge act changed these pull requests — on this list, or in the Pull requests
    /// pane, through the same contract. Each is asked about at the next check rather than
    /// after the recheck interval, and the shell is asked for that check now
    /// (<see cref="PullRequestRecheckDue"/>), so a merge from the pane moves its entry to
    /// Done without waiting on the tick. Raised on whatever thread the contract's re-read
    /// landed on, so it only notes the keys; the check runs on the renderer's dispatcher.
    /// </summary>
    private void OnPullRequestsChanged(IReadOnlyCollection<LinkedPullRequestKey> pullRequests)
    {
        if (_untilDisposed.IsCancellationRequested || pullRequests.Count == 0) return;

        lock (_changedElsewhereLock)
        {
            foreach (var pr in pullRequests) _changedElsewhere.Add(pr);
        }

        PullRequestRecheckDue?.Invoke();
    }

    /// <summary>Drops the last ask of every pull request a merge act changed, so
    /// <see cref="PullRequestDue"/> finds it due. On the renderer's dispatcher.</summary>
    private void ForgetAsksChangedElsewhere()
    {
        LinkedPullRequestKey[] changed;
        lock (_changedElsewhereLock)
        {
            if (_changedElsewhere.Count == 0) return;
            changed = [.. _changedElsewhere];
            _changedElsewhere.Clear();
        }

        foreach (var pr in _pullRequestAskedAt.Keys.Where(asked => changed.Contains(Key(asked))).ToList())
        {
            _pullRequestAskedAt.Remove(pr);
        }
    }

    /// <summary>Arms, once, the tick that keeps the background check going while nothing
    /// reloads the list, every <see cref="PullRequestRecheckInterval"/> (the floor between
    /// two asks about one pull request). The tick only raises <see cref="PullRequestRecheckDue"/>.</summary>
    /// <remarks>The timer fires off the renderer's dispatcher, where the rows may not be touched.
    /// Armed by the first check, not at construction, so a host with GitHub off never ticks.</remarks>
    private void ArmPullRequestRecheck()
    {
        lock (_pullRequestRecheckLock)
        {
            if (_pullRequestRecheck is not null || _untilDisposed.IsCancellationRequested) return;

            _pullRequestRecheck = _timeProvider.CreateTimer(
                _ =>
                {
                    if (!_untilDisposed.IsCancellationRequested) PullRequestRecheckDue?.Invoke();
                },
                null,
                PullRequestRecheckInterval,
                PullRequestRecheckInterval);
        }
    }

    private EntryRow? RowById(Guid id) => Rows.FirstOrDefault(row => row.Id == id);

    /// <summary>How long the background check leaves a pull request it asked about
    /// before asking again, when it is still open or could not be read. Long enough
    /// that a burst of agent writes, each reloading the list, asks GitHub once; short
    /// enough that a merge shows within a couple of minutes, and the period of the tick
    /// that asks again while nothing reloads the list.</summary>
    public static readonly TimeSpan PullRequestRecheckInterval = TimeSpan.FromMinutes(2);

    /// <summary>When each pull request was last asked about, by any read. Only
    /// touched on the renderer's dispatcher, as the rows are.</summary>
    private readonly Dictionary<EntryPullRequestLink, DateTimeOffset> _pullRequestAskedAt = [];

    /// <summary>Which read last landed on each pull request, as a count of reads
    /// recorded, so a background read can tell that another landed while it was out.
    /// See <see cref="RecordPullRequestRead"/>.</summary>
    private readonly Dictionary<EntryPullRequestLink, long> _pullRequestReadStamps = [];
    private long _pullRequestReadsRecorded;

    /// <summary>Whether the background check should ask about <paramref name="pr"/>
    /// now. See <see cref="CheckPullRequestsAsync"/>.</summary>
    private bool PullRequestDue(EntryRow row, EntryPullRequestLink pr)
    {
        if (row.PullRequestStates.TryGetValue(pr, out var state))
        {
            if (KnownFinal(row, pr)) return false;

            // A close stays closed for the run, as it always has. Not kept across a
            // restart (local ADR 0102 §10 keeps only the merge), so a launch reads it once.
            if (state == LinkedPullRequestState.Closed) return false;
        }

        return !_pullRequestAskedAt.TryGetValue(pr, out var askedAt)
            || _timeProvider.GetUtcNow() - askedAt >= PullRequestRecheckInterval;
    }

    /// <summary>
    /// Whether <paramref name="pr"/> has nothing more for a read to say on
    /// <paramref name="row"/>: merged — final — and not holding the entry's move back
    /// for want of the branches it went into.
    /// </summary>
    private bool KnownFinal(EntryRow row, EntryPullRequestLink pr) =>
        row.PullRequestStates.TryGetValue(pr, out var state)
        && state == LinkedPullRequestState.Merged
        && !(row.Id is { } id && _heldForBranches.Contains((id, pr)));

    /// <summary>The entries whose move on a merge was held because no read said where
    /// the merge went, so it cannot be told whether it finishes them. Such a merge is
    /// asked about again at the recheck interval (<see cref="KnownFinal"/>), and the read
    /// that says its branches owes the move again
    /// (<see cref="RecordPullRequestReadAsync"/>). Only touched on the renderer's
    /// dispatcher.</summary>
    private readonly HashSet<(Guid Entry, EntryPullRequestLink PullRequest)> _heldForBranches = [];

    /// <summary>What <see cref="_finishMemory"/> holds — the entries each merge's finish
    /// is settled for — or null until the first load reads it. See
    /// <see cref="SettledFinishes"/>.</summary>
    private Dictionary<(string Repository, int Number), HashSet<Guid>>? _settledFinishes;

    /// <summary>What one read of a pull request found: its state, its status in Work's
    /// words, and the branch it merges into beside the repository's default branch — so
    /// a merge can finish its entry whether or not the status itself could be read.</summary>
    private readonly record struct PullRequestRead(
        LinkedPullRequestState State,
        LinkedPullRequest? Status,
        string? BaseRefName,
        string? DefaultBranch)
    {
        public static PullRequestRead From(LinkedPullRequest status) =>
            new(status.State, status, status.BaseRefName, status.DefaultBranch);
    }

    /// <summary>
    /// Writes one pull request's read onto the row, then lets a merge that just landed
    /// finish the entry. Every read that colours a link comes through here — the
    /// background check, the sync button, the re-read after a merge act — so the move
    /// rides on the same read and there is no second reader of the same pull request.
    /// </summary>
    private async Task RecordPullRequestReadAsync(EntryRow row, EntryPullRequestLink pr, PullRequestRead read)
    {
        var before = row.PullRequestStates.TryGetValue(pr, out var known) ? known : (LinkedPullRequestState?)null;

        RecordPullRequestRead(row, pr, read.State, read.Status);

        // Only a merge this read is the first to see. A Merged state carried across a
        // reload was already acted on, or deliberately undone by the person since —
        // unless its move was held for want of the branches it went into, which this
        // read may now say.
        if (read.State == LinkedPullRequestState.Merged
            && row.Id is { } id
            && (before != LinkedPullRequestState.Merged || _heldForBranches.Remove((id, pr))))
        {
            OweFinish(id, pr, read.BaseRefName, read.DefaultBranch);
            await FinishOwedOnMergeAsync();
        }
    }

    /// <summary>
    /// Owes <paramref name="id"/> the move its pull request's merge asks for, unless this
    /// run already moved it, or the finish memory says its finish on this merge is
    /// settled — which a merge read again after a restart is, whenever the settled fact
    /// that would have drawn it merged from the first frame was not there to be read.
    /// </summary>
    private void OweFinish(Guid id, EntryPullRequestLink pr, string? baseRefName, string? defaultBranch)
    {
        if (IsFinishSettled(id, pr)) return;

        lock (_finishLock)
        {
            if (!_finishedByMerge.Contains((id, pr))) _owedFinishes[(id, pr)] = (baseRefName, defaultBranch);
        }
    }

    /// <summary>Moves each owed prompt entry to Done because its pull request merged where the
    /// work lands (<see cref="PullRequestLanding"/>): the status alone, only where the
    /// lifecycle allows it, off the undo history (<see cref="_outsideHistory"/>), and on the
    /// row the list holds now, looked up by id. The entry open in the editor stays owed until
    /// <see cref="EndEditAsync"/>; a pending keystroke save lands first, up to
    /// <see cref="MaxTypingFlushesBeforeMove"/> times. An owed move is let go only when the
    /// entry, its pull request link or the merge's reason to finish it is gone.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-a-merge-moves-a-prompt-entry-to-done-once;
    /// once across a restart through <see cref="SettleMerge"/>. The token is saved without the
    /// flush's rewrite, because the person may still be typing in the row.</remarks>
    private async Task FinishOwedOnMergeAsync()
    {
        List<KeyValuePair<(Guid Entry, EntryPullRequestLink PullRequest), (string? BaseRefName, string? DefaultBranch)>> owed;
        lock (_finishLock)
        {
            if (_owedFinishes.Count == 0) return;
            owed = [.. _owedFinishes];
        }

        foreach (var ((id, pr), (baseRef, defaultBranch)) in owed)
        {
            if (_untilDisposed.IsCancellationRequested) return;

            var row = RowById(id);
            if (row is not null && ReferenceEquals(row, EditingRow)) continue;

            // The person's typing lands first, as their own step on the history — and
            // again if they typed on while it was saving.
            for (var flushes = 0; row is not null && HasPendingSave(row) && flushes < MaxTypingFlushesBeforeMove; flushes++)
            {
                CancelDebounce(row);
                await SaveRowAsync(row, isFlush: false);
                row = RowById(id);
            }

            // Opened in the raw editor while that save was out: owed until it closes.
            if (row is not null && ReferenceEquals(row, EditingRow)) continue;

            bool ruledOut;
            bool heldBack;
            lock (_finishLock)
            {
                // Taken off before the save, so a drain that runs alongside this one
                // cannot move the same entry a second time.
                if (!_owedFinishes.Remove((id, pr))) continue;

                var branchesKnown = !string.IsNullOrWhiteSpace(baseRef) && !string.IsNullOrWhiteSpace(defaultBranch);

                ruledOut = row is null
                    || row.IsReadOnly
                    || !row.PullRequestLinks.Contains(pr)
                    || row.Type != EntryType.Prompt
                    || row.Status == EntryStatus.Done
                    || (branchesKnown && !PullRequestLanding.LandsWhereWorkFinishes(baseRef, defaultBranch));
                heldBack = !ruledOut
                    && (!branchesKnown || !PullRequestLanding.FinishesEntry(row!.Type, row.Status, baseRef, defaultBranch));
                ruledOut = ruledOut || (!heldBack && !_finishedByMerge.Add((id, pr)));
            }

            // Nothing to move, and nothing that could ever change that — the entry gone,
            // not a prompt, already Done (whoever got there first, the work is finished),
            // the merge somewhere work does not land, or moved already: settled for this
            // entry, so the next launch does not owe it again.
            if (ruledOut || row is null)
            {
                SettleMerge(id, pr);
                continue;
            }

            if (heldBack && (string.IsNullOrWhiteSpace(baseRef) || string.IsNullOrWhiteSpace(defaultBranch)))
            {
                _heldForBranches.Add((id, pr));
            }

            // Held back, not settled — let go for this run, and owed again by the next
            // read that says where the merge went, or the next launch:
            // - by its status alone: Ready has no edge to Done, and the status is the
            //   person's to change;
            // - by branches no read could say: whether the merge finishes the entry is not
            //   known yet, and a merge whose branches are unknown is asked about again
            //   (_heldForBranches).
            if (heldBack) continue;

            // Closes the person's open typing step, so the next keystroke on this entry
            // starts a step of its own rather than joining one whose before is the
            // status the move just replaced.
            _history.Seal();

            // Not RewriteMetadataAsync: its flush writes the store's copy back over the
            // row's text after the await, and a keystroke typed meanwhile would vanish.
            // A non-flush save leaves the text to the person, as a debounced save does.
            row.RawText = EntryTextParser.WithStatus(row.RawText, EntryStatus.Done, cascadeSubItems: false);

            Result saved;
            _outsideHistory.Value = true;
            try
            {
                saved = await SaveRowAsync(row, isFlush: false);
            }
            finally
            {
                _outsideHistory.Value = false;
            }

            ApplyFilter();
            Changed?.Invoke();

            if (saved is Failure)
            {
                lock (_finishLock)
                {
                    _finishedByMerge.Remove((id, pr));
                    _owedFinishes.TryAdd((id, pr), (baseRef, defaultBranch));
                }
            }
            else
            {
                SettleMerge(id, pr);
            }
        }
    }

    /// <summary>How many times the move lands the person's pending typing before it
    /// moves anyway — so somebody typing faster than the store saves cannot hold a
    /// merge off for good. See <see cref="FinishOwedOnMergeAsync"/>.</summary>
    private const int MaxTypingFlushesBeforeMove = 3;

    /// <summary>Whether a keystroke's save is still waiting on this row's debounce.</summary>
    private bool HasPendingSave(EntryRow row)
    {
        lock (_debounceTimers)
        {
            return _debounceTimers.ContainsKey(row.Key);
        }
    }

    /// <summary>
    /// Writes one pull request's read onto the row: its state, and its status or the
    /// absence of one.
    /// <para>
    /// Copy-on-write of the maps the row holds <em>now</em>, never of an earlier
    /// snapshot — the maps are replaced rather than mutated because the pane reads
    /// them during render, and copied at the moment of writing because two reads of
    /// the same row can be in flight at once, the sweep's and a merge act's.
    /// </para>
    /// </summary>
    private void RecordPullRequestRead(
        EntryRow row,
        EntryPullRequestLink pr,
        LinkedPullRequestState state,
        LinkedPullRequest? status)
    {
        _pullRequestReadStamps[pr] = ++_pullRequestReadsRecorded;

        row.PullRequestStates = new Dictionary<EntryPullRequestLink, LinkedPullRequestState>(row.PullRequestStates) { [pr] = state };

        var statuses = new Dictionary<EntryPullRequestLink, LinkedPullRequest>(row.PullRequestStatuses);
        if (status is null) statuses.Remove(pr);
        else statuses[pr] = status;

        row.PullRequestStatuses = statuses;
    }

    /// <summary>The merge act a row's menu offers, or null when there is none: the latest
    /// recorded pull request the last read offers a merge for, by
    /// <see cref="LinkedPullRequest.MergeOffer"/>. An unread pull request offers nothing,
    /// since only its status can name the act.</summary>
    public PullRequestMergeOffer? MergeOfferFor(EntryRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        for (var index = row.PullRequestLinks.Count - 1; index >= 0; index--)
        {
            var pr = row.PullRequestLinks[index];

            if (row.PullRequestStatuses.TryGetValue(pr, out var status) && status.MergeOffer is { } act)
            {
                return new PullRequestMergeOffer(pr, act);
            }
        }

        return null;
    }

    /// <summary>
    /// Hands one of the row's pull requests to GitHub's native auto-merge, or takes
    /// it back. GitHub does the waiting — nothing here polls or merges later — and
    /// the pull request is read again afterwards, so the link says what GitHub now
    /// holds rather than what was asked for.
    /// </summary>
    public Task SetAutoMergeAsync(EntryRow row, EntryPullRequestLink pr, bool enable) =>
        ActOnPullRequestAsync(
            row,
            pr,
            (states, key) => states.SetAutoMergeAsync(key, enable),
            enable ? "Couldn't turn on auto-merge." : "Couldn't cancel auto-merge.");

    /// <summary>Merges one of the row's pull requests now — the act for one GitHub
    /// reports already mergeable, which it would refuse to queue.</summary>
    public Task MergeNowAsync(EntryRow row, EntryPullRequestLink pr) =>
        ActOnPullRequestAsync(row, pr, (states, key) => states.MergeNowAsync(key), "Couldn't merge the pull request.");

    /// <summary>One merge act, through Repositories' contract (local ADR 0102 §10), and the
    /// read that follows it whether the act worked or not, so the link shows the outcome
    /// or a status that moved since the menu was drawn. A refusal is a toast naming the
    /// entry, never the row's GitHub line, which is the issue's.</summary>
    private async Task ActOnPullRequestAsync(
        EntryRow row,
        EntryPullRequestLink pr,
        Func<ILinkedPullRequestStates, LinkedPullRequestKey, Task<Result>> act,
        string fallbackMessage)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(pr);

        if (row.GitHubBusy || _pullRequestStates is not { } states) return;
        if (!row.PullRequestStatuses.ContainsKey(pr)) return;

        var live = LiveRow(row);

        row.GitHubBusy = true;
        Changed?.Invoke();

        // Busy until the read that follows the act has come back, not just the act:
        // a second act started in between would act on the status this one has
        // just made stale.
        try
        {
            try
            {
                var acted = await act(states, Key(pr));
                if (acted is Failure { Error: var failed }) AnnounceRowFailure(row, failed.Message, GitHubFailureTestId);
            }
            catch (Exception)
            {
                AnnounceRowFailure(row, fallbackMessage, GitHubFailureTestId);
            }

            // Onto the row on screen when the re-read returns: a reload while the act
            // was out replaced the one it started from, and the re-read written there
            // would be lost to the screen and still count as the latest read.
            var reread = await ReadPullRequestStatesTogetherAsync([pr], fresh: false);
            if (AnswerFor(reread, pr) is { } answer
                && live() is { } current
                && current.PullRequestLinks.Contains(pr))
            {
                await RecordPullRequestReadAsync(current, pr, PullRequestRead.From(answer));
            }
        }
        finally
        {
            row.GitHubBusy = false;
            if (live() is { } onScreen) onScreen.GitHubBusy = false;
            Changed?.Invoke();
        }
    }

    /// <summary>Says out loud, as a toast naming the row, that one row's integration failed,
    /// on top of the inline line the row already carries.</summary>
    /// <remarks>Rule: .devbook/design/interaction-guidelines.md#error-states. Called where the
    /// error is assigned, not where it is drawn, so a re-render never re-raises the toast.</remarks>
    private void AnnounceRowFailure(EntryRow row, string message, string testId) =>
        _toasts?.Publish(ToastMessage.Error($"{row.PreviewTitle}: {message}", testId));

    /// <summary>Refreshes every linked row, re-reading everything it has read
    /// before. Explicit rather than automatic on load: the backlog must open
    /// instantly and offline, so nothing about it waits on the network until asked.
    /// The one read that happens unasked is
    /// <see cref="CheckPullRequestsAsync"/>'s, which only asks about pull requests
    /// that have not landed yet, after the list is already on screen.</summary>
    public async Task SyncGitHubAsync()
    {
        if (GitHubSyncing) return;

        GitHubSyncing = true;
        Changed?.Invoke();

        // Each row as the list holds it when its turn comes (LiveRowsWhere): the sweep
        // takes as long as GitHub does over every linked row, and a reload in the
        // meantime — an agent's write, a sync pull — replaces every row. The reads
        // themselves land on the row on screen when they return (LiveRow).
        var failed = 0;
        var linked = 0;

        try
        {
            foreach (var row in LiveRowsWhere(r => r.IssueLink is not null, out linked))
            {
                if (await RefreshGitHubCoreAsync(row, announce: false, readPullRequests: false)) failed++;
            }

            // Then every row's pull requests together — an entry an agent worked from the
            // backlog is often never filed as an issue, and still has the pull request
            // its session recorded — one read per repository. Merged is final, so a
            // merged one is not asked about again.
            await ReadPullRequestsAsync((row, pr) => !KnownFinal(row, pr), fresh: true);
        }
        finally
        {
            GitHubSyncing = false;
            Changed?.Invoke();
        }

        // One sentence for one gesture. The rows carry their own lines, so nothing
        // is lost by not naming them here — and naming them here is exactly what
        // would go wrong, because the failure that takes out a sync takes out every
        // row at once and the reader would be reading the same message twenty times.
        if (failed > 0)
        {
            var subject = failed == 1 ? "task" : "tasks";

            _toasts?.Publish(ToastMessage.Error(
                $"{failed} of {linked} {subject} couldn't be read from GitHub.",
                GitHubFailureTestId));
        }
    }

    // --- GitHub Copilot CLI -----------------------------------------------

    /// <summary>Starts the GitHub Copilot CLI with this entry as the task brief.</summary>
    public async Task StartCopilotCliAsync(EntryRow row)
    {
        if (row.CopilotBusy) return;
        if (row.Id is not { } id || !_entries.ContainsKey(id)) return;

        row.CopilotBusy = true;
        row.CopilotError = null;
        Changed?.Invoke();

        try
        {
            await _copilot.StartFromEntryAsync(row.RawText, _store.RootDirectory);
            await WritingHereAsync(() => _tasks.RecordUsage.Handle(new RecordTaskUsage.Command(id, TasksCopilotCli.UsageAction)));
            SetSaveState(AppSaveState.Saved);
        }
        catch (CopilotCliException ex)
        {
            row.CopilotError = ex.Message;
            AnnounceRowFailure(row, ex.Message, CopilotFailureTestId);
        }
        catch (Exception)
        {
            row.CopilotError = "Couldn't start GitHub Copilot CLI.";
            AnnounceRowFailure(row, row.CopilotError, CopilotFailureTestId);
        }
        finally
        {
            row.CopilotBusy = false;
            Changed?.Invoke();
        }
    }

    /// <summary>The backlog moved to a different folder, so everything held in
    /// memory is about the previous one. Start over from the new store.</summary>
    private async void OnRootChanged()
    {
        Interlocked.Increment(ref _folderMoves);
        EditingRow = null;
        _editingSubItemCount = -1;
        _entries.Clear();

        // Another folder's entries: nothing on the history is about them.
        _history.Clear();
        _persistedOrder = [];

        // A reload owed to the previous folder is paid by the one below.
        _reloadDeferred = false;

        if (!FollowsTaskList)
        {
            Rows = [];
            HasLoaded = false;
            ApplyFilter();
            Changed?.Invoke();
            return;
        }

        // The new folder brings its own registry and its own entries, so the pass
        // runs again before anything is read: a value that was an alias in the other
        // workspace may name a different repository in this one, or none.
        await ReconcileRepositoryIdsAsync();
        await ReloadRowsAsync();
        Changed?.Invoke();
    }

    /// <summary>Settles every entry's stored repository identity before the rows are read,
    /// so the first render already shows the resolved repository on every chip.</summary>
    /// <remarks>A failure is not surfaced: the pass is a tidy-up nobody asked for, every
    /// unreconciled value still reads as before, and it runs again next start.</remarks>
    private async Task ReconcileRepositoryIdsAsync()
    {
        try
        {
            _ = await WritingHereAsync(() => _tasks.ReconcileRepositoryIds.Handle(new ReconcileRepositoryIds.Command()));
        }
        catch (Exception)
        {
            // A store that cannot be read or written must never be the reason the
            // backlog will not open.
        }
    }

    // --- Internals ------------------------------------------------------

    /// <summary>Whether a keystroke somewhere is still waiting on its debounce.
    /// Asked by a reload somebody else wants, which must not replace the rows
    /// while text that has been typed is still on its way to the store — see
    /// <see cref="ReloadFromStoreAsync"/>.</summary>
    private bool SaveIsPending
    {
        get
        {
            lock (_debounceTimers)
            {
                return _debounceTimers.Count > 0;
            }
        }
    }

    private bool SaveIsPendingOrRunning
    {
        get
        {
            lock (_debounceTimers)
            {
                return _debounceTimers.Count > 0 || _runningSaves.Count > 0;
            }
        }
    }

    private void ScheduleDebouncedSave(EntryRow row)
    {
        CancelDebounce(row);

        lock (_debounceTimers)
        {
            // Disposed while this keystroke was being handled. Arming now would
            // put a timer in a map nothing will ever empty again.
            if (_untilDisposed.IsCancellationRequested) return;

            // The callback is handed its own timer, so it can tell whether it is
            // still the arm this row is waiting on. See OnDebounceElapsed. It is
            // created unarmed and armed once it is in the map, so the callback
            // never runs before the timer it is handed exists.
            ITimer? timer = null;
            timer = _timeProvider.CreateTimer(
                _ => OnDebounceElapsed(row, timer!),
                null,
                Timeout.InfiniteTimeSpan,
                Timeout.InfiniteTimeSpan);
            _debounceTimers[row.Key] = (row, timer);
            timer.Change(TimeSpan.FromMilliseconds(DebounceMilliseconds), Timeout.InfiniteTimeSpan);
        }
    }

    private async void OnDebounceElapsed(EntryRow row, ITimer timer)
    {
        TaskCompletionSource saving;
        lock (_debounceTimers)
        {
            // Not this row's arm any more. Disposing a timer does not stop a
            // callback that has already been scheduled, so the typing thread may
            // have re-armed the row in the meantime — and taking that newer
            // timer's entry out here would leave it with nothing able to cancel
            // it, saving text the person has since moved past.
            if (!_debounceTimers.TryGetValue(row.Key, out var armed) || !ReferenceEquals(armed.Timer, timer)) return;

            _debounceTimers.Remove(row.Key);
            saving = BeginSave();
        }

        try
        {
            timer.Dispose();

            if (_untilDisposed.IsCancellationRequested) return;

            await SaveRowAsync(row, isFlush: false);
        }
        finally
        {
            EndSave(saving);
        }

        Changed?.Invoke();

        // This save may have been the last one pending, which is what a
        // deferred reload was waiting on. Still under a live caret when the
        // raw hatch is open, and the drain declines again in that case.
        await DrainDeferredReloadAsync();
    }

    private TaskCompletionSource BeginSave()
    {
        var saving = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_debounceTimers)
        {
            _runningSaves.Add(saving.Task);
        }

        return saving;
    }

    private void EndSave(TaskCompletionSource saving)
    {
        lock (_debounceTimers)
        {
            _runningSaves.Remove(saving.Task);
        }

        saving.SetResult();
    }

    /// <summary>Disarms the row's debounce, and answers whether one was still
    /// waiting.</summary>
    private bool CancelDebounce(EntryRow row)
    {
        bool waiting;
        (EntryRow Row, ITimer Timer) armed;

        lock (_debounceTimers)
        {
            waiting = _debounceTimers.Remove(row.Key, out armed);
        }

        if (waiting) armed.Timer.Dispose();
        return waiting;
    }

    /// <summary>Parses and persists a row. While typing (<paramref name="isFlush"/> false)
    /// only the first entry's worth of text is applied and the raw text is left as typed;
    /// on flush, text that grew a second top-level heading is split off into its own
    /// entries, so the list never rearranges under the caret.</summary>
    /// <remarks>The result is this row's own: a refused overflow segment is another entry.</remarks>
    /// <param name="expectedUpdatedAt">The version the row's text was read at, when
    /// the save is to be refused should the store hold any other; null saves on
    /// whatever the store holds.</param>
    private async Task<Result> SaveRowAsync(EntryRow row, bool isFlush, DateTimeOffset? expectedUpdatedAt = null)
    {
        var saving = BeginSave();
        Task? earlier;
        lock (_debounceTimers)
        {
            earlier = _rowSaves.GetValueOrDefault(row.Key);
            _rowSaves[row.Key] = saving.Task;
        }

        try
        {
            if (earlier is not null) await earlier;

            return await WriteRowAsync(row, isFlush, expectedUpdatedAt);
        }
        finally
        {
            lock (_debounceTimers)
            {
                if (_rowSaves.GetValueOrDefault(row.Key) == saving.Task) _rowSaves.Remove(row.Key);
            }

            EndSave(saving);
        }
    }

    private async Task<Result> WriteRowAsync(EntryRow row, bool isFlush, DateTimeOffset? expectedUpdatedAt)
    {
        if (_storeMayBeAhead) await RebaseOnStoreAsync(row);

        var segments = EntryTextParser.SplitSegments(row.RawText);
        List<string> overflow = segments.Count > 1 ? [.. segments.Skip(1)] : [];

        // A split is one gesture however many entries it makes, so one Ctrl+Z
        // takes all of them back.
        using var undoStep = isFlush && overflow.Count > 0 ? _history.Group($"splitting “{row.PreviewTitle}”") : null;

        if (isFlush && overflow.Count > 0)
        {
            row.RawText = segments[0];
        }

        var saved = await ApplySegmentAsync(row, segments.Count > 0 ? segments[0] : row.RawText, rewriteText: isFlush, expectedUpdatedAt);

        if (!isFlush || overflow.Count == 0)
        {
            await ShowSpawnedOccurrenceAsync();
            return saved;
        }

        var insertAt = Rows.IndexOf(row) + 1;
        foreach (var segment in overflow)
        {
            var spawned = new EntryRow { RawText = segment };
            Rows.Insert(insertAt++, spawned);
            await ApplySegmentAsync(spawned, segment, rewriteText: true);
        }

        await NormalizeOrderAsync();
        ApplyFilter();
        await ShowSpawnedOccurrenceAsync();

        return saved;
    }

    /// <summary>Carries a write somebody else made to this row's entry onto the text about
    /// to be saved over it: when the store holds something other than the entry the row
    /// was built on (<see cref="_entries"/>), the reader's edit is merged onto it
    /// (<see cref="EntryTextMerge"/>) and the stored entry becomes the row's base.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-a-synced-change-waits-for-the-editing-to-end.
    /// The row's text is read after the store read, so a keystroke typed meanwhile is
    /// merged rather than overwritten.</remarks>
    private async Task RebaseOnStoreAsync(EntryRow row)
    {
        if (row.Id is not { } id || !_entries.TryGetValue(id, out var loaded)) return;

        TaskView? stored;
        try
        {
            stored = (await _tasks.List.Handle(new ListTasks.Query())).FirstOrDefault(entry => entry.Id == id);
        }
        catch (Exception)
        {
            // A store that cannot be read now will refuse the save as well, and
            // the save is where that is reported.
            return;
        }

        // Deleted from under the row: the save has nowhere to go either way.
        if (stored is null) return;

        var baseText = EntryTextParser.ToRawText(loaded);
        var storedText = EntryTextParser.ToRawText(stored);
        if (string.Equals(baseText, storedText, StringComparison.Ordinal)) return;

        var merged = EntryTextMerge.Merge(baseText, row.RawText, storedText);
        row.RawText = merged.Text;
        _entries[id] = stored;

        if (merged.Overlapped)
        {
            _toasts?.Publish(ToastMessage.Warning(
                $"{row.PreviewTitle}: changed elsewhere while you were editing it. Where you both changed the same lines, both versions were kept — check the text.",
                ChangedElsewhereTestId));
        }
    }

    /// <summary>Hands one entry's text to the module and takes back whatever it
    /// made of it. Everything about what a token means, which fields change, and
    /// what a new entry starts as lives behind that call — this only has to know
    /// how to show the answer and how to say "saving".</summary>
    private async Task<Result> ApplySegmentAsync(
        EntryRow row,
        string text,
        bool rewriteText,
        DateTimeOffset? expectedUpdatedAt = null)
    {
        SetSaveState(AppSaveState.Saving);

        // What the store held before this save, for the undo history: the entry
        // as this list last read or wrote it, which a rebase has already moved on
        // to an outside write when there was one.
        var before = row.Id is { } knownId && _entries.TryGetValue(knownId, out var known)
            ? EntryTextParser.ToRawText(known)
            : null;
        var created = row.Id is null;

        // The change set this save writes under (local ADR 0086 §7): the open typing
        // session's when this save continues one, else the gesture's around it, else
        // one of its own. Opened here rather than in the use cases, so it is still
        // current when the history records the step and keeps it for the next save.
        using var typing = row.Id is { } typedId ? _history.JoinTyping(typedId) : default;
        using var change = ChangeContext.BeginIfNone(
            ChangeActor.Person,
            created ? "adding an entry" : $"editing “{row.PreviewTitle}”");

        Result<SaveTaskFromText.Response> saved;
        try
        {
            var order = Math.Max(Rows.IndexOf(row), 0);
            saved = row.Id is { } pinnedId && expectedUpdatedAt is { } version
                ? await WritingHereAsync("saving an entry", () => _tasks.Save.Handle(new SaveTaskFromText.Command(pinnedId, text, order, ExpectedUpdatedAt: version)))
                : await WritingHereAsync("saving an entry", () => _tasks.Save.Handle(new SaveTaskFromText.Command(row.Id, text, order)));
        }
        catch (Exception exception)
        {
            SetSaveState(AppSaveState.Error);

            // Reported rather than rethrown, and only to a caller that asked.
            // A save is a background act everywhere else on this pane — the
            // indicator above is the whole of what a typist is told — but a
            // reader who just asked for one field on twenty rows is owed a count
            // of the ones that did not take (guideline 0007).
            return Result.Failure(Error.Unexpected("entry.save_failed", exception.Message));
        }

        return saved switch
        {
            Ok<SaveTaskFromText.Response>(var savedTask) => Applied(savedTask),
            Failure { Error: var error } => await RefusedAsync(error),
        };

        async Task<Result> RefusedAsync(Error error)
        {
            // A plan entry is the one refusal here that a person has to be told
            // about. The two below are states somebody is passing through; this
            // is the module saying no to text that is finished and on screen
            // (ADR 0096 §4), and nothing about the row would show it — the
            // text stays put and a band reading "Saved" would be asserting
            // something untrue about work the reader can see.
            //
            // Announced on the way into the refusal rather than on every save:
            // this runs on a debounce while somebody is still typing, and a
            // commit can arrive twice for one gesture, so publishing per call
            // would be a toast per keystroke.
            if (error.Code == TaskEntryErrorCodes.PlanBelongsToImport)
            {
                SetSaveState(AppSaveState.Error);

                if (!row.PlanRefused)
                {
                    row.PlanRefused = true;
                    AnnounceRowFailure(row, error.Message, PlanRefusedTestId);
                }

                return error;
            }

            // Somebody else — an agent, another window — saved this entry between
            // the read this save was made on and the write, and the store refused
            // to put the older text back over theirs. Not a state a typist passes
            // through, so not held quietly as the two below are: the entry is
            // reloaded as the store now holds it and the row says so beside the
            // editor.
            if (error.Code == TaskEntryErrorCodes.StaleWrite)
            {
                await ReloadAfterStaleWriteAsync(row);
                return error;
            }

            // Nothing has gone wrong *for a typist*: an entry still being typed
            // has no title yet, and one deleted from under us has nowhere to go.
            // Neither is worth alarming anybody about, so the indicator stays
            // Saved and the text is simply held locally — but the refusal is
            // still handed back, because a caller writing a whole batch has to
            // be able to say which rows did not land.
            SetSaveState(AppSaveState.Saved);
            return error;
        }

        Result Applied(SaveTaskFromText.Response savedTask)
        {
            // Out of the refusal, so the next one is announced again.
            row.PlanRefused = false;
            row.StaleWriteNotice = null;

            var entry = savedTask.Entry;
            _entries[entry.Id] = entry;
            row.Id = entry.Id;
            RefreshRowFromEntry(row, entry, rewriteText);
            if (created) _persistedOrder.Insert(PersistedRowsBefore(row), entry.Id);
            RecordSave(entry, created, before, open: !rewriteText);
            SetSaveState(AppSaveState.Saved);
            FlashSaved(row);

            // Completing a repeating entry left a second entry in the store that this
            // list has never seen. Refreshing the saved row cannot show it, because the
            // successor is not that row — so the save has to say a spawn happened, and
            // it does.
            if (savedTask.SpawnedOccurrenceId is not null) _spawnedOccurrencePending = true;

            return Result.Success();
        }
    }

    /// <summary>What the row says beside the editor after a save was refused as
    /// stale and the entry reloaded.</summary>
    public const string StaleWriteMessage = "This entry changed somewhere else. It has been reloaded.";

    /// <summary>What the toast says after a reorder was refused as stale and the
    /// order the store holds put back on screen.</summary>
    public const string StaleOrderMessage = "The order changed somewhere else. It has been reloaded.";

    /// <summary>Takes the entry back as the store holds it after a save was refused as
    /// stale (<see cref="TaskEntryErrorCodes.StaleWrite"/>), and says so: on the row
    /// until its next save lands, and once as a toast. The reader's unwritten edit is
    /// merged onto the stored entry (<see cref="EntryTextMerge"/>), which becomes the
    /// row's base, so nothing typed is lost and the next save is not refused again.
    /// The band reads Error until then.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-a-write-made-on-an-older-version-is-refused</remarks>
    private async Task ReloadAfterStaleWriteAsync(EntryRow row)
    {
        SetSaveState(AppSaveState.Error);

        if (row.Id is { } id)
        {
            TaskView? stored = null;
            try
            {
                stored = await _tasks.Get.Handle(new GetTask.Query(id));
            }
            catch (Exception)
            {
                // A store that cannot be read now leaves the row as it is; the
                // notice still says the save did not land.
            }

            if (stored is not null)
            {
                // Read after the await, so a keystroke typed while the read was in
                // flight is merged rather than overwritten.
                var baseText = _entries.TryGetValue(id, out var loaded) ? EntryTextParser.ToRawText(loaded) : null;
                var storedText = EntryTextParser.ToRawText(stored);
                _entries[id] = stored;

                row.RawText = baseText is null
                    ? storedText
                    : EntryTextMerge.Merge(baseText, row.RawText, storedText).Text;
            }
        }

        var announce = row.StaleWriteNotice is null;
        row.StaleWriteNotice = StaleWriteMessage;
        if (announce) AnnounceRowFailure(row, StaleWriteMessage, StaleWriteTestId);
    }

    /// <summary>Reloads the list when a save spawned the next occurrence of a repeating
    /// entry, so the successor appears without waiting for another reload.</summary>
    /// <remarks>Deferred while an editor is open, since a reload replaces every row object
    /// under the caret; blurring the editor flushes through here, so the successor shows
    /// the moment focus leaves.</remarks>
    private async Task ShowSpawnedOccurrenceAsync()
    {
        if (!_spawnedOccurrencePending || !FollowsTaskList) return;
        if (EditingRow is not null) return;

        _spawnedOccurrencePending = false;
        await ReloadRowsAsync();
    }

    /// <summary>Writes each row's list position back as its rank. Which of them
    /// actually moved is the module's problem, not the list's.</summary>
    private async Task NormalizeOrderAsync()
    {
        // Every reorder of the list in place comes through here, and a reorder
        // keeps the list, its count and every row's text: none of them tells the
        // dependency index that which of two same-named steps comes first has
        // moved. Dropped before the write's await, because a render can land in it.
        ForgetRowReadings();

        var ids = Rows.Select(row => row.Id).OfType<Guid>().ToList();
        if (ids.Count == 0) return;

        Result reordered;
        try
        {
            reordered = await WritingHereAsync("reordering", () => _tasks.Reorder.Handle(new ReorderTasks.Command(ids)));
        }
        catch
        {
            SetSaveState(AppSaveState.Error);
            return;
        }

        Error? refusal = reordered switch
        {
            Failure failure => failure.Error,
            _ => null,
        };
        if (refusal is { } refused)
        {
            SetSaveState(AppSaveState.Error);
            if (refused.Code == TaskEntryErrorCodes.StaleWrite) await ReloadOrderAfterStaleWriteAsync();
            return;
        }

        RecordOrder(ids);
    }

    /// <summary>
    /// Puts the order the store holds back on screen after a reorder was refused as
    /// stale, and says so once as a toast. No undo step: nothing moved.
    /// <para>
    /// Only the rows' places are taken from the store, not their text: an editor
    /// may be open, and replacing the rows under it would take it away from whoever
    /// is typing. The next save reads the store first, so the other writer's change
    /// is merged in then.
    /// </para>
    /// </summary>
    private async Task ReloadOrderAfterStaleWriteAsync()
    {
        _storeMayBeAhead = true;

        IReadOnlyList<TaskView> stored;
        try
        {
            stored = await _tasks.List.Handle(new ListTasks.Query());
        }
        catch (Exception)
        {
            // A store that cannot be read now leaves the list, and the order known
            // as stored, as they are: an empty order would make the next drag that
            // lands look like entries arriving rather than moving, and record no
            // undo step for it. The band and the toast still say the move did not land.
            _toasts?.Publish(ToastMessage.Error(StaleOrderMessage, StaleWriteTestId));
            return;
        }

        var rank = new Dictionary<Guid, int>();
        foreach (var entry in stored) rank.TryAdd(entry.Id, rank.Count);

        var placed = Rows.Where(row => row.Id is { } id && rank.ContainsKey(id)).ToList();
        var slots = placed.Select(row => Rows.IndexOf(row)).Order().ToList();
        var ordered = placed.OrderBy(row => rank[row.Id!.Value]).ToList();

        for (var i = 0; i < slots.Count; i++)
        {
            Rows[slots[i]] = ordered[i];
        }

        _persistedOrder = [.. ordered.Select(row => row.Id!.Value)];
        ForgetRowReadings();

        _toasts?.Publish(ToastMessage.Error(StaleOrderMessage, StaleWriteTestId));
    }

    /// <summary>
    /// The tick beside a row that has just been written, and the wait after which
    /// it goes away again.
    /// <para>
    /// Cancellable, because the state can be disposed inside that wait — the pane
    /// closed, the workspace moved — and a flash that came back regardless would
    /// re-render a screen that is gone. Same shape as the shared library's own
    /// timed feedback; see <c>Toast</c> and <c>CopyButton</c>.
    /// </para>
    /// </summary>
    private async void FlashSaved(EntryRow row)
    {
        row.JustSaved = true;
        Changed?.Invoke();

        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(FlashMilliseconds), _timeProvider, _untilDisposed);
        }
        catch (TaskCanceledException)
        {
            return;
        }

        row.JustSaved = false;
        Changed?.Invoke();
    }

    /// <summary>Moves the save-state band, and tells whoever is drawing it.</summary>
    /// <remarks>Rule: .devbook/design/accessibility.md#screen-reader--announcements. The equality
    /// guard also stops a redraw of the whole pane on every debounce flush; the settle is
    /// rescheduled before it, so a save landing on the same state still dwells.</remarks>
    private void SetSaveState(AppSaveState state)
    {
        var moved = SaveState != state;

        SaveState = state;

        // The settle is rescheduled either way, and that is the point of doing it
        // outside the guard. Two saves that both land on Saved without a Saving
        // between them — StartCopilotCliAsync is one such path — would otherwise
        // leave the second confirmation inheriting the tail of the first one's
        // dwell, so a save at 1.9s into the window would be put away 0.1s later.
        ScheduleSaveStateSettle(state);

        if (moved) Changed?.Invoke();
    }

    /// <summary>Puts "Saved" away again after a moment, so the band the shell shows on every
    /// route is quiet whenever nothing is happening. Only <see cref="AppSaveState.Saved"/>
    /// settles; an error stays until the next successful save.</summary>
    /// <remarks>Rule: .devbook/design/interaction-guidelines.md. Cancellable and tied to the
    /// lifetime token, as <see cref="FlashSaved"/> is, so a settle never re-renders a
    /// disposed window.</remarks>
    private void ScheduleSaveStateSettle(AppSaveState state)
    {
        _saveStateSettle?.Cancel();
        _saveStateSettle?.Dispose();
        _saveStateSettle = null;

        // Nothing new after disposal. The linked source would be born cancelled and
        // the wait would end immediately, so this is not a correctness fix — it is
        // that a state which has been handed back should not be scheduling work, and
        // a test run holding a thousand of them should not be paying for it either.
        if (_disposed) return;

        if (state is not AppSaveState.Saved) return;

        var settle = CancellationTokenSource.CreateLinkedTokenSource(_untilDisposed);
        _saveStateSettle = settle;

        _ = SettleSaveStateAsync(settle.Token);
    }

    private async Task SettleSaveStateAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(SavedDwellMilliseconds), _timeProvider, token);
        }
        catch (TaskCanceledException)
        {
            return;
        }

        // Straight to the field rather than back through SetSaveState: that would
        // schedule a settle for the settle, and Idle has nothing to settle into.
        SaveState = AppSaveState.Idle;
        Changed?.Invoke();
    }

    private static void RefreshRowFromEntry(EntryRow row, TaskView entry, bool rewriteText)
    {
        row.Type = entry.Type;
        row.Priority = entry.Priority;
        row.Status = entry.Status;
        row.CompletedOn = entry.CompletedOn;
        row.Area = entry.Area;
        row.Tags = entry.Tags;
        row.SubItemCount = entry.TotalSubItems;
        row.CompletedSubItemCount = entry.CompletedSubItems;
        row.IssueLink = TasksIssues.FindLink(entry);
        row.PullRequestLinks = EntryLinks.PullRequests(entry);
        row.PullRequestProjections = EntryLinks.PullRequestProjections(entry);
        row.SessionLinks = EntryLinks.Sessions(entry);
        row.DevbookReferences = entry.DevbookReferences;
        row.PlannedHours = entry.PlannedHours;
        row.CreatedAt = entry.CreatedAt;
        row.ImportPlanId = entry.ImportPlanId;
        row.SourceRef = entry.SourceRef;

        // Re-derive the canonical text from the just-saved entry so the editor
        // reflects any graceful corrections (e.g. an unknown status token that
        // was ignored). Only ever on flush — rewriting text under a live caret
        // would fight the person typing.
        if (rewriteText)
        {
            row.RawText = EntryTextParser.ToRawText(entry);
        }
    }

    /// <summary>How often the workspace folder moved, so a read of the list that a move
    /// overtook is told from one of the current folder.</summary>
    private int _folderMoves;

    /// <summary>Reads the list and replaces the rows, unless the workspace folder moved
    /// while it was read.</summary>
    private async Task ReloadRowsAsync()
    {
        var folder = Volatile.Read(ref _folderMoves);

        // Whatever a save was waiting to show is about to be on screen, whoever
        // asked for the reload and for whatever reason.
        _spawnedOccurrencePending = false;

        // Cleared before the read rather than after it, so a write landing while
        // the list is being read sets it again instead of being forgotten.
        _storeMayBeAhead = false;

        // The plan's tags travel with the reload, so the picker offers planned work
        // the moment the list it sits in refreshes rather than a beat behind it.
        var tags = await _roadmapTags.TagsInUseAsync();
        var plansOnMyDay = await _roadmapTags.PlansOnMyDayAsync();
        var entries = await _tasks.List.Handle(new ListTasks.Query());

        if (folder != Volatile.Read(ref _folderMoves)) return;

        RoadmapTags = tags;
        PlansOnMyDay = plansOnMyDay;

        var rows = new List<EntryRow>();
        var previous = Rows.Where(r => r.Id is not null).DistinctBy(r => r.Id).ToDictionary(r => r.Id!.Value);

        foreach (var entry in entries)
        {
            _entries[entry.Id] = entry;

            previous.TryGetValue(entry.Id, out var before);

            // The same entry keeps its Key. Everything drawn for a row is keyed on
            // it, so a fresh one per reload made every write from elsewhere — an
            // agent working through the MCP server, above all — take the open
            // entry's steps down and mount them again, which on screen is the entry
            // closing and opening under the reader.
            var row = before is null ? new EntryRow { Id = entry.Id } : new EntryRow { Id = entry.Id, Key = before.Key };
            RefreshRowFromEntry(row, entry, rewriteText: true);
            if (before is not null) CarryGitHubRead(before, row);
            RestoreRememberedOutcomes(row);
            rows.Add(row);
        }

        Rows = rows;
        _persistedOrder = [.. rows.Select(row => row.Id!.Value)];

        ApplyFilter();
    }

    /// <summary>Puts what the last GitHub read found back on the row that replaces
    /// <paramref name="before"/>, so a reload the reader never sees (an agent's write, a
    /// sync pull) does not turn a merged pull request back into an unread one. Only what
    /// still applies: the snapshot while the entry names the same issue, and the states
    /// of the pull requests it still records.</summary>
    private static void CarryGitHubRead(EntryRow before, EntryRow after)
    {
        if (before.IssueLink is not null && before.IssueLink == after.IssueLink) after.Snapshot = before.Snapshot;

        // A read still out on the row keeps the one replacing it busy, so its Refresh
        // or merge act cannot start a second read beside it; the read that set it lets
        // the row on screen go when it ends (LiveRow).
        after.GitHubBusy = before.GitHubBusy;

        var recorded = after.PullRequestLinks.ToHashSet();
        after.PullRequestStates = before.PullRequestStates
            .Where(read => recorded.Contains(read.Key))
            .ToDictionary(read => read.Key, read => read.Value);
        after.PullRequestStatuses = before.PullRequestStatuses
            .Where(read => recorded.Contains(read.Key))
            .ToDictionary(read => read.Key, read => read.Value);
    }

    /// <summary>Draws a recorded pull request's merge on a row that has no read of it yet, from
    /// what Repositories keeps, so the list opens with its merged links coloured before
    /// GitHub is asked, and offline too. Only the merge: a restored link draws no checks
    /// mark and offers no merge until it is read. A read already on the row wins.</summary>
    /// <remarks>Decision: local ADR 0102 §10. A restored merge counts as acted on only for the
    /// entries <see cref="SettleMerge"/> settled; any other is owed the move
    /// (.devbook/domain/work/requirements.task.md#requirement-a-merge-moves-a-prompt-entry-to-done-once).</remarks>
    private void RestoreRememberedOutcomes(EntryRow row)
    {
        if (row.PullRequestLinks.Count == 0) return;

        var unread = row.PullRequestLinks.Where(pr => !row.PullRequestStates.ContainsKey(pr)).ToList();
        if (unread.Count == 0) return;

        if (_pullRequestStates is null) return;

        var kept = _pullRequestStates.Kept([.. unread.Select(Key)]);
        if (kept.Count == 0) return;

        Dictionary<EntryPullRequestLink, LinkedPullRequestState>? states = null;

        foreach (var pr in unread)
        {
            if (!kept.TryGetValue(Key(pr), out var known) || known.State != LinkedPullRequestState.Merged) continue;

            states ??= new Dictionary<EntryPullRequestLink, LinkedPullRequestState>(row.PullRequestStates);
            states[pr] = LinkedPullRequestState.Merged;

            // Drawn merged either way; acted on only per entry. One whose finish was
            // never settled — the move still owed when the app quit, or the pull request
            // recorded on it after the merge — is owed it now.
            if (row.Id is { } id) OweFinish(id, pr, known.BaseRefName, known.DefaultBranch);
        }

        if (states is not null) row.PullRequestStates = states;
    }

    /// <summary>What <see cref="_finishMemory"/> holds, read from it once — the first
    /// load — and kept up to date by <see cref="SettleMerge"/> after that, so a reload,
    /// which an agent's every write sets off, reads no file.</summary>
    private Dictionary<(string Repository, int Number), HashSet<Guid>> SettledFinishes()
    {
        if (_settledFinishes is not null) return _settledFinishes;

        var read = new Dictionary<(string Repository, int Number), HashSet<Guid>>();
        if (_finishMemory is not null)
        {
            foreach (var finish in _finishMemory.ReadAll())
            {
                var key = FinishKey(finish.Repository, finish.Number);
                if (!read.TryGetValue(key, out var entries)) read[key] = entries = [];
                entries.UnionWith(finish.SettledEntries);
            }
        }

        return _settledFinishes = read;
    }

    /// <summary>Whether the merge of <paramref name="pr"/> is settled for <paramref name="entry"/>.</summary>
    private bool IsFinishSettled(Guid entry, EntryPullRequestLink pr) =>
        SettledFinishes().TryGetValue(FinishKey(pr.Repository, pr.Number), out var entries) && entries.Contains(entry);

    /// <summary>
    /// Records that a merge's finish is settled for one entry — moved to Done, or found
    /// to be one the merge does not finish — so a restart owes that entry nothing.
    /// Written only once the move has landed, never with the merge itself: a move still
    /// owed when the app quits, or one whose save failed, stays owed on the next launch.
    /// </summary>
    private void SettleMerge(Guid entry, EntryPullRequestLink pr)
    {
        if (_finishMemory is null) return;

        var settled = SettledFinishes();
        var key = FinishKey(pr.Repository, pr.Number);
        if (!settled.TryGetValue(key, out var entries)) settled[key] = entries = [];
        if (!entries.Add(entry)) return;

        _finishMemory.Settle(pr.Repository, pr.Number, entry);
    }

    /// <summary>GitHub compares owner and name without regard to case, so the finish
    /// memory does too.</summary>
    private static (string Repository, int Number) FinishKey(string repository, int number) =>
        (repository.Trim().ToLowerInvariant(), number);

    private void ApplyFilter()
    {
        // Every caller has just changed what the rows say. Dropping what is
        // built over the rows here as well means its freshness does not rest on a
        // Changed following each of them.
        ForgetRowReadings();
        _readyTaskIds = ReadyTaskIds();

        IEnumerable<EntryRow> rows = Rows;

        // Before every scope: a task filed only under an archived repository is out of
        // view while show archived is off, whatever the chips hold (local ADR 0102).
        if (!ShowArchivedRepositories)
        {
            rows = rows.Where(row => !RowHiddenWithArchivedRepository(row));
        }

        // The scope is pruned before the rows are filtered by it, never after: turning
        // show archived off, or a repository removed or archived in Settings, can empty
        // it, and rows filtered by the stale scope would sit under chips that say every
        // repository until the next filter change.
        ForgetStaleRepositoryScope();

        if (_selectedRepositoryAliases.Count > 0)
        {
            rows = rows.Where(RowInRepositoryScope);
        }

        var repositoryScopedRows = rows.ToList();
        ScopedRows = repositoryScopedRows;
        rows = repositoryScopedRows;

        // My Day narrows what the repository scope and status have already left in
        // view rather than replacing either: it is a decision about today taken on
        // top of wherever the reader is looking, so all three compose. In My Day by
        // the one rule, so a task carried over with Clear My Day overnight off is in.
        if (MyDayOn is { } myDay)
        {
            rows = rows.Where(x => IsInMyDay(x, myDay));
        }

        // And the "ready in a plan" scope, on the same terms again.
        if (ReadyInPlanOnly)
        {
            rows = rows.Where(IsReadyInPlan);
        }

        // And the rail's Now, across plans, on the same terms again.
        if (NowAcrossPlansOnly)
        {
            rows = rows.Where(IsInPlanSession);
        }

        // And the rail's Without plan, on the same terms again (local ADR 0097 §13).
        if (WithoutPlanOnly)
        {
            rows = rows.Where(IsOpenUnplanned);
        }

        // And the Waiting slice, on the same terms again.
        if (WaitingForOnly)
        {
            rows = rows.Where(IsWaitingForSomeone);
        }

        // And the list bar's In the queue, on the same terms again.
        if (_isQueued is { } isQueued)
        {
            rows = rows.Where(isQueued);
        }

        // And the one entry a session queue item was selected for.
        if (QueueFocusEntry is { } focusedEntry)
        {
            rows = rows.Where(row => row.Id == focusedEntry);
        }

        // And the Next actions slice, then the area it is narrowed to: its area
        // chips are built from what the slice holds, so a chip never offers an area
        // that could only empty the list.
        if (NextActionsOnly)
        {
            var sliceRows = rows.Where(IsNextAction).ToList();
            RebuildAreaFilters(sliceRows);
            rows = sliceRows;
            if (SelectedArea is { } area)
            {
                rows = rows.Where(row => IsInArea(row, area));
            }
        }
        else
        {
            AreaFilters = [];
        }

        // And where a task came from: the same terms again.
        RebuildSourceFilters();
        if (SelectedSource is { } source)
        {
            rows = rows.Where(row => IsFromSource(row, source));
        }

        // And the task type, on the same terms again.
        var typeScopedRows = rows.ToList();
        RebuildTypeFilters(typeScopedRows);
        rows = typeScopedRows;
        if (SelectedType is { } type)
        {
            rows = rows.Where(row => row.PreviewType == type);
        }

        // The tag bar is built from what every scope left in view, not the
        // repository scope alone: a tag whose entries a scope took out is a chip
        // that could only ever empty the list. Status and the tags themselves come
        // after, and stay out of it — see RebuildTagFilters.
        var scopedRows = rows.ToList();
        RebuildTagFilters(scopedRows);
        rows = scopedRows;

        if (!StatusFilterSuspended && !string.IsNullOrWhiteSpace(SelectedStatusFilterWire))
        {
            rows = rows.Where(x => MatchesStatusWire(x, SelectedStatusFilterWire));
        }

        // Tags narrow inside the scope the same way status does, and compose with
        // both. An entry wears any number of them, so this asks whether the row
        // carries one of the selected tags rather than whether it *is* one of them —
        // which is the whole difference between a tag and a status.
        //
        // A union across the selection, and it cannot be much else: the rows wearing
        // both of two tags is a question about one row, while the rows wearing
        // either is the question the bar is asking — where work is filed. It also
        // makes every press strictly widening, so a reader adding a chip never
        // watches the list shrink under them.
        if (_selectedTags.Count > 0)
        {
            rows = rows.Where(MatchesSelectedTags);
        }

        // A row being written right now always stays put, even if what was just
        // typed fails the filter — having an entry disappear
        // mid-sentence is never what someone meant.
        //
        // And so does an unsaved draft the pane is open on (see NewRow): it cannot be
        // left to the filter — it is not in the store, so a filter that dropped it
        // would not be hiding an entry, it would be losing one. Only while it is
        // unsaved: once it exists, it is an entry like any other and the rule below
        // applies to it.
        //
        // Every row kept comes out of Rows, so walking Rows once and taking each
        // kept row the first time it appears is the list order — the same answer
        // ordering by Rows.IndexOf gave, without a linear search per row.
        var kept = new HashSet<EntryRow>(rows, ReferenceEqualityComparer.Instance);
        foreach (var row in Rows)
        {
            if (ReferenceEquals(row, EditingRow) || (ReferenceEquals(row, SelectedRow) && !row.IsPersisted)) kept.Add(row);
        }

        var filtered = new List<EntryRow>(kept.Count);
        foreach (var row in Rows)
        {
            if (kept.Remove(row)) filtered.Add(row);
        }

        // The Waiting slice reads soonest follow-up first and undated last. A stable
        // sort over the list order, so rank still decides within one day and among
        // the undated.
        if (WaitingForOnly)
        {
            filtered = [.. filtered.OrderBy(WaitingForSortKey)];
        }

        // The Next actions slice reads by context, in name order, then the tasks
        // with no context. A stable sort again, so rank decides within a group.
        if (NextActionsOnly)
        {
            filtered = InNextActionGroupOrder(filtered);
        }

        FilteredRows = filtered;

        // Selection follows the list, which is the only way the pane beside it can
        // be about something. Deleting an entry already closed the pane; changing
        // the repository, the area, the status or My Day must too, or a reader who
        // narrows the list to nothing is left reading a panel for an entry the
        // list does not contain — a detail pane open beside "Nothing here yet."
        // Filtered out is the same fact as gone as far as this half of the split is
        // concerned, so it is answered in the same place.
        //
        // Asked of the row's id rather than of the object, which is the whole of
        // the reported pane that closes itself a moment after a press. A reload
        // builds a new EntryRow for every entry, so an entry sitting perfectly in
        // view was suddenly no row in this list. Pressing a reading writes the
        // `view:` token, a write moves the store's timestamp, and the next check
        // for another machine's edits read this list's own save back as somebody
        // else's and started over — so the reader lost the entry they were reading
        // by looking at it. Re-found as the instance the list is drawing now; only
        // gone when nothing in view is named that, which is what deleting an entry
        // and filtering it out both are.
        if (SelectedRow is { } selected && !FilteredRows.Any(row => ReferenceEquals(row, selected)))
        {
            SelectedRow = FilteredRows.FirstOrDefault(
                row => string.Equals(row.TaskId, selected.TaskId, StringComparison.Ordinal));
        }

        // And so does the picked set, for the same reason and by the same rule. A
        // selection holding rows nobody can see would apply the next field change
        // to work the reader has lost track of — which is worse than the open
        // pane this closes above, because that one at least stays on screen.
        if (_selection.Count > 0)
        {
            var visible = FilteredRows.Select(row => row.TaskId).ToHashSet(StringComparer.Ordinal);
            _selection.RemoveWhere(id => !visible.Contains(id));
        }
    }

    /// <summary>A row is in the repository scope when the Brain is scoped and the row
    /// resolves to no configured repository, or when it belongs to a scoped
    /// repository. Asked as "resolves to no configured repository" rather than
    /// "carries no <c>`repo:`</c> token", because that is the question the row itself
    /// answers: a token naming something that is not configured shows no repository
    /// on the row, so the reader who filed it under the Brain is right.</summary>
    private bool RowInRepositoryScope(EntryRow row) =>
        (BrainInScope && RepositoryFor(row) is null) || RowBelongsToSelectedRepository(row);

    /// <summary>A row is in the scope when one of its targets names a scoped
    /// repository. Any rather than the first, because an entry that targets two
    /// repositories belongs to both scopes — hiding it from one would be the scope
    /// disagreeing with the entry's own text.</summary>
    private bool RowBelongsToSelectedRepository(EntryRow row) =>
        row.PreviewRepoIds.Any(target =>
            _gitHub.ResolveRepository(target) is { } repository
            && _selectedRepositoryAliases.Contains(repository.Alias, StringComparer.Ordinal));

    /// <summary>Drops from the repository scope each repository that is gone from settings,
    /// or archived while show archived is off, keeping the others and the Brain
    /// (<see cref="BrainScope.Value"/>), which names no repository. A relabelled repository
    /// stays under the alias it now answers to; two merged ones leave the kept one once.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-the-repository-scope-is-remembered-on-this-device
    /// (local ADR 0102 §2, local ADR 0102). Applied at the next filter rather than on a
    /// registry event; the shell writes <see cref="FollowedRepositoryAliases"/> meanwhile.</remarks>
    private void ForgetStaleRepositoryScope() =>
        ReplaceRepositoryScope(FollowedRepositoryScope(_selectedRepositoryAliases));

    /// <summary>The ids of every row that is open and waiting on nothing, derived over the
    /// whole store by <see cref="TaskChain.Resolve"/>, so the chip and the row's
    /// "Waiting for" line cannot disagree.</summary>
    /// <remarks>Term: .devbook/domain/work/domain.task.md#readiness</remarks>
    private HashSet<string> ReadyTaskIds()
    {
        // Built here rather than read through DependencyIndex: the one caller,
        // ApplyFilter, has just dropped the cached index, and the Changed that
        // follows the mutation drops it again — so storing this build in the
        // cache would buy no later read anything.
        var rows = Rows;
        var dependencies = new DependencyResolution.CandidateIndex(DependencyCandidates(rows));
        var tasks = rows
            .Select(row => new TaskRow(
                row.TaskId,
                string.Empty,
                Done: IsFinished(row),
                DependsOn: ResolvedDependsOn(row, dependencies)))
            .ToList();

        return TaskChain.Resolve(tasks)
            .Where(status => status.Readiness is TaskReadiness.Ready)
            .Select(status => status.Id)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The plan <see cref="ShowPlan"/> asked for, held on the bar while it is
    /// still pressed; null once the reader lets go of it or presses another plan. While
    /// held, its chip lists what the roadmap gathers under the item rather than only
    /// what wears this spelling — see <see cref="InShownPlan"/>.</summary>
    private string? _shownPlan;

    /// <summary>The task the roadmap item behind <see cref="_shownPlan"/> links, listed
    /// under the plan whether or not it carries the tag. Held and let go with it, never
    /// apart: a chip the reader pressed themselves knows no linked task.</summary>
    private Guid? _shownPlanTask;

    private void LetGoOfShownPlan()
    {
        _shownPlan = null;
        _shownPlanTask = null;
    }

    /// <summary>Whether the plan <see cref="ShowPlan"/> holds gathers <paramref name="row"/>, by
    /// the roadmap's rule rather than the chip's: the item's linked task, or any tag that
    /// is the slug with or without its <c>+</c> (<see cref="PlanTagMatch.Carries"/>). A
    /// person tag spelling the slug is not it.</summary>
    /// <remarks>Term: .devbook/domain/work/domain.plan.md#roadmap-tag. The list, the held chip's
    /// count and <see cref="Reveal"/> all ask this one question, so they cannot disagree.</remarks>
    private bool InShownPlan(EntryRow row) =>
        _shownPlan is { } shown
        && ((_shownPlanTask is { } linked && row.Id == linked)
            || row.PreviewTags.Any(tag => PlanTagMatch.Carries(tag, shown[1..])));

    /// <summary>The chip for the plan <see cref="ShowPlan"/> holds, counted by what it
    /// gathers rather than by who wears its spelling — the bare slug and the linked task
    /// are under it as the <c>+</c> is, so a plan whose work wears only those does not
    /// read "0" over a list of it. Open and finished split as on every other chip, so a
    /// finished plan's chip is not "0" over a list of its finished tasks either.</summary>
    private TagFilterOption ShownPlanChip(string plan, IReadOnlyList<EntryRow> scopedRows)
    {
        var gathered = scopedRows.Where(InShownPlan).ToList();

        return new(
            TagText.Display(plan),
            plan,
            gathered.Count(row => !IsFinished(row)),
            gathered.Count(IsFinished));
    }

    /// <summary>
    /// A plan chip counted over the whole plan: every entry the repository scope leaves in
    /// view (<see cref="ScopedRows"/>), whatever slice — My Day, Now across plans, Waiting,
    /// a type or a source — narrowed the bar. The Plans rail's <c>done/total</c> and
    /// progress line read this, so a plan reads the same in every rail selection, as its
    /// run state already does; the chip on the bar keeps counting what the slice left
    /// (local ADR 0097 §13). The plan <see cref="ShowPlan"/> holds is counted by what it
    /// gathers, as its chip is. Any other option comes back as it is.
    /// </summary>
    public TagFilterOption WholePlanChip(TagFilterOption option)
    {
        ArgumentNullException.ThrowIfNull(option);

        if (TagText.Kind(option.Value) is not TagKind.Plan) return option;

        if (_shownPlan is { } shown && string.Equals(shown, option.Value, StringComparison.OrdinalIgnoreCase))
        {
            return ShownPlanChip(shown, ScopedRows) with { Label = option.Label };
        }

        var open = 0;
        var finished = 0;

        foreach (var row in ScopedRows)
        {
            if (!row.PreviewTags.Contains(option.Value, StringComparer.OrdinalIgnoreCase)) continue;

            if (IsFinished(row)) finished++;
            else open++;
        }

        return option with { OpenCount = open, CompletedCount = finished };
    }

    /// <summary>The Plans rail's plans, as chips counted over the whole plan
    /// (<see cref="WholePlanChip"/>): every plan with a live entry in
    /// <see cref="ScopedRows"/>, whatever slice narrows the list. By name — a
    /// pressed plan keeps its place — with the held plan kept while nothing open carries it.</summary>
    /// <remarks>Not off <see cref="TagFilters"/>, built after the slices: My Day would empty
    /// the rail and leave nothing to press (local ADR 0097 §13).</remarks>
    public IReadOnlyList<TagFilterOption> RailPlanChips()
    {
        var tags = ScopedRows
            .Where(row => !IsFinished(row))
            .SelectMany(row => row.PreviewTags)
            .Where(tag => TagText.Kind(tag) is TagKind.Plan)
            .Concat(_shownPlan is { } held ? [held] : [])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(tag => tag, StringComparer.Ordinal);

        return [.. tags.Select(tag => WholePlanChip(new TagFilterOption(TagText.Display(tag), tag, 0, 0)))];
    }

    /// <summary>Rebuilds <see cref="TagFilters"/> from the tags <paramref name="scopedRows"/> wear on
    /// their metadata line, title or body, and lets go of a pressed tag that has lost its chip. Empty
    /// when no open row wears a tag, so the bar draws no group.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-a-tag-chip-is-offered-while-open-work-wears-the-tag</remarks>
    private void RebuildTagFilters(IReadOnlyList<EntryRow> scopedRows)
    {
        // Held only while it is still pressed: a widening that cleared the selection
        // let go of it as surely as a press would.
        if (_shownPlan is not null && !_selectedTags.Contains(_shownPlan)) LetGoOfShownPlan();

        var live = scopedRows.Where(row => !IsFinished(row)).ToList();

        // What the bar is allowed to name. Built from the live rows, then read to
        // pick which groups survive below — a tag with no live entry has no chip,
        // however many finished ones wear it.
        var offered = live
            .SelectMany(row => row.PreviewTags)
            .Where(tag => !string.IsNullOrEmpty(tag))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (offered.Count == 0)
        {
            if (_shownPlan is { } held)
            {
                TagFilters = [ShownPlanChip(held, scopedRows)];
                _selectedTags.RemoveWhere(tag => !string.Equals(tag, held, StringComparison.OrdinalIgnoreCase));
                return;
            }

            TagFilters = [];
            _selectedTags.Clear();
            return;
        }

        // Grouped over the full scope and split by finished-or-not inside each
        // group, so one pass yields both halves of the count. The ordering is the
        // bar's: ordinal, which puts the sigilled kinds before the bare general tags.
        var used = scopedRows
            .SelectMany(row => row.PreviewTags.Select(tag => (Tag: tag, Finished: IsFinished(row))))
            .Where(wearing => offered.Contains(wearing.Tag))
            .GroupBy(wearing => wearing.Tag, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .ToList();

        // No "All" of its own. The bar already carries one, in the status group,
        // and a second would be the duplicate the reader wrote in about — so the
        // group starts empty and "all of them" is the state it is in with nothing
        // pressed.
        var options = new List<TagFilterOption>();

        foreach (var group in used)
        {
            // Counted per tag rather than per row: a row wearing two tags is under
            // both of them, so the counts sum past the row count on purpose. Each one
            // answers "how much is still to do over there", which is the only
            // question a chip's face is asked — see ScopedRows.
            options.Add(new TagFilterOption(
                TagText.Display(group.Key),
                group.Key,
                group.Count(wearing => !wearing.Finished),
                group.Count(wearing => wearing.Finished)));
        }

        // "No plan" leads the group, so however many plans follow it the one-row
        // strip never clips it — unless a plan is pressed, which takes the lead below.
        // It earns its place off both halves: a live entry in some plan, or there is
        // nothing to exclude, and a live entry in none, or pressing it would empty the
        // list.
        var unplanned = scopedRows.Where(row => !HasPlan(row)).ToList();

        if (live.Any(HasPlan) && unplanned.Any(row => !IsFinished(row)))
        {
            options.Insert(0, new TagFilterOption(
                "No plan",
                NoPlanTag,
                unplanned.Count(row => !IsFinished(row)),
                unplanned.Count(IsFinished)));
        }

        // "Untagged" is a chip like any other and earns its place the same way, off a
        // live entry carrying no tag — and splits its count the same way once it does.
        var untagged = scopedRows.Where(row => row.PreviewTags.Count == 0).ToList();

        if (untagged.Any(row => !IsFinished(row)))
        {
            options.Add(new TagFilterOption(
                "Untagged",
                UntaggedTag,
                untagged.Count(row => !IsFinished(row)),
                untagged.Count(IsFinished)));
        }

        // A plan the reader asked to see leads the strip, ahead of "No plan" too: the
        // strip is one row and clips whole chips off its end, and with every repository
        // in scope it has room for one chip. This is the one that says why the list is
        // short and the one press that lets go of it, so it takes that room; "No plan"
        // is a filter not in use and waits behind More. Wherever its name sorts, it is
        // moved up — and while nothing open carries it, it is held there, pressed at 0,
        // rather than being let go below with no chip to say why the list it asked for
        // is not the list on screen. Counted by what the plan gathers rather than by who
        // wears its spelling, so the number on it is the list under it.
        //
        // A plan the reader pressed on the bar leads as well, for the same reason and
        // one more: TasksPane fuses the pressed plan with its copy, so a pressed plan
        // left mid-strip would take the copy behind More with it. At the front it is
        // the one chip whose width components.js reserves. The chip moves away from
        // the pointer that pressed it, and TasksPane hands the focus back to it. Moved,
        // not held: it is still counted as any chip is, and it leaves the bar like one
        // once nothing carries it.
        if (_shownPlan is { } shown)
        {
            var at = options.FindIndex(option => string.Equals(option.Value, shown, StringComparison.OrdinalIgnoreCase));

            if (at >= 0) options.RemoveAt(at);

            options.Insert(0, ShownPlanChip(shown, scopedRows));
        }
        else if (SelectedPlan is { } pressed)
        {
            var at = options.FindIndex(option => string.Equals(option.Value, pressed, StringComparison.OrdinalIgnoreCase));

            if (at > 0)
            {
                var chip = options[at];
                options.RemoveAt(at);
                options.Insert(0, chip);
            }
        }

        TagFilters = options;

        // A tag leaves the bar when the last entry wearing it drops it — or finishes
        // it, which is the same event as far as the bar is concerned. Either way the
        // selection cannot keep a tag that has left the chips — and only that
        // one: the rest of what the reader asked for is still on the bar and still
        // answerable.
        var remaining = options.Select(o => o.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);

        _selectedTags.RemoveWhere(tag => !remaining.Contains(tag));
    }

    /// <summary>Finished means ticked off, or a Done or Archived status with no
    /// completion date (<see cref="EntryRow.IsPreviewFinished"/>) — one answer with
    /// <see cref="PlanEntryState.For"/>, so a plan's sections, its rail and its chain
    /// do not count the same entry two ways. Off the preview rather than the stored
    /// text, the same reader the status filter uses, so a token just typed into
    /// the editor counts before it is saved.</summary>
    private static bool IsFinished(EntryRow row) => row.IsPreviewFinished;

    private static bool HasPlan(EntryRow row) =>
        row.PreviewTags.Any(tag => TagText.Kind(tag) is TagKind.Plan);

    /// <summary>The union the tag group asks for: a row wearing any pressed tag, or
    /// matching a pressed sentinel, or gathered by the plan <see cref="ShowPlan"/> holds
    /// (<see cref="InShownPlan"/>).</summary>
    private bool MatchesSelectedTags(EntryRow row) =>
        (row.PreviewTags.Count == 0 && _selectedTags.Contains(UntaggedTag))
        || (_selectedTags.Contains(NoPlanTag) && !HasPlan(row))
        || row.PreviewTags.Any(_selectedTags.Contains)
        || InShownPlan(row);

    private static bool MatchesStatusWire(EntryRow row, string wire) =>
        StatusWire(row.PreviewStatus) == wire;

    private static string StatusWire(EntryStatus status) => status switch
    {
        EntryStatus.Draft => "draft",
        EntryStatus.Ready => "ready",
        EntryStatus.InProgress => "in_progress",
        EntryStatus.Done => "done",
        EntryStatus.Archived => "archived",
        _ => status.ToString().ToLowerInvariant()
    };
}

/// <summary>Where the caret is owed, for a control that does not exist until the next
/// render draws it.</summary>
/// <remarks>Two intents rather than one "focus pending" flag: where the hatch and a new
/// entry's title overlap, a single flag would leave the consumer guessing which it was.</remarks>
public enum PendingCaret
{
    /// <summary>Nothing is owed the caret; leave it where the reader put it.</summary>
    None,

    /// <summary>The raw-markdown hatch has just opened and wants the caret in its
    /// textarea — otherwise Ctrl+Shift+M reveals the source and leaves the focus on
    /// the pane, so reaching it costs a click anyway.</summary>
    RawMarkdown,

    /// <summary>A brand-new entry has just been added and wants the caret in its
    /// title field, which is the one thing it cannot be saved without.</summary>
    EntryTitle
}

public sealed record StatusFilterOption(string Label, string Wire);

/// <summary>One entry in the tag filter. <paramref name="Label"/> carries the
/// sigil the tag reads with everywhere else on the screen — a hash for a general
/// tag, and for a person or a plan tag the <c>@</c> or <c>+</c> that is already
/// part of the value; <paramref name="Value"/> is the lower-cased tag exactly as
/// the parser stores it, and its kind is read off it with <c>TagText.Kind</c>.
/// <paramref name="OpenCount"/> is the chip's face: entries wearing the tag still to do;
/// <paramref name="CompletedCount"/> the finished ones, for the tooltip. Both are
/// occurrence counts that do not move when another chip is pressed.</summary>
public sealed record TagFilterOption(string Label, string Value, int OpenCount, int CompletedCount);

/// <summary>One thing the app read out of an entry's meta line. <paramref
/// name="Explicit"/> distinguishes what was actually typed from what is merely
/// the current value, so the hint can show a default without claiming it was
/// asked for.</summary>
public sealed record MetaReading(string Kind, string Value, bool Explicit, string? Note = null);

/// <summary>One chip of the Source filter: the value it sets, the name it shows,
/// and its tasks split the way a <see cref="TagFilterOption"/>'s are — the open ones
/// on the face, the ticked-off ones in the tooltip.</summary>
public sealed record SourceFilterOption(string Value, string Label, int OpenCount, int CompletedCount);

/// <summary>One chip of the type filter: the task type, its label, and the rows in
/// scope of it split the way a <see cref="TagFilterOption"/>'s are — the open ones on
/// the face, the ticked-off ones in the tooltip.</summary>
public sealed record TypeFilterOption(EntryType Value, string Label, int OpenCount, int CompletedCount);

/// <summary>One area chip of the Next actions slice: the area as stored, or
/// <see cref="TasksDesktopState.NoArea"/>, what the chip says, and how many of the
/// slice's tasks it holds.</summary>
public sealed record AreaFilterOption(string Value, string Label, int Count);

/// <summary>A row in the quick-edit list. <see cref="Key"/> is a stable
/// client-side identity used for <c>@key</c> and debounce tracking, independent
/// of <see cref="Id"/> which is null until the row is first saved.
/// <see cref="RawText"/> is the single source of truth the user types into —
/// there is no separate title/type/status/tags field anywhere, and the rendered
/// form shown when the row is not focused is derived from it.</summary>
public sealed class EntryRow
{
    private string? _renderedFrom;
    private IReadOnlyList<MdBlock> _blocks = [];
    private IReadOnlyList<MdBlock> _bodyBlocks = [];
    private IReadOnlyList<MdSubItem> _subItems = [];
    private EntryTextParser.ParsedEntry? _parsed;

    public Guid Key { get; init; } = Guid.NewGuid();

    public Guid? Id
    {
        get => _id;
        set
        {
            _id = value;
            _idText = value?.ToString();
            Interlocked.Increment(ref _edits);
        }
    }

    private Guid? _id;

    private string? _idText;

    private string? _keyText;

    /// <summary>How a list names this row: its stored id once it has one, and its
    /// per-instance key until then.</summary>
    /// <remarks>One answer for the list's rows, the pane's selection and the picked set; the
    /// stored id first because it survives a reload, so a persisted row stays picked.</remarks>
    public string TaskId => _idText ?? (_keyText ??= Key.ToString());

    public string RawText
    {
        get => _rawText;
        set
        {
            _rawText = value;
            Interlocked.Increment(ref _edits);
        }
    }

    private string _rawText = string.Empty;

    /// <summary>Moved by every write to <see cref="RawText"/>, <see cref="Id"/>
    /// or <see cref="ImportPlanId"/> on any row — the fields the dependency
    /// resolver reads. Shared rather than per row so a list can tell whether any
    /// of its rows changed without visiting each one; a write to a row in another
    /// list only costs that list one rebuild.</summary>
    internal static int EditStamp => Volatile.Read(ref _edits);

    private static int _edits;

    /// <summary>Whether the last save of this row was refused for being a
    /// <c>plan</c> entry. Held so the toast is raised on the way into that state
    /// and not once per keystroke while the text sits there unchanged.</summary>
    public bool PlanRefused { get; set; }

    /// <summary>What the row says beside the editor after its last save was refused
    /// as stale and the entry reloaded, or null. Cleared by the next save that lands;
    /// also what keeps the toast to one per refusal rather than one per keystroke.</summary>
    public string? StaleWriteNotice { get; set; }

    public EntryType Type { get; set; } = EntryType.Task;

    public Priority Priority { get; set; } = Priority.Medium;

    public EntryStatus Status { get; set; } = EntryStatus.Draft;

    /// <summary>The day the entry was ticked off as the store last had it, or
    /// null. The stored half of <see cref="PreviewCompletedOn"/>, kept so a save
    /// can tell a tick already typed into the text from one already saved.</summary>
    public DateOnly? CompletedOn { get; set; }

    /// <summary>Free-form area the entry is filed under, or null for unfiled.</summary>
    public string? Area { get; set; }

    public IReadOnlyList<string> Tags { get; set; } = [];

    public int SubItemCount { get; set; }

    public int CompletedSubItemCount { get; set; }

    /// <summary>The GitHub issue this entry was pushed to, or null. Persisted on
    /// the entry as a <c>ProjectionRef</c>, so it survives a restart.</summary>
    public GitHubIssueLink? IssueLink { get; set; }

    /// <summary>The pull requests work on this entry opened. Persisted as
    /// projections, like <see cref="IssueLink"/>.</summary>
    public IReadOnlyList<EntryPullRequestLink> PullRequestLinks { get; set; } = [];

    /// <summary>The same projections as stored, each once, including those
    /// <see cref="PullRequestLinks"/> leaves out because it cannot draw them. What the Goals
    /// view reads a task's links from, so a row agrees with the goal's bar.</summary>
    public IReadOnlyList<EntryPullRequestProjection> PullRequestProjections { get; set; } = [];

    /// <summary>The AI sessions that worked on this entry. Persisted as
    /// projections, like <see cref="IssueLink"/>.</summary>
    public IReadOnlyList<EntrySessionLink> SessionLinks { get; set; } = [];

    /// <summary>The Devbook pages and chapters the entry points at, as stored —
    /// <c>path</c> or <c>path#anchor</c>, in order. The entry's own field and never
    /// a token in its text, so it is read off the entry like <see cref="CreatedAt"/>
    /// and written only through <see cref="TasksDesktopState.SetDevbookReferencesAsync"/>.</summary>
    public IReadOnlyList<string> DevbookReferences { get; set; } = [];

    /// <summary>The hours set aside for the entry on given days — the Calendar's planned
    /// hours — one block a day, in date order. The entry's own field and never a token
    /// in its text, read off the entry as <see cref="DevbookReferences"/> are and written
    /// only through <see cref="TasksDesktopState.SetPlannedHoursAsync"/>.</summary>
    public IReadOnlyList<PlannedHoursDto> PlannedHours { get; set; } = [];

    /// <summary>Why the last change to <see cref="PlannedHours"/> was refused, in words
    /// fit to read, or null. Cleared by the next one that lands.</summary>
    public string? PlannedHoursError { get; set; }

    /// <summary>Why the last change to <see cref="DevbookReferences"/> was refused,
    /// in words fit to read, or null. Cleared by the next one that lands.</summary>
    public string? DevbookReferenceError { get; set; }

    /// <summary>Last known issue and pull-request state. Deliberately not
    /// persisted: it is a view of something GitHub owns, and a stale copy in the
    /// markdown file would be worse than an empty one.</summary>
    public GitHubIssueSnapshot? Snapshot { get; set; }

    /// <summary>Last known state of each recorded pull request in
    /// <see cref="PullRequestLinks"/>; one that was never read, or could not be,
    /// is absent. Never in the entry's text or its replica, for the reason
    /// <see cref="Snapshot"/> is not. A merge is Repositories' settled fact,
    /// kept on this device in app storage, so a restart draws it before GitHub is asked
    /// (<see cref="ILinkedPullRequestStates.Kept"/>, local ADR 0102 §10); any other state
    /// is read again each launch.</summary>
    public IReadOnlyDictionary<EntryPullRequestLink, LinkedPullRequestState> PullRequestStates { get; set; } =
        new Dictionary<EntryPullRequestLink, LinkedPullRequestState>();

    /// <summary>Last known status of each recorded pull request, in Work's words — the verdict
    /// Repositories gives it, its checks, its review, whether GitHub holds it for auto-merge,
    /// and the merge the row may offer. Read in the same answer as
    /// <see cref="PullRequestStates"/>, so the two always agree. Never persisted, so a stale
    /// status never draws checks or offers a merge GitHub would refuse.</summary>
    /// <remarks>Kept beside the state map rather than replacing it: a merge restored from the
    /// settled facts has only the state before it is read.</remarks>
    public IReadOnlyDictionary<EntryPullRequestLink, LinkedPullRequest> PullRequestStatuses { get; set; } =
        new Dictionary<EntryPullRequestLink, LinkedPullRequest>();

    /// <summary>Set while a push, a refresh or a merge act is in flight, so the
    /// control can say so instead of looking dead — and so a second act is not
    /// started on top of the first.</summary>
    public bool GitHubBusy { get; set; }

    /// <summary>Why the last GitHub call failed, in words fit to read. Shown on
    /// the entry rather than as a toast, because it is about this entry.</summary>
    public string? GitHubError { get; set; }

    /// <summary>Set while the Copilot CLI process is being started for this entry.</summary>
    public bool CopilotBusy { get; set; }

    /// <summary>Why the last Copilot CLI launch failed, in words fit to read.</summary>
    public string? CopilotError { get; set; }

    public bool IsPersisted => Id.HasValue;

    /// <summary>The item at another system this task follows, or null for local
    /// work. Read off the entry and never written from here: the sync owns it.</summary>
    public SourceRef? SourceRef { get; set; }

    /// <summary>The plan this entry was imported as part of, or null. Read off the
    /// entry rather than the parse, like <see cref="CreatedAt"/>: the plan id is
    /// the tag the whole import shared, and nothing in this entry's own text says
    /// which of its tags that was.</summary>
    public string? ImportPlanId
    {
        get => _importPlanId;
        set
        {
            _importPlanId = value;
            Interlocked.Increment(ref _edits);
        }
    }

    private string? _importPlanId;

    /// <summary>The local <c>id:</c> this entry goes by inside its plan, or null.
    /// A preview like the scheduling fields, because the token is in the text and
    /// a reader can type one.</summary>
    public string? PreviewImportItemId
    {
        get { Render(); return _parsed!.ImportItemId; }
    }

    /// <summary>When the entry was first saved, or null until it has been. Not a
    /// preview like the fields above: there is no token for it in the text and
    /// nothing a reader can type to move it, so it is read straight off the entry
    /// and never off the parse.</summary>
    public DateTimeOffset? CreatedAt { get; set; }

    /// <summary>True for rows the app only reads. Every task is editable today;
    /// this property is reserved for future sources that truly cannot be written
    /// back.</summary>
    public bool IsReadOnly => false;

    /// <summary>True briefly after a successful save, driving the inline
    /// saved-confirmation flash on the whole entry.</summary>
    public bool JustSaved { get; set; }

    public bool IsEmpty => string.IsNullOrWhiteSpace(RawText);

    /// <summary>Text this row was pre-filled with when it was created (e.g. the
    /// area it inherits from the active filter). Tells a genuinely
    /// untouched row from one that was actually written in.</summary>
    public string? SeedText { get; set; }

    /// <summary>True when nothing has really been written here — either the row
    /// is blank, or it still holds exactly the text it was seeded with.</summary>
    public bool IsUntouched =>
        IsEmpty || (SeedText is not null && string.Equals(SeedText, RawText, StringComparison.Ordinal));

    public string ProgressText => SubItemCount == 0 ? string.Empty : $"{CompletedSubItemCount}/{SubItemCount}";

    /// <summary>The entry's sub-items, in the order they are written. Each is
    /// rendered as its own draggable card beneath the entry.</summary>
    public IReadOnlyList<MdSubItem> PreviewSubItems
    {
        get { Render(); return _subItems; }
    }

    /// <summary>The body under the title and metadata line — what the pane's
    /// Markdown editor edits — off the cached parse, so drawing the editor does
    /// not parse the whole text again.</summary>
    public string PreviewBody
    {
        get { Render(); return _parsed!.Body; }
    }

    public bool HasExpandableContent
    {
        get
        {
            Render();
            return _bodyBlocks.Count > 0 || _subItems.Count > 0;
        }
    }

    public string PreviewTitle
    {
        get { Render(); return _parsed!.Title; }
    }

    // Badge values for the read view. These prefer what is currently typed over
    // what was last saved, so the badges never lag behind the text.

    public EntryType PreviewType
    {
        get { Render(); return _parsed!.Type ?? Type; }
    }

    public Priority PreviewPriority
    {
        get { Render(); return _parsed!.Priority ?? Priority; }
    }

    public EntryStatus PreviewStatus
    {
        get { Render(); return _parsed!.Status ?? Status; }
    }

    /// <summary>Direct metadata editing can jump states, so typed statuses are no
    /// longer refused by the preview.</summary>
    public EntryStatus? BlockedStatus
    {
        get { Render(); return null; }
    }

    public IReadOnlyList<string> PreviewTags
    {
        get { Render(); return _parsed!.Tags.Count > 0 ? _parsed.Tags : Tags; }
    }

    public IReadOnlyList<string> PreviewMetadataTags
    {
        get { Render(); return _parsed!.MetadataTags; }
    }

    /// <summary>The tags the tag editor owns: the metadata line's, then the title's people —
    /// the whole set <c>EntryTextParser.WithTags</c> takes, so what the picker shows and a
    /// bulk edit starts from. The metadata line alone would drop a person tag on the next pick.</summary>
    /// <remarks>People are read off the title, not <see cref="PreviewTags"/>: a body context
    /// <c>#@pc</c> (<c>.devbook/domain/work/domain.md#context</c>) or body <c>#tag</c> is prose the editor does not own,
    /// and handed to the writer it would be copied on to the title.</remarks>
    public IReadOnlyList<string> PreviewEditableTags
    {
        get
        {
            Render();
            return
            [
                .. _parsed!.MetadataTags
                    .Concat(EntryTextParser.TitleTagsOf(_parsed.Title).Where(TagText.IsPerson))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
            ];
        }
    }

    public string? PreviewArea
    {
        get { Render(); return _parsed!.Area ?? Area; }
    }

    /// <summary>The repositories this entry targets, read from its <c>`repo:`</c>
    /// tokens. No saved value to fall back to the way <see cref="PreviewArea"/>
    /// has: a row loaded from the store is rewritten from the canonical text,
    /// which carries the tokens, so the text is the whole answer.</summary>
    public IReadOnlyList<string> PreviewRepoIds
    {
        get { Render(); return _parsed!.RepoIds ?? []; }
    }

    // The scheduling and dependency fields, read from the text and nowhere else.
    // Unlike type, priority and status there is no saved value to fall back to:
    // these five are absent by default, so "no token" is the answer rather than a
    // gap to fill from the last save. Whether a My Day stamp is *today* needs a
    // clock and is therefore the caller's question, not this row's.

    public DateOnly? PreviewDueOn
    {
        get { Render(); return _parsed!.DueOn; }
    }

    /// <summary>The day work on the entry started, from its <c>started:</c> token, or
    /// null where the text carries none.</summary>
    public DateOnly? PreviewStartedOn
    {
        get { Render(); return _parsed!.StartedOn; }
    }

    public DateTime? PreviewRemindAt
    {
        get { Render(); return _parsed!.RemindAt; }
    }

    public Recurrence? PreviewRecurrence
    {
        get { Render(); return _parsed!.Recurrence; }
    }

    public DateOnly? PreviewInMyDayOn
    {
        get { Render(); return _parsed!.InMyDayOn; }
    }

    /// <summary>Where the entry sits in its My Day, or null. Null too while the
    /// text has no <c>myday:</c> date, whatever <c>at:</c> says: the task holds
    /// an agenda time only beside its day, and a save drops the tokens.</summary>
    public AgendaTime? PreviewAgendaTime
    {
        get { Render(); return _parsed!.InMyDayOn is null ? null : _parsed.AgendaTime; }
    }

    /// <summary>The day the entry was ticked off, or null while it is still on
    /// the list. A preview like the scheduling fields: the token is in the text
    /// and a reader can type one.</summary>
    public DateOnly? PreviewCompletedOn
    {
        get { Render(); return _parsed!.CompletedOn; }
    }

    /// <summary>What the checkbox shows. Deliberately not
    /// <c>PreviewStatus is Done</c>: the tick and the lifecycle are two facts, and
    /// this is the one the list, the Completed section and the row menu read.</summary>
    public bool IsPreviewCompleted => PreviewCompletedOn is not null;

    /// <summary>Whether the entry's work is over: ticked off, or its status Done or
    /// Archived without a completion date (imported as <c>!done</c>, or moved there by
    /// <c>transition</c>). What the counts, the plan rail's done/total and the
    /// dependency chain read, so they agree with <c>PlanEntryState</c>; the checkbox
    /// stays <see cref="IsPreviewCompleted"/>.</summary>
    public bool IsPreviewFinished =>
        IsPreviewCompleted || PreviewStatus is EntryStatus.Done or EntryStatus.Archived;

    /// <summary>The day a person marked the entry blocked by hand, or null while
    /// it is not marked. A preview like the tick: the <c>blocked:</c> token is in
    /// the text and a reader can type one.</summary>
    public DateOnly? PreviewBlockedSince
    {
        get { Render(); return _parsed!.BlockedSince; }
    }

    /// <summary>What the row's hand-set chip, the refused copy buttons, the
    /// menu's label and the detail pane's toggle read. Deliberately not anything a
    /// dependency chain decides — that is <c>TaskChain</c>'s derived Blocked, read
    /// from <see cref="PreviewDependsOn"/> — and a marked entry is still ready to
    /// the entries after it.</summary>
    public bool IsPreviewBlocked => PreviewBlockedSince is not null;

    /// <summary>Who the entry waits on and when to follow up, or null while it waits
    /// on nobody. A preview like the hand-set block: the <c>waiting:</c> and
    /// <c>followup:</c> tokens are in the text and a reader can type them.</summary>
    public WaitingFor? PreviewWaitingFor
    {
        get { Render(); return _parsed!.WaitingFor; }
    }

    public IReadOnlyList<string> PreviewDependsOn
    {
        get { Render(); return _parsed!.DependsOn ?? []; }
    }

    /// <summary>The story-point estimate, read from the text and nowhere else.
    /// Null when the entry carries no <c>effort:</c> token — "not estimated", which
    /// is a different answer from a zero-point estimate. Like the scheduling fields
    /// there is no saved value to fall back to: the token is the whole of what the
    /// entry knows about its size.</summary>
    public int? PreviewEffort
    {
        get { Render(); return _parsed!.Effort; }
    }

    /// <summary>What is attached, as written down. One place or nothing — see
    /// <see cref="Attachment"/> for why it is never a list.</summary>
    public Attachment? PreviewAttachment
    {
        get { Render(); return _parsed!.Attachment; }
    }

    /// <summary>
    /// The <c>view:</c> token as written down, or null when there is none. Inert:
    /// the pane draws one editor whatever it says, and nothing writes it any more.
    /// Still read so the metadata hint reports a token found on the line.
    /// </summary>
    public EntryView? PreviewView
    {
        get { Render(); return _parsed!.View; }
    }

    /// <summary>What the app actually understood from the meta line, in plain
    /// words. Shown live under the editor so nobody has to guess which token
    /// became the status.
    /// <para>
    /// Values are the canonical token forms rather than anything localized,
    /// because the hint restates what will be <em>saved</em> — and what gets
    /// saved is the metadata line. A reader comparing the hint to the text they
    /// just typed is comparing like with like.
    /// </para></summary>
    public IReadOnlyList<MetaReading> MetaReadings
    {
        get
        {
            Render();

            var readings = new List<MetaReading>
            {
                new("type", EntryTextParser.TypeToken(PreviewType), _parsed!.Type is not null),
                new("priority", EntryTextParser.PriorityToken(PreviewPriority), _parsed.Priority is not null),
                new("status", EntryTextParser.StatusToken(PreviewStatus), _parsed.Status is not null)
            };

            if (!string.IsNullOrEmpty(PreviewArea))
            {
                readings.Add(new MetaReading("area", PreviewArea!, _parsed.Area is not null));
            }

            foreach (var tag in PreviewTags)
            {
                readings.Add(new MetaReading("tag", tag, true));
            }

            // Absent means absent: an unset scheduling field contributes nothing
            // rather than a reading saying "none". These are the only readings
            // that are always explicit — there is no default due date for one of
            // them to be mistaken for.
            if (PreviewDueOn is { } due)
            {
                readings.Add(new MetaReading("due", EntryTextParser.DateToken(due), true));
            }

            if (PreviewRemindAt is { } remindAt)
            {
                readings.Add(new MetaReading("reminder", EntryTextParser.ReminderToken(remindAt), true));
            }

            if (PreviewRecurrence is { } recurrence)
            {
                readings.Add(new MetaReading("repeat", EntryTextParser.RepeatToken(recurrence), true));
            }

            if (PreviewInMyDayOn is { } myDay)
            {
                readings.Add(new MetaReading("my day", EntryTextParser.DateToken(myDay), true));

                // Beside the day it borrows its date from, and only there: an
                // agenda time with no My Day date is not saved, so it is not read
                // back as if it would be.
                if (_parsed!.AgendaTime is { } agenda)
                {
                    readings.Add(new MetaReading(
                        "agenda",
                        $"{agenda.StartToken} for {AgendaTime.DurationToken(agenda.DurationMinutes)}",
                        true));
                }
            }

            // Beside My Day, because both are something a person said about the
            // entry rather than something worked out from it — and only when
            // written down, the way every other optional field here is.
            if (PreviewBlockedSince is { } blockedSince)
            {
                readings.Add(new MetaReading("blocked", EntryTextParser.DateToken(blockedSince), true));
            }

            if (PreviewWaitingFor is { } waitingFor)
            {
                readings.Add(new MetaReading("waiting", waitingFor.Who, true));
                if (waitingFor.FollowUpOn is { } followUp)
                {
                    readings.Add(new MetaReading("followup", EntryTextParser.DateToken(followUp), true));
                }
            }

            foreach (var id in PreviewDependsOn)
            {
                readings.Add(new MetaReading("after", id, true));
            }

            // The size, shown the same way and in the same slot the canonical line
            // writes it: after what the entry waits on and before the two tokens
            // that are not about the work. Only when it was written down — an entry
            // nobody has estimated has no reading here, the same as an unset due
            // date has none.
            if (PreviewEffort is { } effort)
            {
                readings.Add(new MetaReading("effort", effort.ToString(CultureInfo.InvariantCulture), true));
            }

            if (PreviewAttachment is { } attachment)
            {
                readings.Add(new MetaReading("files", attachment.Path, true));
            }

            // Last, and only when it was written down. The reading line restates
            // what will be saved, and the view the pane happens to be showing
            // because nobody has chosen one is not on the line to be saved.
            if (PreviewView is { } view)
            {
                readings.Add(new MetaReading("view", EntryTextParser.ViewToken(view), true));
            }

            // A token whose kind was understood and whose value was not reads as
            // refused rather than disappearing. Silence here would be the worst
            // of the options: the field is not saved either way, and a hint that
            // simply omitted `due:friday` would look exactly like a hint for an
            // entry that never had a due date typed on it.
            foreach (var token in _parsed.Unreadable ?? [])
            {
                readings.Add(new MetaReading(
                    RefusedKind(token.Name),
                    token.Value.Length == 0 ? "(empty)" : token.Value,
                    Explicit: true,
                    Note: "not understood — the field is left unset"));
            }

            return readings;
        }
    }

    /// <summary>The words a token is filed under when its value is refused, matching
    /// the kind the same field reads as when it parses — so "due" appears once in the
    /// hint whether the value was accepted or refused.</summary>
    private static string RefusedKind(string tokenName) => tokenName switch
    {
        "remind" => "reminder",
        "myday" => "my day",
        "at" or "for" => "agenda",
        _ => tokenName
    };

    /// <summary>Builds the cached reading of <see cref="RawText"/> and publishes it in one step.</summary>
    /// <remarks><c>_renderedFrom</c> is the guard other threads read (the debounced save raises
    /// <c>Changed</c> off the renderer's thread), so it is assigned last and from one read of the
    /// text; earlier, a second thread would pass the check onto a half-built cache.</remarks>
    private void Render()
    {
        var text = RawText;

        if (_renderedFrom is not null && string.Equals(_renderedFrom, text, StringComparison.Ordinal)) return;

        var parsed = EntryTextParser.Parse(text);

        // PreviewArea's own answer, read off the local parse rather than through the
        // property: the property calls back into Render, and that re-entrancy would
        // stop _renderedFrom from being assigned last.
        var area = parsed.Area ?? Area;
        var blocks = MarkdownPreview.Parse(parsed.Body, area, EntryMarkdownMetadataReader.Instance);

        _parsed = parsed;
        _blocks = blocks;
        _bodyBlocks = [.. blocks.TakeWhile(b => b is not MdSubItem)];
        _subItems = [.. blocks.OfType<MdSubItem>()];
        _renderedFrom = text;
    }
}
