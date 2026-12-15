using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.Infrastructure.Copilot;
using Backlog.Infrastructure.GitHub;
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

/// <summary>
/// Drives the backlog list and the detail pane beside it. An entry is still a
/// single block of plain markdown text, and every control over one is still a
/// rewrite of that text: a title, a note, a step's name, a step's notes, a token
/// on the metadata line. The text is the entry, so a field-shaped control whose
/// write did not go through it would be a second source of truth.
/// <para>
/// The markdown itself is one toggle away rather than what a click opens — an
/// escape hatch per <c>.devbook/design/content-editing.md#raw-markdown-escape-hatch</c>
/// rather than the primary mode <c>#editing-model</c> rules out.
/// </para>
/// <para>
/// Text saves on a debounce while typing and flushes the moment focus leaves,
/// per <c>.devbook/design/interaction-guidelines.md#auto-save-no-save-buttons</c>;
/// discrete changes save immediately. Re-ranking — for entries and for steps —
/// is the shared task list's gesture, pointer and keyboard alike, and arrives
/// here as "this row landed on that one".
/// </para>
/// </summary>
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

    /// <summary>The ids the two integration failures used to carry as inline
    /// alerts, and still do — the toast takes the same one so a selector written
    /// against either surface finds the message. See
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
    private readonly ITaskItems _entryUseCases;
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
    /// Repositories' contract, through Work's own port (local ADR 0042 §4), so the task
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
    private readonly ITaskChangeSignal? _taskWrites;

    /// <summary>Show archived, per device (local ADR 0029, §3); null in a host that
    /// composes none, where <see cref="_showArchivedHere"/> holds it for this instance.</summary>
    private readonly IShowArchivedRepositories? _showArchived;
    private bool _showArchivedHere;
    /// <summary>The person's Clear My Day overnight switch, which decides how a
    /// <c>myday:</c> stamp from an earlier day reads (local ADR 0032, §5).
    /// <see cref="DefaultMyDayPreferences"/> in a host that keeps none, which reads
    /// every stamp the way the list always has. See <see cref="IsInMyDay"/>.</summary>
    private readonly IMyDayPreferences _myDayPreferences;

    /// <summary>Set inside the asynchronous flow of each write this list makes,
    /// so the signal that write raises can be told from one raised by somebody
    /// else. See <see cref="SelfAttributedTaskItems"/>.</summary>
    private readonly AsyncLocal<bool> _writingHere = new();

    /// <summary>Where a failure the reader may not be looking at is announced, or
    /// null in a host that mounts no tray. Absent rather than silent-by-default:
    /// a host that wires no channel has said nothing about notifications, and a
    /// list that invented one would be deciding for it.</summary>
    private readonly IToastChannel? _toasts;

    /// <summary>The last saved state of each persisted row, as the module
    /// describes it. Held so a badge or a GitHub link can be read without
    /// re-parsing text — never to change an entry, which only ever happens by
    /// saving its text through <see cref="ITaskItems"/>.</summary>
    private readonly Dictionary<Guid, TaskItemDto> _entries = new();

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
    private readonly Dictionary<Guid, ITimer> _debounceTimers = new();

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

    public TasksDesktopState(
        ITaskStore store,
        ITaskItems entryUseCases,
        GitHubIntegration gitHub,
        TasksCopilotCli? copilot = null,
        IRoadmapTagSource? roadmapTags = null,
        IToastChannel? toasts = null,
        ITaskChangeSignal? taskWrites = null,
        TimeProvider? timeProvider = null,
        IDevbookReferenceResolver? devbookReferences = null,
        LinkedTaskSources? linkedSources = null,
        ILinkedSessionStates? sessionStates = null,
        IShowArchivedRepositories? showArchived = null,
        IMyDayPreferences? myDayPreferences = null,
        ILinkedPullRequestStates? pullRequestStates = null,
        IPullRequestFinishMemory? finishMemory = null)
    {
        // First, so it runs before any component's handler can queue a render
        // that reads what is built over the rows — see RowsReading.
        Changed += ForgetRowReadings;

        _store = store;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _entryUseCases = new SelfAttributedTaskItems(entryUseCases, _writingHere);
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
    }

    /// <summary>Whether a task stamped for an earlier day has left My Day: the
    /// person's Clear My Day overnight switch, on unless they turned it off.</summary>
    public bool ClearsMyDayOvernight => _myDayPreferences.ClearsOvernight;

    /// <summary>
    /// Whether <paramref name="row"/> is in the My Day of <paramref name="today"/>,
    /// under the one rule both heads read (<see cref="MyDay.Includes"/>, local ADR
    /// 0032 §5): stamped today, or — with Clear My Day overnight off — stamped
    /// earlier and either unfinished or finished today.
    /// <para>
    /// The caller says what today is, for the reason <see cref="MyDayOn"/> gives:
    /// the clock is the pane's. The My Day scope, <see cref="Reveal"/>, the chip's
    /// count, the row's sun and the detail pane all ask this, so none of them can
    /// disagree about a carried task.
    /// </para>
    /// </summary>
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
    /// list and the Board read; the Calendar draws every type (local ADR 0056 §4). Held here with the other filters,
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

        // A source this build no longer knows lets go of the press; one with nothing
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

    /// <summary>
    /// The statuses the strip offers, which is not every status the backlog has.
    /// <para>
    /// Archived is deliberately absent: it is a question about work that is over,
    /// and the group's width is what squeezes the tag pile beside it. Done was
    /// dropped on the same argument and asked for back — "what did I finish" is
    /// asked often enough to earn its chip, where "All" answers it only by
    /// scrolling past everything open. Archived is still reachable: "All" lists
    /// it, and <see cref="SetStatusFilter"/> still takes its wire value for
    /// anything that names it directly.
    /// </para>
    /// </summary>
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

    /// <summary>
    /// The roadmap item tags the plan carries, offered in the tag picker beside the
    /// tags the backlog itself uses.
    /// <para>
    /// Read from the plan through the module's own port, not from the entries:
    /// a tag planned but not yet filed against anything is exactly the one worth
    /// offering, so a person can point an entry at planned work before any entry does.
    /// Held here rather than fetched per keystroke because the picker asks for it every
    /// time it draws, and the plan changes far less often than the list redraws.
    /// </para>
    /// </summary>
    public IReadOnlyList<string> RoadmapTags { get; private set; } = [];

    /// <summary>
    /// The plan changed — an item planned, retagged or removed on the plan,
    /// which writes no task and so sets off no reload of the list. The tags are read
    /// again and the change announced, so the Goals view's attach search and the tag
    /// picker offer planned work without a reload.
    /// <para>
    /// Raised on whichever thread stored the change, as
    /// <see cref="OnMyDayPreferencesChanged"/> is; the pane's <see cref="Changed"/>
    /// handler marshals the render onto its dispatcher. A plan that cannot be read
    /// leaves the tags as they were.
    /// </para>
    /// </summary>
    private async void OnRoadmapPlanChanged()
    {
        if (_untilDisposed.IsCancellationRequested) return;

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

    /// <summary>
    /// The repositories currently scoping the backlog, in the order they were taken
    /// into the scope; empty for all configured repositories.
    /// <para>
    /// An ordered set rather than one alias, because the list can be narrowed to
    /// several repositories at once and the Devbook pane cannot: it reads one
    /// repository's folders. The first entry is the <em>anchor</em> — see
    /// <see cref="AnchorRepositoryAlias"/> — and the order is what makes the anchor
    /// stable: adding a repository never moves the one the reader was already
    /// reading beside.
    /// </para>
    /// </summary>
    public IReadOnlyList<string> SelectedRepositoryAliases => _selectedRepositoryAliases;

    private readonly List<string> _selectedRepositoryAliases = [];

    /// <summary>The first repository in the scope, or empty when nothing is scoped —
    /// and empty too when the anchor is the Brain, whose reserved value
    /// (<see cref="BrainScope.Value"/>) is the empty string. It is the one the Devbook
    /// pane reads and the one a new entry is filed under, because every reader that
    /// can take one repository and not several takes this one; an anchor of Brain
    /// names no repository to read or to file under, which is what Brain means.
    /// <see cref="BrainIsAnchor"/> tells the two empties apart.</summary>
    public string AnchorRepositoryAlias =>
        _selectedRepositoryAliases.Count > 0 ? _selectedRepositoryAliases[0] : string.Empty;

    /// <summary>
    /// Whether the Brain is in the scope (local ADR 0027): the scope of everything
    /// filed against no repository.
    /// <para>
    /// A member of <see cref="SelectedRepositoryAliases"/> rather than a scope of its
    /// own, held there as the reserved <see cref="BrainScope.Value"/>, so it takes
    /// part in the anchor, Ctrl and the remembered order exactly as a repository
    /// does. It replaces the old <c>NoRepositoryOnly</c> flag, which narrowed the same
    /// rows beside the scope under a second name and was never remembered.
    /// </para>
    /// </summary>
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

    /// <summary>
    /// True while the view is narrowed to the entries marked <c>!ready</c> that
    /// are filed under a <c>+plan</c>: the work a plan has lined up to pick up.
    /// <para>
    /// The recorded status, not the readiness concluded from <c>after:</c>
    /// (<see cref="IsNotWaiting"/>). A draft waiting on nothing is not something
    /// the person said was ready, and work in no plan is not what the reader is
    /// scanning a plan for. A ready row still waiting on a step stays in: its
    /// "Waiting for" line already says so.
    /// </para>
    /// <para>
    /// A ticked-off row is out, whatever its status still says. Composes with
    /// every other scope the way My Day and the repository scope do.
    /// </para>
    /// </summary>
    public bool ReadyInPlanOnly { get; private set; }

    /// <summary>
    /// True while the view is narrowed to the tasks waiting on someone: the
    /// <b>Waiting</b> slice (<c>.devbook/domain/work/domain.md#waiting-for</c>,
    /// local ADR 0054 §4).
    /// <para>
    /// A task with a <c>waiting:</c> token, open — a ticked-off row is out, whatever
    /// it still waits on. Not the "Waiting for" a chain of <c>after:</c> tokens
    /// derives (<see cref="IsNotWaiting"/>): that one waits on other entries, this one
    /// on a person or a party outside the backlog.
    /// </para>
    /// <para>
    /// While it is on, the slice reads soonest follow-up first and undated last, so
    /// the first row is the one to chase next; the rank order holds within a day and
    /// among the undated. Because that is not the rank order, reordering and the
    /// status sort are off while it is on. Composes with every other scope the way
    /// My Day does.
    /// </para>
    /// <para>
    /// The other views still list a waiting task. The <b>Next actions</b> slice
    /// (<see cref="NextActionsOnly"/>) is the one that leaves it out (ADR 0054 §4).
    /// </para>
    /// </summary>
    public bool WaitingForOnly { get; private set; }

    /// <summary>
    /// True while the view is narrowed to the person's next actions: the <b>Next
    /// actions</b> slice (<c>.devbook/domain/work/features.task.md#next-actions</c>, local
    /// ADR 0054 §4 and §5).
    /// <para>
    /// The open tasks that can be picked up now (<see cref="IsNextAction"/>), grouped
    /// by context — the tags starting <c>@</c>, in name order — and then the tasks with
    /// no context. A task is listed once, under its first context. The rank order holds
    /// within a group; because the groups are not the rank order, reordering and the
    /// status sort are off while it is on, as they are in the Waiting slice.
    /// </para>
    /// <para>
    /// Composes with every other scope the way My Day does, and while it is on the
    /// area chips (<see cref="AreaFilters"/>) narrow it by <see cref="SelectedArea"/>.
    /// </para>
    /// </summary>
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
    /// entries in a session in any plan (local ADR 0072 §2), read as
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
    /// entries that carry no <c>+plan</c> tag (local ADR 0072 §3), read as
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
    /// plans (local ADR 0072 §1), unless something already picked what the list shows —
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
    /// Selects one item of the plan rail (local ADR 0072 §2): the list then shows that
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
    /// whole (local ADR 0072 §4), or null when the row is in no plan. The one answer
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
    /// 0072 §4); a plan tag no roadmap item carries has no plan queue to send it to, so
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

    /// <summary>
    /// The tags being filtered by, bare and lower-cased the way
    /// <c>EntryTextParser.NormalizeTags</c> stores them.
    /// <see cref="UntaggedTag"/> is a member like any other and asks for the
    /// entries carrying no tag at all.
    /// <para>
    /// A set rather than one value, because an entry wears any number of tags and
    /// so "the sync work and the desktop work" is one question rather than two —
    /// the same reason the chips are pressable scopes rather than a radiogroup.
    /// Empty means every tag, which is what leaves the group with no "All" chip of
    /// its own: unpressing the last one is already the gesture that chip was.
    /// </para>
    /// </summary>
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

    /// <summary>
    /// The date the My Day scope is narrowing to, or null while the scope is off.
    /// <para>
    /// A date rather than a flag, and one this class is told rather than one it
    /// works out. <c>.devbook/domain/work/features.task.md#my-day</c> makes My Day
    /// membership arithmetic against "the reader's current local date", and the
    /// clock that answers that belongs to the pane — one place reads it, so there
    /// is one answer. Holding the date the reader turned the scope on with keeps
    /// this class free of a clock and still says exactly which day is being asked
    /// about.
    /// </para>
    /// </summary>
    public DateOnly? MyDayOn { get; private set; }

    /// <summary>
    /// The tags actually in use, in alphabetical order, and empty when nothing in
    /// scope carries one — which is what takes the whole group off the bar.
    /// <para>
    /// Unlike a status, an entry has any number of tags, so a row is counted under
    /// every tag it wears. The counts are occurrences rather than a partition, taken
    /// over the same pool the My Day chip counts against — see
    /// <see cref="ScopedRows"/>. Nothing in the group counts rows, because the chip
    /// that used to is gone: with the chips pressable, "all of them" is no chip at
    /// all.
    /// </para>
    /// </summary>
    public List<TagFilterOption> TagFilters { get; private set; } = [];

    /// <summary>
    /// The repositories the scope chips, the Board's columns and the pickers offer, in
    /// the configured order: every one while <see cref="ShowArchivedRepositories"/> is
    /// on, the active ones otherwise (local ADR 0029, §3). An archived one stays
    /// configured either way: its tasks still resolve, wear its hue and count. It is
    /// only not offered.
    /// </summary>
    public IReadOnlyList<GitHubRepositoryRef> Repositories =>
        ShowArchivedRepositories ? _gitHub.Repositories : _gitHub.ActiveRepositories;

    /// <summary>Whether any configured repository is archived: the show archived switch
    /// has something to show only then.</summary>
    public bool HasArchivedRepositories => _gitHub.Repositories.Any(repository => repository.Archived);

    /// <summary>
    /// Show archived (local ADR 0029, §3): whether the archived repositories, and the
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
    /// (local ADR 0029; the person's answer on the task list). A row that also names an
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

        var error = _gitHub.Settings.SetShowRepositoryColours(visible);
        Changed?.Invoke();
        return error;
    }

    /// <summary>
    /// Whether a task filed under <paramref name="repositoryIds"/> — the ids its text
    /// names, as a row's <c>PreviewRepoIds</c> — is in this window's repository scope,
    /// by the rules the list itself narrows by: one filed only under archived
    /// repositories is out while show archived is off (local ADR 0029); an empty scope
    /// takes every other; the Brain takes one that resolves to no repository (local ADR
    /// 0027); a repository takes one that names it. What the Calendar asks of the window
    /// (local ADR 0056 §2), which has ids rather than a row.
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
    /// hours block and a plan bar with (local ADR 0056 §2).</summary>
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

    /// <summary>
    /// The same fact in the indicator's vocabulary, for the app shell's footer.
    /// <para>
    /// Explicitly implemented, because the property above and the library's
    /// <c>SaveState</c> type share a name and only one of them can have it here.
    /// It also says the thing worth saying about the seam: the shell reads through
    /// <see cref="ISaveStatusSource"/>, not through this class, and the mapping
    /// between what the store did and what an indicator draws belongs to the module
    /// that owns the first of those.
    /// </para>
    /// </summary>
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

    /// <summary>
    /// The entry the detail pane is open on, or null when nothing is selected.
    /// <para>
    /// A separate fact from <see cref="EditingRow"/>, and the reason the raw
    /// editor stopped being the way in. Which row is open is about the pane beside
    /// the list rather than about the row, and it survives the reader closing the
    /// raw escape hatch — an entry stays selected while it is read.
    /// </para>
    /// </summary>
    public EntryRow? SelectedRow { get; private set; }

    /// <summary>
    /// Opens an entry in the detail pane, or closes the pane when handed null.
    /// <para>
    /// Flushes whatever the previous selection had open on the way out, because
    /// the raw hatch below is that row's editor: leaving it behind would keep a
    /// live caret pointed at an entry that is no longer on screen, and the
    /// debounce would then save it 750ms after the reader moved on.
    /// </para>
    /// <para>
    /// And drops the outgoing row when it was a draft nobody wrote in. That
    /// sentence used to belong to <see cref="EndEditAsync"/> alone, because a
    /// brand-new entry always had an editor open on it; it no longer does — see
    /// <see cref="NewRow"/> — so leaving the pane is now the moment that says
    /// somebody opened an entry and wrote nothing in it.
    /// </para>
    /// </summary>
    public async Task SelectAsync(EntryRow? row)
    {
        if (ReferenceEquals(SelectedRow, row)) return;

        var leaving = SelectedRow;

        // Whatever caret was owed was owed to the row being left. An intent that
        // outlives the surface that asked for it lands in whichever one renders
        // next, which is a caret jumping into an entry nobody opened.
        PendingCaret = PendingCaret.None;

        // Moved before the flush, so EndEditAsync sees a row the pane is no longer
        // open on and can drop it itself rather than saving an empty draft first.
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

    /// <summary>
    /// Whether the list is offering a box on every row, because the reader asked
    /// it to.
    /// <para>
    /// A mode rather than a standing feature of the list. The gutter used to be on
    /// every row of this pane, quiet until a pointer or the keyboard reached it,
    /// which put a checkbox within reach of every row a reader hovered while
    /// scanning — chrome in a column whose whole job is reading
    /// (<c>.devbook/design/design-principles.md#low-chrome-content-first</c>). Turning it
    /// on is now a decision, and while it is off the column is only the work.
    /// </para>
    /// <para>
    /// Here rather than in a field on <c>TasksPane</c>, and that is not tidiness:
    /// the Blazor <c>Router</c> remounts the pane whenever the route changes, so a
    /// reader who opened Settings and came back would find the mode off, the
    /// selection gone and no explanation for either. The selection beside it is
    /// held here for the same reason.
    /// </para>
    /// <para>
    /// The two are one state and not two, and it is enforced in both directions
    /// rather than only documented. Leaving the mode empties the selection (see
    /// <see cref="SetSelectionMode"/>), because a set of picked rows with no boxes
    /// on screen is a set the reader can neither see nor change; and a selection
    /// arriving turns the mode on (see <see cref="SetSelection"/> and
    /// <see cref="SetSelectAllVisible"/>), because the only thing that can pick a
    /// row is a box, so a non-empty selection with the mode off is a state no
    /// gesture produces and one the bar would draw over a column with nothing
    /// ticked in it.
    /// </para>
    /// <para>
    /// The other way round is ordinary and stays: the mode on with nothing picked
    /// is a reader who has asked for the boxes and not used one yet, which is what
    /// the gutter is for.
    /// </para>
    /// </summary>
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

    /// <summary>
    /// The picked rows themselves, in the order the list is drawing them.
    /// <para>
    /// In list order because a bulk edit is N saves and each one re-ranks nothing
    /// — but a reader watching the save indicator flicker down a column expects it
    /// to go down the column. It is also a snapshot: the loop that writes them
    /// calls <see cref="ApplyFilter"/> per row, which may take a row out of view
    /// and so out of the selection, and a foreach over the live set would throw
    /// halfway through the batch.
    /// </para>
    /// </summary>
    public IReadOnlyList<EntryRow> SelectedRows =>
        [.. FilteredRows.Where(row => _selection.Contains(row.TaskId))];

    /// <summary>Whether every row in view is picked. Zero of zero is an empty
    /// list rather than a full one.</summary>
    public bool AllVisibleSelected =>
        FilteredRows.Count > 0 && _selection.Count >= FilteredRows.Count;

    /// <summary>
    /// Replaces the selection with what the list reported.
    /// <para>
    /// The whole set rather than a toggle, because the list owns the gesture: a
    /// Shift press changes an unbounded number of rows at once and only the list
    /// knows the rendered order it measured that against.
    /// </para>
    /// <para>
    /// Pruned on the way in. An id naming a row that is not in view is not a row
    /// this state will write to, so keeping it would leave a count that promises
    /// more than the next edit delivers.
    /// </para>
    /// </summary>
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
    /// the boxes. The bar's own way out, and the toggle's.
    /// <para>
    /// Not <see cref="SetSelectAllVisible"/> with <c>false</c>, which is what it
    /// used to be and is a different act — that one is the select-all box being
    /// unticked, and a reader who has just untaken every row is still picking
    /// rows. This one is the reader saying they are done.
    /// </para></summary>
    public void ClearSelection()
    {
        _selection.Clear();
        _selectionMode = false;
        Changed?.Invoke();
    }

    /// <summary>
    /// Whether the selected entry is showing its canonical markdown rather than
    /// its fields — the escape hatch `.devbook/design/content-editing.md#raw-markdown-escape-hatch`
    /// requires be always available.
    /// <para>
    /// Derived rather than held: the hatch <em>is</em> the selected row being the
    /// row with an editor open. A second flag saying so would be the same fact
    /// arriving twice, with two chances to disagree about whose source is on
    /// screen.
    /// </para>
    /// </summary>
    public bool RawHatchOpen => SelectedRow is { } row && ReferenceEquals(EditingRow, row);

    /// <summary>
    /// Shows or hides the selected entry's canonical markdown.
    /// <para>
    /// The whole document, sub-items included — <c>#raw-markdown-escape-hatch</c>
    /// asks for "the exact canonical Markdown that will be stored", and an entry's
    /// steps are stored in it. That is the one difference from
    /// <see cref="BeginEdit"/>, which scopes its editor to the parent chapter
    /// because the cards beside it were editing the rest.
    /// </para>
    /// <para>
    /// Closing flushes through <see cref="EndEditAsync"/>, so the hatch saves on
    /// the same terms as every other editor here and there is still no save
    /// button.
    /// </para>
    /// </summary>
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

    /// <summary>
    /// Which control is owed the caret once the render that creates it has
    /// happened, and <see cref="PendingCaret.None"/> when nothing is.
    /// <para>
    /// Set here because only this knows what just changed; cleared by the component
    /// because only it knows whether the element the intent names is on screen yet.
    /// One value rather than a flag per destination: the caret goes to exactly one
    /// place, and two booleans could both be true — a hatch that has just opened
    /// <em>and</em> a title field waiting — leaving the render to pick between two
    /// facts that contradict each other.
    /// </para>
    /// </summary>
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
    /// the raw hatch while there is nothing in it. Which is no longer what a new
    /// entry opens on — see <see cref="NewRow"/> — but is still exactly the entry
    /// somebody asking for the source most needs the format spelled out for.</summary>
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

    /// <summary>Loads the backlog for a freshly opened view.
    /// <para>
    /// The load is announced like any other, because the list is not the
    /// component that starts it: the shell does, and the list is a
    /// parameterless child that Blazor will not re-render just because its
    /// parent did. Reading an empty store happens to finish before the first
    /// render and would paper over that; reading a store with anything in it
    /// does not, and the list would sit on "Nothing here yet." over a backlog
    /// that was already in memory.
    /// </para>
    /// <para>
    /// <see cref="IsLoading"/> is up for the length of it, so the list draws its
    /// placeholder rows rather than an empty state that is not yet true. No
    /// announcement when it goes up: the shell renders while this is out, which
    /// is when the list first reads it.
    /// </para></summary>
    public async Task InitializeAsync()
    {
        IsLoading = true;

        try
        {
            await ReconcileRepositoryIdsAsync();
            await ReloadRowsAsync();
        }
        finally
        {
            IsLoading = false;
            HasLoaded = true;
        }

        Changed?.Invoke();

        _ = ReadSessionStatesAsync();
    }

    /// <summary>
    /// The last known state of each agent session a task links to, with whether the
    /// desktop app archived it, keyed by session
    /// id without regard to case; a session never read, or no longer in the record, is
    /// absent. Not persisted, for the reason <see cref="EntryRow.Snapshot"/> is not: it
    /// is a view of something the Sessions record owns.
    /// <para>
    /// Held on the list rather than on each row, because a session id means the same
    /// session on every row that links it, and a reload that replaces every row has
    /// nothing to carry across.
    /// </para>
    /// </summary>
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
    /// one (local ADR 0043 §4) — loads it while this is false.</summary>
    public bool HasLoaded { get; private set; }

    public void SetStatusFilter(string? wire)
    {
        SelectedStatusFilterWire = wire ?? string.Empty;
        ApplyFilter();
    }

    /// <summary>
    /// True while the status filter is set aside rather than applied — the Board
    /// with its columns by status, where every status is a column and the
    /// radiogroup is off the bar.
    /// <para>
    /// Set aside rather than cleared, so the list's choice survives a visit to the
    /// Board: the reader who had narrowed the list to Ready finds it narrowed to
    /// Ready again on the way back. Every other part of the filter still applies,
    /// which is what lets the Board read <see cref="FilteredRows"/> unchanged.
    /// </para>
    /// </summary>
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
    /// asks for (local ADR 0043 §6, <c>entry=</c>). Nothing changes, and nothing is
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

    /// <summary>
    /// Replaces the scope with a remembered one, in its order, so the anchor it was
    /// written with comes back first. The Brain's reserved value
    /// (<see cref="BrainScope.Value"/>) comes back as the Brain in its place; an alias
    /// nothing is configured under any more is dropped, and a repeat is kept once;
    /// nothing left means every repository.
    /// <para>
    /// One call rather than a <see cref="ToggleRepositoryInScope"/> per alias,
    /// because each toggle filters the list again and announces a change, and a
    /// restore is one decision: it filters once and announces once, and announces
    /// nothing when the scope it resolves to is the one already held.
    /// </para>
    /// </summary>
    public void RestoreRepositoryScope(IReadOnlyList<string> repositoryAliases)
    {
        ArgumentNullException.ThrowIfNull(repositoryAliases);

        // An alias that resolves to nothing is only stale when the list of what is
        // configured was actually read. With the registry unreadable nothing is
        // dropped, because nothing is known to be gone; the caller keeps the
        // remembered scope until it can be resolved.
        if (!RepositoryRegistryReadable) return;

        // A repository archived since is dropped the same way while show archived is
        // off (local ADR 0029, §3): there is no chip for it to be pressed on.
        if (!ReplaceRepositoryScope(FollowedRepositoryScope(repositoryAliases))) return;

        ApplyFilter();
        Changed?.Invoke();
    }

    /// <summary>
    /// The scope as the registry names it now: each alias as its repository answers
    /// to it, so one relabelled since (local ADR 0060) is named by its new alias in
    /// its place, and one that resolves to nothing, or is archived and not shown, is
    /// left out. <see cref="SelectedRepositoryAliases"/> follows a relabel only at the
    /// next filter; this is what to write down before then, so the old alias is not
    /// written back over a scope the relabel re-keyed.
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

    /// <summary>The entry a docked session queue item was selected for (local ADR 0072 §6),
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
        // ShowPlan held on the bar is held no longer.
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
    /// which shows over the whole of today rather than one rail item (local ADR 0072 §2).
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

    /// <summary>
    /// Shows one plan's work: <paramref name="planTag"/> becomes the one plan chip
    /// pressed, and the list shows every entry the roadmap gathers under the item — what
    /// a roadmap item's "Open in Tasks" asks for.
    /// <para>
    /// Gathered by the roadmap's own rule
    /// (<c>.devbook/domain/work/domain.md#roadmap-item-gathering</c>): the task the
    /// item links, <paramref name="linkedTaskId"/>, and every entry wearing the plan's
    /// tag with or without its <c>+</c> (<see cref="PlanTagMatch.Carries"/>). The chip
    /// alone asks only for <c>+slug</c>, so while the list kept that narrower rule an
    /// entry wearing the bare slug, or the linked task carrying no tag, was counted on
    /// the bar and missing from the list opened off it — "Nothing matches these filters"
    /// under a bar that said it had tasks (<see cref="InShownPlan"/>).
    /// </para>
    /// <para>
    /// Every other scope that could hide some of that work is let go: the repository
    /// scope becomes every repository — never the Brain, which would hide the plan's
    /// filed work — because repository plays no part in what the roadmap gathers; and
    /// My Day, Ready in a plan, the source, the type and the status go back to all,
    /// the same treatment <see cref="Reveal"/> gives a scope in the way of a row. People
    /// and general tags stay pressed, as a plan chip's press leaves them: the tag group
    /// is a union, so they can add rows beside the plan's but never hide one of them.
    /// The list has no search text of its own to clear.
    /// </para>
    /// <para>
    /// Not a <see cref="ToggleTagFilter"/>: asking for the plan already shown leaves it
    /// shown rather than letting go of it. Any other plan pressed before is let go.
    /// </para>
    /// <para>
    /// One decision, so the list is filtered once and the change announced once.
    /// </para>
    /// <para>
    /// The plan is held on the bar until the reader lets go of it — pressing it, or
    /// another plan — even while no open task carries it: its chip stays, pressed with
    /// a count of 0, so the empty list under it says why it is empty
    /// (<see cref="RebuildTagFilters"/>). Held or counted, the chip leads the whole
    /// one-row strip, so it is never the chip the strip clips. A plan chip the
    /// reader pressed is not held — it leaves the bar like any other once nothing
    /// carries it — but it leads the strip too while it is pressed.
    /// </para>
    /// </summary>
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

    /// <summary>
    /// Widens whichever scopes are hiding <paramref name="row"/> until it is in
    /// view, and says whether anything had to change.
    /// <para>
    /// Exactly the scopes that hide it and no other. A reader who followed a
    /// "waiting for" name off a blocked row asked to see one entry; they did not
    /// ask to lose the tag or the status they were working in, so a scope the
    /// entry already satisfies is left pressed. Each scope is asked the same
    /// question <see cref="ApplyFilter"/> asks of it, so the two cannot disagree
    /// about whether a row is in.
    /// </para>
    /// <para>
    /// Here rather than in the pane because the answer has to be given in the
    /// store's own terms — selection follows the list, so an entry the pane opens
    /// must be one the list draws — and because the pane has no way to clear a
    /// scope without also raising <see cref="Changed"/> per scope. One pass, one
    /// <see cref="ApplyFilter"/>, and the caller raises nothing until it has also
    /// selected the row.
    /// </para>
    /// <para>
    /// The row being edited and an unsaved draft are pinned into view by
    /// <see cref="ApplyFilter"/> whatever the scopes say, so a row already in
    /// <see cref="FilteredRows"/> for any reason costs nothing here.
    /// </para>
    /// </summary>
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

    /// <summary>Appends a new, unsaved draft row at the end of the list and opens
    /// it in the detail pane, on its title. It is only persisted once a title line
    /// exists (the domain requires a title), so what is typed before that is held
    /// locally. When a repository is scoped, the new entry starts already filed
    /// there — otherwise it would vanish the moment it saved, since the scope keeps
    /// exactly the rows that say they belong to it
    /// (<see cref="RowBelongsToSelectedRepository"/>). The My Day scope seeds its
    /// date for the same reason: it keeps exactly the entries stamped for it.
    /// <para>
    /// It used to seed a filtered area as <c>`@area`</c> alongside the
    /// <c>`repo:`</c>, for the same reason. There is no area filter any more, so
    /// there is no area to seed from: an entry created here starts unfiled and is
    /// filed by typing, which is how areas have always been made.
    /// </para>
    /// <para>
    /// An anchor of Brain seeds nothing either, and does not need to: an entry with
    /// no <c>`repo:`</c> token already belongs to the Brain, so a draft created under
    /// it stays in view without being told to. <see cref="AnchorRepositoryAlias"/> is
    /// empty then, which is what keeps the token out.
    /// </para>
    /// <para>
    /// A <paramref name="status"/> seeds the entry in that status — the Board's
    /// "+ New entry" at the foot of a status column, which creates the entry in
    /// the column it was pressed in. Draft, or none, seeds nothing, because a
    /// silent entry is a draft already.
    /// </para>
    /// </summary>
    public void NewRow(EntryStatus? status = null, string? planTag = null)
    {
        var row = new EntryRow();

        var seedRepository = AnchorRepositoryAlias.Length > 0 ? AnchorRepositoryAlias : null;
        var seedStatus = status is { } wanted && wanted != EntryStatus.Draft ? wanted : (EntryStatus?)null;
        // The plan selected on the rail, which the new entry joins (local ADR 0072 §2).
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

    /// <summary>Appends a new, unsaved draft row that waits on
    /// <paramref name="parent"/>, and opens it the way <see cref="NewRow"/> opens any
    /// new entry — on its title, with nothing typed in it yet.
    /// <para>
    /// A follow-up is a relationship rather than a kind of entry: an ordinary task
    /// carrying <c>`after:`</c> pointing at the one it comes after. So this seeds the
    /// same text a person would have typed, and <c>SaveFromTextAsync</c> reads it
    /// through the same grammar as every other save — there is no follow-up command,
    /// no follow-up use case, and nothing that could disagree with the token.
    /// </para>
    /// <para>
    /// What it inherits is the parent's <em>filing</em>: the parent's own
    /// <c>`@area`</c> and <c>`repo:`</c> targets, and deliberately not the reader's
    /// current filter or scope the way <see cref="NewRow"/> uses. A follow-up belongs
    /// beside the work it follows, and the reader may well be looking at the parent
    /// from somewhere else entirely.
    /// </para>
    /// <para>
    /// What it deliberately does not inherit is everything that was a judgement about
    /// the parent rather than a fact about where it lives: tags, priority, due date,
    /// reminder, and recurrence. Each of those would be a claim nobody made. A
    /// deadline is the sharpest case — the parent's due date is the day the parent
    /// stops being possible, and copying it onto the step that only starts once the
    /// parent is done invents a deadline that is already wrong. A repeat is the same
    /// mistake twice over, since it would spawn occurrences of a one-off step. The
    /// new entry therefore starts as any other does: <c>`*medium`</c> and
    /// <c>`!draft`</c>, which is what a silent entry means.
    /// </para>
    /// <para>
    /// The title stays empty and the caret is owed to it. It is the one thing the new
    /// entry cannot be saved without, so nothing about it is guessed from the parent
    /// either — a follow-up titled "Ship the sync spike (follow-up)" would be a
    /// sentence the product wrote and the reader has to delete.
    /// </para></summary>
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

    /// <summary>
    /// Saves a new task titled <paramref name="title"/> and answers with its id — the Goals
    /// view's "New task" row, which the shell hands this to because it holds the task
    /// state (local ADR 0035 §6; the two share Work since local ADR 0075). The Goals
    /// view attaches it to the goal itself: nothing about a goal is written into the task.
    /// <para>
    /// It starts as <see cref="NewRow"/> starts an entry — <c>`task`</c> <c>`*medium`</c>
    /// <c>`!draft`</c>, filed in the anchored repository so it stays in the scope it was
    /// typed in — with no plan tag and nothing else. The title comes from a one-line
    /// search box and is written as one title line, its line breaks folded to spaces, so
    /// caller text never becomes a step.
    /// </para>
    /// <para>
    /// Saved the way any new entry is, through the self-attributed use cases, so the pane
    /// knows the write for its own and undo can take it back. The row is in
    /// <see cref="Rows"/> when this answers: the Goals view maps its reading over the list
    /// straight after, and a task it does not find there is one it counts but cannot show.
    /// A refusal is the module's, handed back with no row left behind.
    /// </para>
    /// </summary>
    public async Task<Result<Guid>> CreateTaskAsync(string title)
    {
        var line = string.Join(' ', (title ?? string.Empty).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).Trim();

        var tokens = "`task` `*medium` `!draft`";
        if (AnchorRepositoryAlias.Length > 0) tokens += $" `repo:{AnchorRepositoryAlias}`";
        var text = EntryTextParser.WithTitle($"# \n{tokens}\n", line);

        var row = new EntryRow { RawText = text };
        Rows.Add(row);

        var saved = await ApplySegmentAsync(row, text, rewriteText: true);
        if (saved is Error or Failure || row.Id is not { } id)
        {
            Rows.Remove(row);
            ApplyFilter();
            Changed?.Invoke();
            return Result.Failure<Guid>(saved switch
            {
                Error error => error,
                Failure { Error: var error } => error,
                _ => Error.Unexpected("entry.save_failed", "The task was not saved."),
            });
        }

        ApplyFilter();
        Changed?.Invoke();
        return id;
    }

    /// <summary>
    /// Brings in a plan — a block of entry text naming one or more prompts — and
    /// turns it into backlog entries in one step. Per ADR 0007 this is a use case
    /// over the same grammar every entry already goes through, so the only thing
    /// this class adds on top of an ordinary save is showing what the import
    /// produced.
    /// <para>
    /// Reloads the row list afterwards, the same way <see cref="ShowSpawnedOccurrenceAsync"/>
    /// does for a completed repeat: created and updated entries are not the rows
    /// this list already holds, so a refresh is the only way they show up without
    /// waiting for whatever the next unrelated reload happens to be.
    /// </para>
    /// <para>
    /// Returns the message the dialog reports, on either outcome. There is no
    /// separate error channel: a validation failure ("nothing parsed to a title")
    /// and a success ("3 created, 1 updated") are both a sentence for the reader,
    /// and the dialog shows whichever one it was handed.
    /// </para>
    /// <para>
    /// The dialog's repository matches travel through untouched, the same as its
    /// default repository: which name means which repository is the module's
    /// question, and this class carries the reader's answer rather than
    /// interpreting it.
    /// </para>
    /// </summary>
    public async Task<string> ImportPlanAsync(
        string rawText,
        string? defaultRepo = null,
        IReadOnlyDictionary<string, string>? repoMatches = null,
        bool layOutOnRoadmap = false)
    {
        SetSaveState(AppSaveState.Saving);

        Result<ImportPlanResultDto> result;
        try
        {
            result = await _entryUseCases.ImportPlanAsync(rawText, defaultRepo, repoMatches, layOutOnRoadmap: layOutOnRoadmap);
        }
        catch
        {
            SetSaveState(AppSaveState.Error);
            return "Import failed.";
        }

        SetSaveState(AppSaveState.Saved);

        return result switch
        {
            Ok<ImportPlanResultDto>(var imported) => await ImportedAsync(imported),
            Error error => error.Message,
            Failure { Error: var error } => error.Message,
        };

        async Task<string> ImportedAsync(ImportPlanResultDto imported)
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
        // is no longer owed either.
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
        // (local ADR 0071 §2), as they are one Ctrl+Z.
        using var change = ChangeContext.BeginIfNone(ChangeActor.Person, $"deleting “{row.PreviewTitle}”");

        if (await DeleteOneAsync(row) is Error or Failure) return;

        await NormalizeOrderAsync();
        ApplyFilter();
    }

    /// <summary>
    /// Takes one row out of the store and the list, and nothing after that: no
    /// renumbering and no refilter, because those are per batch and this is per
    /// row. <see cref="DeleteRowAsync"/> is one row and the batch work;
    /// <see cref="BulkDeleteAsync"/> is N of these and the batch work once.
    /// <para>
    /// A store that throws comes back as a value rather than out of here, so a
    /// batch can carry on past it and say which row it was (guideline 0004). The
    /// single-row path reads the same value and stops, which is what it did when
    /// the catch was inline. A row that was never saved has nothing in the store
    /// to refuse and simply leaves the list.
    /// </para>
    /// </summary>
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
                var deleted = await _entryUseCases.DeleteAsync(id);
                Error? refusal = deleted switch
                {
                    Error error => error,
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

    /// <summary>
    /// Takes back the last change and says so in a toast.
    /// <para>
    /// A save still waiting on its debounce is written first, so the typing it
    /// carries is part of the history rather than landing after the undo and
    /// putting the text straight back.
    /// </para>
    /// <para>
    /// A text change is undone as a merge rather than a rewrite: the change is
    /// taken out of what the store holds now, so a write somebody else made since
    /// stays (<see cref="EntryTextMerge"/>).
    /// </para>
    /// </summary>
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

            // An add whose delete the store refused took nothing back: the step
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
    private void RecordSave(TaskItemDto entry, bool created, string? before, bool open)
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

    private async Task FlushPendingSavesAsync()
    {
        List<Guid> pending;
        lock (_debounceTimers)
        {
            pending = [.. _debounceTimers.Keys];
        }

        foreach (var row in Rows.Where(row => pending.Contains(row.Key)).ToList())
        {
            // Saved only while its arm was still waiting: one that came due while an
            // earlier row was saving has been saved by its own callback, and saving a
            // new row twice would make two entries of it.
            if (CancelDebounce(row)) await SaveRowAsync(row, isFlush: false);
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
    /// place it had, or null when it is no longer in the list.</summary>
    private async Task<(string Text, int Index)?> RemoveRecordedAsync(Guid recordedId)
    {
        if (RowFor(recordedId) is not { } row) return null;

        var text = row.RawText;
        var index = Rows.IndexOf(row);

        if (await DeleteOneAsync(row) is Error or Failure) return null;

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

            var visible = SortableVisibleRows().ToList();
            return !visible.SequenceEqual(StatusSortOrder(visible));
        }
    }

    /// <summary>
    /// Re-ranks the rows the filters show by status — done, in progress, ready,
    /// draft, archived — and inside each status by the number a title starts
    /// with, keeping the hand-made order among the unnumbered rows after them.
    /// <para>
    /// Only among the slots those rows already hold in the whole list: a row the
    /// filters hide keeps its exact position, so narrowing the list and sorting it
    /// never reshuffles work the reader cannot see. An unsaved draft stays put too;
    /// it has no rank to write yet.
    /// </para>
    /// <para>
    /// A row never lands above one it is waiting for — see
    /// <see cref="StatusSortOrder"/>.
    /// </para>
    /// </summary>
    public async Task SortVisibleByStatusAsync()
    {
        var visible = SortableVisibleRows().ToList();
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

    private IEnumerable<EntryRow> SortableVisibleRows() =>
        FilteredRows.Where(row => row.IsPersisted && !row.IsReadOnly);

    /// <summary>
    /// The status order of <paramref name="visible"/> (given in list order), held
    /// to one constraint: a row comes after every row it is waiting for.
    /// <para>
    /// "Waiting for" is the resolved <c>after:</c> chain, followed through rows
    /// the filters hide so a hidden middle step still orders its two ends, and
    /// stopping at a done or archived predecessor — that one is no longer waited
    /// for, and sorts by its own status. A predecessor takes the best rank of
    /// anything waiting on it, so a draft first step of in-progress work rises
    /// with it instead of sinking the work below the drafts. Ties go by the
    /// title's leading number (<see cref="TitleNumber"/>), then the hand-made
    /// order; a cycle, which only a hand edit can write, is broken at
    /// its best-ranked row rather than refusing to sort.
    /// </para>
    /// </summary>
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

        var number = visible.ToDictionary(row => row, row => TitleNumber(row.PreviewTitle));
        var remaining = visible.ToList();
        var placed = new HashSet<EntryRow>();
        var sorted = new List<EntryRow>(visible.Count);
        while (remaining.Count > 0)
        {
            var unblocked = remaining.Where(row => waitsFor[row].All(placed.Contains)).ToList();
            var next = (unblocked.Count > 0 ? unblocked : remaining)
                .Aggregate((best, row) =>
                    rank[row] < rank[best]
                    || (rank[row] == rank[best] && CompareTitleNumbers(number[row], number[best]) < 0)
                        ? row
                        : best);

            remaining.Remove(next);
            placed.Add(next);
            sorted.Add(next);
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

    /// <summary>
    /// Ticks the entry off on <paramref name="today"/>, or unticks it.
    /// <para>
    /// Ticking an entry whose status is not yet an end state also moves it to
    /// Done, in the same save (<c>.devbook/domain/work/flow.md#task-lifecycle</c>): a
    /// person who ticks something off has finished the work, and a row that read
    /// "In progress" under Completed was the list contradicting itself. It goes
    /// through the status picker's own rewrite, so the steps follow the same way.
    /// An entry already Done or Archived keeps its status — Archived is further
    /// along than Done, not short of it. The two stay separate facts in the other
    /// direction: reaching Done through the picker does not tick, and unticking
    /// clears the date without reopening anything. The day comes from the caller
    /// for the reason the scheduling methods above give.
    /// </para>
    /// </summary>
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

    /// <summary>
    /// A plan task row's check-off (local ADR 0072 §5;
    /// <c>.devbook/domain/work/requirements.task.md#requirement-a-task-row-in-a-plan-is-checked-off-like-any-task</c>):
    /// the box reads <see cref="EntryRow.IsPreviewFinished"/>, the fact the row's Done
    /// badge reads, so an entry moved to Done with no completion date — a prompt whose
    /// pull request merged — shows ticked. Unticking a finished entry reopens it in one
    /// save: the date cleared and a Done status moved back to Ready, the open status a
    /// plan's work waits in. Archived keeps its status, as <see cref="ToggleCompletedAsync"/>
    /// treats it: further along than Done, and not a state a tick undoes. Ticking an open
    /// entry is <see cref="ToggleCompletedAsync"/>'s tick. The list row keeps its own
    /// untick, which clears the date and reopens nothing.
    /// </summary>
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

    /// <summary>
    /// Points the entry at a repository, or at none when handed nothing. A
    /// <c>`repo:`</c> write rather than an <c>`@area`</c> one — see
    /// <see cref="RepositoryFor"/> for why those are different facts.
    /// <para>
    /// Only the target the picker is showing changes. An entry may name several
    /// (<c>.devbook/domain/work/features.task.md#multi-repo-targeting</c>) while the control
    /// speaks about one, so the rest are left exactly as the text wrote them: a
    /// single-choice control is not a reason to silently drop the second
    /// repository somebody typed.
    /// </para>
    /// </summary>
    public async Task ChangeRepositoryAsync(EntryRow row, string? repositoryAlias)
    {
        ArgumentNullException.ThrowIfNull(row);

        var chosen = string.IsNullOrWhiteSpace(repositoryAlias) ? null : repositoryAlias.Trim();

        // The repository the picker shows, which is the one a pick replaces: the first
        // one offered right now, so an archived repository hidden by show archived is
        // kept rather than silently swapped out (local ADR 0029, §3).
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

    /// <summary>
    /// Marks the entry blocked by hand as of <paramref name="today"/>, or
    /// unblocks it.
    /// <para>
    /// A flag to the caller and a date in the text. The person says "blocked" or
    /// "not any more"; what is written down is since when, and the day comes from
    /// the caller for the reason the scheduling methods above give. Marking an
    /// entry that is already marked keeps the day it was marked — re-dating it
    /// would make "since when" mean "since somebody last pressed the button".
    /// </para>
    /// <para>
    /// Nothing else moves. The status, the tick and the chain are all left as they
    /// were: the mark is a person's statement that something outside the backlog
    /// is in the way, not a lifecycle step, and not the Blocked readiness the
    /// chain derives from <c>after:</c> tokens — that one this pane never writes.
    /// </para>
    /// </summary>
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

    /// <summary>
    /// What a row waits on, as real ids wherever the text's <c>after:</c> values
    /// can be read as one.
    /// <para>
    /// <see cref="EntryRow.PreviewDependsOn"/> is the text as written, and an
    /// import that named a step from an earlier sitting wrote its local
    /// <c>id:</c> through unresolved (see <see cref="DependencyResolution"/>).
    /// Everything that reads a dependency — the list's chain, the pane's
    /// "Waiting for", the picker's chips — reads this instead, so a stored slug
    /// still names the entry it meant; and the picker writes what it read, so
    /// the first edit heals the text. A value nothing here can name comes
    /// through as written, and still blocks.
    /// </para>
    /// </summary>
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

    /// <summary>
    /// One value built over the rows, kept until anything it was built from may have
    /// moved, so a screen that asks once per row it draws builds it once per change.
    /// <para>
    /// It is read again when a row's text, id or plan changes
    /// (<see cref="EntryRow.EditStamp"/>, which also covers a keystroke in the body
    /// or the raw editor, neither of which raises anything), when the list is replaced
    /// or grows or shrinks, and
    /// when <see cref="_rowsVersion"/> moves, which every <see cref="Changed"/>, every
    /// <see cref="ApplyFilter"/> and a reorder in place (<see cref="NormalizeOrderAsync"/>)
    /// do.
    /// </para>
    /// <para>
    /// The stamps are read before the build and stored with it, as one object: a change
    /// landing on another thread while this one builds leaves stamps that no longer
    /// match, so the next read builds again instead of keeping a stale value, and a
    /// reader on another thread never pairs one change's value with another's stamps.
    /// </para>
    /// </summary>
    private sealed class RowsReading<T>
    {
        private sealed record Reading(List<EntryRow> Rows, int Count, int Version, int EditStamp, T Value);

        private volatile Reading? _last;

        public T Of(List<EntryRow> rows, int version, Func<List<EntryRow>, T> build)
        {
            var count = rows.Count;
            var edits = EntryRow.EditStamp;

            var last = _last;
            if (last is not null
                && last.Version == version
                && last.EditStamp == edits
                && ReferenceEquals(last.Rows, rows)
                && last.Count == count)
            {
                return last.Value;
            }

            var value = build(rows);
            _last = new Reading(rows, count, version, edits, value);
            return value;
        }
    }

    /// <summary>Moved on by every <see cref="Changed"/>, every <see cref="ApplyFilter"/>
    /// and every reorder in place; a <see cref="RowsReading{T}"/> built under an earlier
    /// value is not read again.</summary>
    private int _rowsVersion;

    private void ForgetRowReadings() => Interlocked.Increment(ref _rowsVersion);

    /// <summary>Builds <paramref name="reading"/>'s value over the rows as they stand,
    /// or hands back the one it kept.</summary>
    private T Read<T>(RowsReading<T> reading, Func<List<EntryRow>, T> build) =>
        reading.Of(Rows, Volatile.Read(ref _rowsVersion), build);

    private readonly RowsReading<DependencyResolution.CandidateIndex> _dependencyIndex = new();

    /// <summary>
    /// The resolver's index over the rows as they stand, built at most once per
    /// change rather than once per row asked (<see cref="RowsReading{T}"/>).
    /// <para>
    /// A row's chain, its "Waiting for" line and the picker's chips each resolve
    /// on every render, and a render follows every keystroke, so building the
    /// candidates per call made one render quadratic in the rows. A reorder in place
    /// matters here because it moves which of two same-named steps counts as the first.
    /// </para>
    /// </summary>
    private DependencyResolution.CandidateIndex DependencyIndex() =>
        Read(_dependencyIndex, static rows => new DependencyResolution.CandidateIndex(DependencyCandidates(rows)));

    /// <summary>Every persisted row as the resolver sees it.</summary>
    private static List<DependencyResolution.Candidate> DependencyCandidates(List<EntryRow> rows) =>
        [.. rows
            .Where(row => row.Id is not null)
            .Select(row => new DependencyResolution.Candidate(row.Id!.Value, row.PreviewImportItemId, row.ImportPlanId))];

    private readonly RowsReading<IReadOnlyList<TaskLookupCandidate>> _lookupCandidates = new();

    /// <summary>
    /// The rows as the Tasks lookup matches over them, for the screens that ask which
    /// task a session or a pull request belongs to (local ADR 0042, V8). The same list
    /// instance until something it was read from may have moved
    /// (<see cref="RowsReading{T}"/>), so a lookup asked once per drawn cell builds its
    /// matching once. Every <see cref="Changed"/> counts, because a row's links, source
    /// or status can change in place where the list and the rows' text do not show it.
    /// </summary>
    IReadOnlyList<TaskLookupCandidate> ITaskLookupCandidates.Candidates =>
        Read(_lookupCandidates, static rows => TaskLookupCandidates.Of(rows));

    /// <summary>Attaches a place, or detaches what was attached. A path and never a
    /// copy, and one place and never a list — both decisions live on
    /// <see cref="Attachment"/>, which also turns a blank path into "nothing
    /// attached" so this method does not have to.</summary>
    public async Task ChangeAttachmentAsync(EntryRow row, string? path) =>
        await RewriteMetadataAsync(row, EntryTextParser.WithAttachment(row.RawText, Attachment.From(path)));

    /// <summary>
    /// The whole body, per keystroke, debounced for the same reason a note is
    /// (see <c>interaction-guidelines.md#auto-save-no-save-buttons</c>) — prose is prose, and a save per character would be a save per character.
    /// <para>
    /// The body rather than the note, because the pane's editor holds the prose and
    /// the steps' <c>##</c> chapters together. A writer scoped to the prose would
    /// silently discard a chapter somebody typed into it, which is the one thing a
    /// raw-ish surface must never do.
    /// </para>
    /// <para>
    /// It raises no <see cref="Changed"/>, as <see cref="OnRawTextInput"/> raises
    /// none: every screen that hears it would draw again per character, and the
    /// editor already shows what was typed. The save after the pause raises it, and
    /// the list row's steps catch up then.
    /// </para>
    /// </summary>
    public void ChangeBody(EntryRow row, string body)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (row.IsReadOnly) return;

        var rewritten = EntryTextParser.WithBody(row.RawText, body);
        if (string.Equals(rewritten, row.RawText, StringComparison.Ordinal)) return;

        row.RawText = rewritten;
        ScheduleDebouncedSave(row);
    }

    /// <remarks>
    /// The one choke point every field on this pane goes through, and now the one
    /// place that can say whether the write landed. Nothing that changes for the
    /// single-row callers: a rewrite that was refused still leaves the text held
    /// locally and the indicator saying Saved, exactly as it did. The result is
    /// there for the bulk methods, which have to count.
    /// <para>
    /// A skipped rewrite — read-only, or text that did not change — answers
    /// success, because nothing failed. Telling the two apart is the caller's job
    /// and the bulk methods do it before they get here, since only they know
    /// whether "no change" is a row to count or a row to ignore.
    /// </para>
    /// </remarks>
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
    // line and saves the text (ADR 0002 — the module owns the entry text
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

    /// <summary>Points every picked entry at one repository, replacing whatever
    /// each of them targeted before.
    /// <para>
    /// Replace and not edit, which is the one place this differs from
    /// <see cref="ChangeRepositoryAsync"/>. That control speaks about the single
    /// target it is showing and leaves any others as the text wrote them; this one
    /// says "these all belong to this project now", and leaving a second target
    /// behind would make that false on exactly the rows that had one.
    /// </para>
    /// <para>
    /// Nothing at all when handed nothing. Clearing every target is not one of the
    /// changes this bar offers — a repository is set-only here — so an empty pick
    /// is a reader who has not chosen yet rather than one asking to unfile
    /// twenty entries.
    /// </para></summary>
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

    /// <summary>
    /// Adds tags to every picked entry, leaving each row's own where they were.
    /// <para>
    /// Union rather than replace, and this is the field where that matters most: a
    /// bulk edit that wrote the picked set would take every other tag off every
    /// row, and tags are how this backlog is cross-cut. The target set is worked
    /// out here, per row, and handed to the parser's existing
    /// <c>WithTags</c> — the UI composes no token of its own (ADR 0002).
    /// </para>
    /// <para>
    /// Starts from <see cref="EntryRow.PreviewEditableTags"/>, the metadata line
    /// and the title's people together, because that is the set the writer treats
    /// as whole: a union built on the metadata line alone would hand it a set with
    /// no people in it, and it would take every <c>@name</c> off every title as
    /// the price of adding <c>#q4</c>.
    /// </para>
    /// </summary>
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

    /// <summary>
    /// Deletes every picked entry.
    /// <para>
    /// The one bulk act that is not a rewrite, so it does not go through
    /// <see cref="ApplyToSelectionAsync"/> — but it answers in the same shape,
    /// because the caller's question is the same: how many went, how many were
    /// left alone, which ones the store refused. <c>Updated</c> is the count
    /// deleted; <c>Unchanged</c> is the read-only rows, skipped exactly as the
    /// rewrites skip them.
    /// </para>
    /// <para>
    /// Per row it is <see cref="DeleteOneAsync"/>, the same steps the single-row
    /// bin takes; per batch the renumber and the refilter happen once at the end
    /// rather than N times, and the refilter is what empties the selection — a
    /// picked row that is no longer in view is no longer picked, so the bar goes
    /// away on its own rather than being told to.
    /// </para>
    /// <para>
    /// No transaction, for the reason <see cref="ApplyToSelectionAsync"/> gives:
    /// a refusal on one row does not undo the rows before it and does not stop
    /// the rows after it. It is counted and named instead.
    /// </para>
    /// </summary>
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

            if (removed is Error error) failures.Add(new BulkEditFailure(row.TaskId, row.PreviewTitle, error));
            else if (removed is Failure { Error: var failed }) failures.Add(new BulkEditFailure(row.TaskId, row.PreviewTitle, failed));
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

    /// <summary>
    /// One field's rewrite, run down the picked rows.
    /// <para>
    /// <paramref name="rewrite"/> is handed a row and returns that row's text with
    /// the field changed — never a line, never a template. A row whose text comes
    /// back identical is counted as unchanged and not saved, the skip-if-unchanged
    /// the <c>ReorderTasks</c> and <c>ReconcileRepositoryIds</c> handlers both do:
    /// a save per row over twenty rows where nothing moved is twenty writes, a
    /// count that overstates itself, and twenty saved-flashes for nothing.
    /// </para>
    /// <para>
    /// A refusal on one row does not stop the rest and does not throw. There is no
    /// transaction over N saves here and inventing one would mean either holding
    /// twenty entries in memory to roll back or refusing the whole batch because of
    /// one bad row — so the honest answer is the one that comes back: this many
    /// written, this many skipped, these ones refused (guideline 0004).
    /// </para>
    /// </summary>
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

            if (saved is Error error) failures.Add(new BulkEditFailure(row.TaskId, row.PreviewTitle, error));
            else if (saved is Failure { Error: var failed }) failures.Add(new BulkEditFailure(row.TaskId, row.PreviewTitle, failed));
            else updated++;
        }

        Changed?.Invoke();

        return new BulkEditOutcome(updated, unchanged, failures);
    }

    /// <summary>
    /// Whether the store still holds the entry as this list read it, and the
    /// version it holds, so the save that follows can be pinned to it.
    /// <para>
    /// The list keeps the entry it read, not its version, so the two are read
    /// here: the version first, then the entry. A write landing between the two
    /// reads shows as changed text, and one landing after them as a version the
    /// pinned save refuses — either way the older text is not written over it.
    /// </para>
    /// <para>
    /// Not changed, and no version, for a row with nothing stored to compare, a
    /// store that keeps no versions, or one that cannot be read now: the save
    /// then goes as an unpinned one would, and reports its own refusal.
    /// </para>
    /// </summary>
    private async Task<(bool ChangedElsewhere, DateTimeOffset? Version)> ReadVersionAsReadAsync(EntryRow row)
    {
        if (row.Id is not { } id || !_entries.TryGetValue(id, out var loaded)) return (false, null);

        try
        {
            var version = await _entryUseCases.GetUpdatedAtAsync(id);
            if (version is null) return (false, null);

            var stored = await _entryUseCases.GetAsync(id);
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

    /// <summary>
    /// Writes every save still waiting on its debounce, then disposes. This is the
    /// end a window's scope gives its state (local ADR 0043 §5): closing a
    /// popped-out window, or the WebView reloading its page, disposes the scope its
    /// <c>BlazorWebView</c> opened, asynchronously, and an edit typed in the last
    /// debounce interval would otherwise be dropped with the timer that held it.
    /// <para>
    /// The disposal runs whether or not the flush did. <see cref="Dispose"/> alone is
    /// the synchronous end, for a host that throws the state away without a store
    /// worth writing to; it writes nothing. The main window's own close is not
    /// covered: MAUI ends its scope without waiting while the app quits.
    /// </para>
    /// </summary>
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

    /// <summary>
    /// Hands back everything that outlives the gesture that started it: the
    /// store subscription, every armed debounce, and the timed callbacks already
    /// in flight.
    /// <para>
    /// The cancellation matters as much as the timer disposal, and is why the
    /// order here is cancel-then-dispose. Disposing an <see cref="ITimer"/> does
    /// not stop a callback that has already begun, and the save flash is a bare
    /// delay with no timer to dispose at all — so both read the token instead,
    /// and see a cancellation that was raised before this method took the lock.
    /// </para>
    /// </summary>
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
            foreach (var timer in _debounceTimers.Values)
            {
                timer.Dispose();
            }

            _debounceTimers.Clear();
        }

        // Cancelling the lifetime above already ended the wait, since the settle's
        // token is linked to it; this only gives back the source it was waiting on.
        _saveStateSettle?.Dispose();
        _saveStateSettle = null;

        _lifetime.Dispose();
    }

    // --- Picking up somebody else's writes --------------------------------

    /// <summary>
    /// Starts over from the store because something else wrote to it: the Inbox
    /// routing an item into entries, a sync pull landing another device's
    /// edits, or anything else on this machine that raised
    /// <see cref="WrittenElsewhere"/> — the MCP server, above all. The shell is
    /// what calls, because only the shell sees both the pane and whatever wrote.
    /// <para>
    /// This used to sit beside a timer that watched the database's timestamp
    /// for a second machine writing to the same file through a synced folder —
    /// the arrangement local ADR 0005 replaces with the sync service, and the
    /// one the Storage settings now warn against. With that gone, a write from
    /// outside this list arrives through whoever made it, and this is the
    /// door.
    /// </para>
    /// <para>
    /// The one guard it keeps is the timer's: a reload replaces every row, and
    /// doing that under a live caret or a save still on its way to the store
    /// would take typed text off the screen. Two carets, not one — the raw
    /// hatch says so through <see cref="EditingRow"/>, and the detail pane's
    /// markdown block says so by having a debounced save pending, because it
    /// writes through <see cref="ChangeBody"/> and never opens a hatch at all.
    /// In that case the reload is owed rather than dropped: it runs the moment
    /// the editor closes or the save lands, which is what "the change lands
    /// once you are done" means on screen.
    /// </para>
    /// </summary>
    public async Task ReloadFromStoreAsync()
    {
        if (_untilDisposed.IsCancellationRequested) return;

        // A sync pull's writes are not heard through OnTaskWritten; this is the
        // first the list knows of them.
        _storeMayBeAhead = true;

        if (EditingRow is not null || SaveIsPending)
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

    /// <summary>
    /// A task was written on this machine. Passed on as
    /// <see cref="WrittenElsewhere"/> unless the write was this list's own.
    /// <para>
    /// Only passed on, never answered here: the signal arrives on the writer's
    /// thread — a request thread for the MCP server — and a reload replaces the
    /// rows the renderer is reading, so it belongs on the shell's dispatcher,
    /// which is where the shell's other reloads already run. A write the sync
    /// merge applies never gets this far, because the merge suppresses the
    /// signal; the shell reloads for a pull on the worker's own event instead.
    /// </para>
    /// </summary>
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

    /// <summary>
    /// The repository this row targets, or null when it names none the workspace
    /// knows. What makes an entry pushable is its <c>`repo:`</c> token naming a
    /// repository configured in Settings.
    /// <para>
    /// The entry's <c>`@area`</c> is deliberately not consulted. An area is "a
    /// self-chosen grouping the person files an entry under — the taxonomy belongs
    /// to the person, not the product" (<c>.devbook/domain/work/domain.md#area</c>), and
    /// <c>repo_ids</c> is the field that targets repositories
    /// (<c>.devbook/domain/work/features.task.md#multi-repo-targeting</c>). Reading the area
    /// instead is what made every imported entry read "No repo": a plan files its
    /// entries under a pile such as <c>@repos</c> and names the repository in
    /// <c>repo:</c>, exactly as the grammar says to.
    /// </para>
    /// <para>
    /// The first target that resolves, because an entry may name several and the
    /// controls that ask this — the picker, the colour mark, the push button — each
    /// speak about one. Which repositories an entry targets in full is the text's
    /// answer, and the text is where a second one is written.
    /// </para>
    /// </summary>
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

    /// <summary>
    /// What each of the entry's references points at now, in the stored order.
    /// <para>
    /// Asked of the Devbook the first time a render wants it for this entry's
    /// repository and list, and held until either moves — which is how a new
    /// selection, a reference added or removed, a reload that brought a write from
    /// elsewhere, and a <c>repo:</c> change all re-read without each of them having
    /// to remember to. Until the answer lands the references are drawn as
    /// unverified, under their own text, so the chips appear at once and fill in.
    /// </para>
    /// </summary>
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

    /// <summary>
    /// Every page and chapter the entry's repository offers a picker, in reading
    /// order. Read once per repository and held, because a devbook changes far less
    /// often than a picker redraws; <see cref="ForgetDevbookTargets"/> is how the
    /// picker asks again each time it is opened. Empty while the read is in flight
    /// and for a repository with no devbook to list — a typed reference is still
    /// accepted.
    /// <para>
    /// An empty answer is not held as the last word. A new task's picker used to
    /// offer nothing but <c>Add "…"</c>: the repository's devbook database was still
    /// being built when the picker first asked, the empty answer was kept for the
    /// repository, and nothing asked again while the picker stayed open. So an
    /// empty answer for a repository arms a retry, and when its wait is over
    /// <see cref="Changed"/> is raised so the open picker asks again — up to
    /// <see cref="DevbookTargetsMaxRetries"/> times, which bounds what a repository
    /// with no devbook costs. A closed picker does not ask, so it stops the retries
    /// by itself. The answer lands through <see cref="Changed"/> too, which is what
    /// redraws an open picker with what arrived.
    /// </para>
    /// <para>
    /// The alias is read on every call rather than once per picker, so a
    /// repository set on the entry while the picker is open is the one asked next.
    /// </para>
    /// </summary>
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
    /// already names. A reference it already holds changes nothing.</summary>
    public Task AddDevbookReferenceAsync(EntryRow row, string reference)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(reference);

        var normalized = NormalizeDevbookReference(row, reference);

        return WriteDevbookReferencesAsync(
            row,
            current => current.Contains(normalized, StringComparer.Ordinal) ? null : [.. current, normalized]);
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

    /// <summary>
    /// Replaces the entry's references with <paramref name="references"/>, through
    /// the module, and shows what it kept.
    /// <para>
    /// Saved at once rather than debounced: picking a chapter or dropping one is a
    /// decision, not typing. A refusal — a value that names no page — is said twice,
    /// the way a GitHub failure is: on the entry, where it stays until the next write
    /// lands, and on a toast for a reader who has looked away. The band reads Error
    /// rather than Saved, because nothing was written and the chips still show the
    /// list as it was. A refused write behind a band still saying Saved is the gap
    /// this list has had before, and this field does not reopen it.
    /// </para>
    /// <para>
    /// A row the store has not seen yet has nowhere to keep them, so this does
    /// nothing for one; the pane does not offer the field until the entry has been
    /// saved once.
    /// </para>
    /// </summary>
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

    /// <summary>
    /// Writes the list <paramref name="change"/> makes of the entry's references as
    /// they stand once every earlier write has landed, or nothing when it answers
    /// null.
    /// <para>
    /// One at a time, and each computed from the list the last one stored. A write
    /// used to be the row's list plus the pick, and the row learned of a write only
    /// once it had landed — so a second pick made while the first was saving, or a
    /// chip removed meanwhile, was computed from the list without the first, and its
    /// save put that list back. The list is read from the entry the state last
    /// heard from the store, not from <paramref name="row"/>, because a reload
    /// between the two builds a new row for the same entry.
    /// </para>
    /// </summary>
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

        Result<TaskItemDto> saved;
        try
        {
            saved = await _entryUseCases.SetDevbookReferencesAsync(id, references, _untilDisposed);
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
            Ok<TaskItemDto>(var entry) => Saved(entry),
            Error error => Refused(error),
            Failure { Error: var error } => Refused(error),
        });

        Task Saved(TaskItemDto entry)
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

    /// <summary>
    /// A reference typed without its devbook root, in the form this repository's
    /// own pages are listed in; anything else exactly as typed.
    /// <para>
    /// The module stores a path whose first folder is a devbook area under
    /// <c>.devbook/</c> for every writer (see <c>TaskDevbookReference</c>), which is
    /// the current layout. It cannot see which layout a repository is on; this can,
    /// through the pages the picker was offered, so a repository still on the
    /// legacy layout — <c>.domain/</c> at its root — gets its own form instead.
    /// With nothing listed the value is handed on as typed, and the module's rule
    /// decides.
    /// </para>
    /// </summary>
    public string NormalizeDevbookReference(EntryRow row, string reference)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(reference);

        // A Brain address (#brain:…, local ADR 0053) names no repository page; it is
        // compared in its one spelling, the one the task stores.
        if (Backlog.SharedKernel.BrainNoteAddress.TryParse(reference, out var brain)) return brain.Value;
        if (reference.Length == 0 || reference[0] is '.' or '/' or '#') return reference;

        var hash = reference.IndexOf('#');
        var path = hash < 0 ? reference : reference[..hash];
        var anchor = hash < 0 ? string.Empty : reference[hash..];

        var page = CachedDevbookTargets(DevbookRepositoryAliasFor(row) ?? string.Empty)
            .FirstOrDefault(target => target.Level == 0
                && (string.Equals(target.Reference, DevbookRoot + path, StringComparison.OrdinalIgnoreCase)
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

    /// <summary>
    /// Sets aside <paramref name="hours"/> for the entry on <paramref name="on"/> — a new
    /// block, or a new figure for the day's block — or, for null, takes the day's block
    /// away. The other days' blocks stand.
    /// <para>
    /// Saved at once, through the module, the way a Devbook reference is: a figure set or
    /// a block removed is a decision, not typing. A refusal — hours of zero or less, or
    /// more than a day — is said on the entry and on a toast, and the band reads Error.
    /// The person's own plan for the Calendar: nothing here reaches the roadmap.
    /// </para>
    /// <para>
    /// A row the store has not seen has nowhere to keep them, so this does nothing for
    /// one; nor does it for a read-only row.
    /// </para>
    /// <para>
    /// Answers the module's refusal, so the editor's planned-hours form can put it on the
    /// field whose rule it names (local ADR 0079); anything that wrote nothing — a row with
    /// nowhere to keep hours, a change to what the day already holds — answers success.
    /// </para>
    /// </summary>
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

        Result<TaskItemDto> saved;
        try
        {
            saved = await _entryUseCases.SetPlannedHoursAsync(id, blocks, _untilDisposed);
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
            Ok<TaskItemDto>(var entry) => Saved(entry),
            Error error => Refused(error),
            Failure { Error: var error } => Refused(error),
        };

        Result Saved(TaskItemDto entry)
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

    /// <summary>
    /// Links an AI session or a pull request to an entry, by hand — the In progress
    /// view's "Link to a task…" and the detail panel's "Link a session or pull
    /// request…" — through the same use case the Backlog server's <c>link_session</c>
    /// and <c>link_change</c> write through, so a link made here and one an agent
    /// made are one kind of record.
    /// <para>
    /// A link the entry already holds is answered as done and not written again: the
    /// session tool is idempotent on the same grounds, and a pull request recorded
    /// twice would draw twice. Returns null on success, else the sentence to show.
    /// </para>
    /// </summary>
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

        Result<TaskItemDto> linked;
        try
        {
            linked = await _entryUseCases.LinkToIssueAsync(id, repo, key, targetType, _untilDisposed);
        }
        catch (Exception) when (!_untilDisposed.IsCancellationRequested)
        {
            const string failed = "Couldn't link it to the entry.";
            AnnounceRowFailure(row, failed, WorkLinkFailureTestId);
            return failed;
        }

        return linked switch
        {
            Ok<TaskItemDto>(var updated) => Linked(updated),
            Error error => NotLinked(error),
            Failure { Error: var error } => NotLinked(error),
        };

        string? Linked(TaskItemDto updated)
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

    /// <summary>
    /// Takes an AI session or a pull request off an entry, by hand — the unlink on
    /// each linked card of the detail panel — through
    /// <see cref="ITaskItems.UnlinkFromIssueAsync"/>, the counterpart of the use
    /// case <see cref="LinkWorkAsync"/> writes through. A session still live, or a
    /// pull request of the reader's still open, goes back to "Not linked to a task".
    /// <para>
    /// A link the entry does not hold is answered as done. Returns null on success,
    /// else the sentence to show.
    /// </para>
    /// </summary>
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

        Result<TaskItemDto> unlinked;
        try
        {
            unlinked = await _entryUseCases.UnlinkFromIssueAsync(id, repo, key, targetType, _untilDisposed);
        }
        catch (Exception) when (!_untilDisposed.IsCancellationRequested)
        {
            const string failed = "Couldn't unlink it from the entry.";
            AnnounceRowFailure(row, failed, WorkLinkFailureTestId);
            return failed;
        }

        return unlinked switch
        {
            Ok<TaskItemDto>(var updated) => Unlinked(updated),
            Error error => NotUnlinked(error),
            Failure { Error: var error } => NotUnlinked(error),
        };

        string? Unlinked(TaskItemDto updated)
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
            Error error => string.IsNullOrWhiteSpace(error.Message) ? refusal : error.Message,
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
            var linked = await _entryUseCases.LinkToIssueAsync(
                id,
                link.RepoFullName,
                link.IssueNumber.ToString(),
                EntryProjectionDto.IssueTargetType);

            if (linked is Ok<TaskItemDto>(var updated))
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

    // PushSubItemToGitHubAsync used to sit here, filing one step as an issue of its
    // own. It is gone with the two buttons that reached it, and deliberately this
    // time: `.devbook/domain/work/domain.md` gives ProjectionRef to TaskItem and says
    // a Sub-Item "may project to GitHub issue task-list checkboxes" — checkboxes
    // inside the entry's issue. A step that was its own issue had nowhere to record
    // the link, so nothing could tell that it had already been pushed. The method
    // and its test went together rather than leaving an orphan on one side or a test
    // guarding a path no reader can take.

    /// <summary>
    /// Re-reads one entry's issue state and the pull requests that reference it.
    /// <para>
    /// <paramref name="announce"/> is what stops a sweep from becoming a parade.
    /// A reader who asked about one row is owed a toast about that row; a reader
    /// who asked about all of them is owed one sentence about all of them, because
    /// the thing that fails at that scale — a dead token, a dead network — fails
    /// identically on every row and would otherwise raise one toast each, queued
    /// eight seconds apart. See <see cref="SyncGitHubAsync"/>, which counts instead.
    /// The inline line on the row is unaffected either way: that is the record, and
    /// every row still gets its own.
    /// </para>
    /// <para>
    /// The answer is written onto the row the list holds when it comes back, looked
    /// up by id (<see cref="LiveRow"/>) — a reload while the read is out replaces
    /// every row, and the answer written onto the one it started from would land
    /// where nobody can see it.
    /// </para>
    /// </summary>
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
        // One the list no longer holds keeps the answer itself, so a caller holding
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
    /// turn comes — looked up by id, and skipped if it is gone or no longer matches.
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

    /// <summary>
    /// Reads whether each pull request the entry's work recorded is open, merged
    /// or closed — and, in the same query, how its checks stand and whether GitHub
    /// is holding it for auto-merge. Recording a pull request does not finish the
    /// entry; this is what says the work actually landed, or what it is waiting on,
    /// and a merge into the default branch or a plan branch is what moves a prompt
    /// entry to Done (<see cref="FinishOwedOnMergeAsync"/>).
    /// <para>
    /// Quietly per pull request: one that cannot be read keeps whatever was last
    /// known, and says nothing out loud. The issue is what an entry was filed as
    /// and has its own line and toast; a pull request is a detail of its work, and
    /// the failure that would take one out — a dead token — already fails the
    /// issue beside it, or the sync that asked.
    /// </para>
    /// <para>
    /// One read of them together, fresh — a person asked — through
    /// Repositories' contract. Onto the row the list holds when it comes back, as
    /// <see cref="ReadDuePullRequestsAsync"/> does: a read written onto a row a reload
    /// replaced is lost to the screen, and still counts as the latest read of its
    /// pull request — enough to make the background check drop its own answer.
    /// </para>
    /// </summary>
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

    /// <summary>
    /// Reads, in the background, the pull requests of entries that have not
    /// landed yet as far as the list knows, so a merged one shows merged without the
    /// reader pressing the sync button. The shell asks after the list loads and after
    /// every reload; the list is already on screen by then and nothing about it waits
    /// on this.
    /// <para>
    /// What is due (<see cref="PullRequestDue"/>): a pull request never asked about,
    /// and one last read open or draft — or not read at all — once
    /// <see cref="PullRequestRecheckInterval"/> has passed since it was last asked
    /// about. A pull request is recorded while it is still open, so the first read
    /// is rarely the one that says it merged; a check that only filled in unread pull
    /// requests left that first Open read on screen for the life of the app. Merged
    /// and closed are not asked about again, and nothing is asked about twice within
    /// the interval: an agent's every write reloads the list, and asking on each
    /// would put the network behind all of them. Every entry with a pull request,
    /// whatever its status, because the merge is what finishes the work: a prompt
    /// entry goes Done when its pull request merges into the repository's default
    /// branch or a <c>plan/</c> branch (<see cref="FinishOwedOnMergeAsync"/>), and any
    /// other entry's merge is owed its colour all the same.
    /// </para>
    /// <para>
    /// Not only when the list reloads. The first check arms a tick
    /// (<see cref="ArmPullRequestRecheck"/>), so an app left idle overnight still asks
    /// again once the interval has passed.
    /// </para>
    /// <para>
    /// Quiet throughout — no toast, no line on the row. Nobody asked for this read,
    /// so nobody is owed word of its failure; a pull request that cannot be read
    /// simply stays as it was, for the next interval or the sync button to try.
    /// </para>
    /// <para>
    /// One check at a time. A request that arrives while one runs is owed a single
    /// further pass after it, which is what picks up a pull request recorded in the
    /// meantime; the returned task is the one that will cover the request. Ends at
    /// <see cref="Dispose"/>, between reads: the GitHub reads take no token, so one
    /// already in flight finishes and its answer is dropped.
    /// </para>
    /// </summary>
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

    /// <summary>
    /// Reads the pull requests <paramref name="wanted"/> picks out of the list, and
    /// writes each answer onto every row that records it.
    /// <para>
    /// One read of them all through Repositories' contract
    /// (<see cref="ILinkedPullRequestStates"/>, local ADR 0042 §4), which asks GitHub
    /// once per repository, side by side, for the state, the checks, the review, the
    /// auto-merge request and where a merge went — never one read per pull request in
    /// list order, which on a list of hundreds left a merge recorded today waiting
    /// behind every older one, for minutes. What another reader — the Pull requests
    /// pane, Progress, the side panel — read within the minute is answered from the
    /// contract's one cache, unless <paramref name="fresh"/>. A pull request of an
    /// archived repository is not read at all (local ADR 0029), nor is a number GitHub
    /// does not know; one of a repository that refused waits out the interval.
    /// </para>
    /// <para>
    /// By id rather than by row, and every row looked up again after every write. A
    /// reload replaces every row while a read is in flight — the writes that set one
    /// off are an agent recording exactly this kind of work — and a read written onto
    /// the row it started from would land on a row nobody can see any more. A read that
    /// another — the sync button's, or a merge act's — overtook while it was out is
    /// dropped: the other is no older.
    /// </para>
    /// </summary>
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

    /// <summary>
    /// Arms the tick that keeps the background check going while nothing reloads the
    /// list, once. Periodic on <see cref="PullRequestRecheckInterval"/> — the floor
    /// between two asks about one pull request, so a tick sooner would find nothing
    /// due.
    /// <para>
    /// The tick only raises <see cref="PullRequestRecheckDue"/>; the check itself
    /// runs where the shell's other checks do. The rows are only touched on the
    /// renderer's dispatcher, and the timer fires on a thread of its own — which is
    /// why <see cref="WrittenElsewhere"/> is passed on rather than answered here too.
    /// Armed by the first check rather than at construction, so a host with GitHub
    /// switched off never ticks; one switched off later ticks into the shell's own
    /// feature check, which asks nothing.
    /// </para>
    /// </summary>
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
            // restart (local ADR 0042 §3 keeps only the merge), so a launch reads it once.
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

    /// <summary>
    /// Moves a prompt entry to Done because its pull request merged where the work
    /// lands — the repository's default branch, or a <c>plan/</c> branch
    /// (<see cref="PullRequestLanding"/>). The policy the plan skills already follow,
    /// carried out by the app that reads the merge, so an entry whose pull request
    /// auto-merged overnight is Done without a session to say so.
    /// <para>
    /// The status alone: no sub-item cascade, no completion date, so no recurrence
    /// spawns. Only a move the
    /// lifecycle graph allows — a Ready entry has no edge to Done and stays. Quiet,
    /// like the check that set it off; the row redraws at Done. Kept off the undo
    /// history (<see cref="_outsideHistory"/>): it is not the person's edit, and a
    /// Ctrl+Z meant for their own last change must not take it back instead.
    /// </para>
    /// <para>
    /// On the row as the list holds it <em>now</em>, looked up by id — never the row
    /// the read was written onto. A reload can replace every row while a read is
    /// out, and saving the replaced row's text would put back what it held before
    /// the write that set the reload off.
    /// </para>
    /// <para>
    /// Never from under the person, and never dropped for it. The entry open in the
    /// raw editor stays owed and moves when <see cref="EndEditAsync"/> closes it. A
    /// keystroke's save still pending is landed first, as the person's own save on
    /// the history — again if they typed on during it, up to
    /// <see cref="MaxTypingFlushesBeforeMove"/> times — and the history is then
    /// sealed, so their next keystroke opens a step whose before already says Done
    /// and Ctrl+Z on it cannot take the move back. A save that fails stays owed. An
    /// owed move is let go only when it no longer applies: the entry gone, its pull
    /// request no longer recorded, or the entry no longer one the merge finishes.
    /// </para>
    /// <para>
    /// The status token is written into the row's text as it stands and saved
    /// without the flush's rewrite, because the person may still be typing in it.
    /// Run on the renderer's dispatcher — after a merge read, and when the editor
    /// closes — so no timer thread touches the row, but a keystroke can still land
    /// at any await here. One that lands during the move's save builds on text that
    /// already says Done and is never replaced by the store's copy; its own debounce
    /// saves it. Keystrokes typed through every one of the flushes are the one case
    /// that rides along in the move's save, off the history.
    /// </para>
    /// <para>
    /// Once per entry and pull request in a run, so a person who takes the entry back
    /// to In progress keeps it there. Across a restart, which entries a merge is
    /// settled for is what is kept (<see cref="SettleMerge"/>): a merge restored from
    /// Repositories' settled facts (<see cref="RestoreRememberedOutcomes"/>),
    /// or read again, moves only an entry that is not settled for it. Only one this
    /// device never settled — no finish memory in the host, or the memory lost — moves
    /// its entry again on its first read.
    /// </para>
    /// </summary>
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

            if (saved is Error or Failure)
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

    /// <summary>
    /// The merge act a row's menu offers, or null when there is none to offer.
    /// <para>
    /// The latest recorded pull request the last read offers a merge for, by the rule
    /// the Pull requests pane follows (<see cref="LinkedPullRequest.MergeOffer"/>): open,
    /// not a draft, not in conflict and not stacked on another — or held for auto-merge,
    /// which is offered the way out. The latest because a row's menu names one act on one
    /// pull request, and the one work most recently produced is the one a reader means.
    /// Unread offers nothing: the label has to say which act it is, and only the status
    /// can say that.
    /// </para>
    /// </summary>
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

    /// <summary>
    /// One merge act, through Repositories' contract (local ADR 0042 §3), and
    /// the read that follows it.
    /// <para>
    /// A refusal is a toast and nothing else: it names the entry and, where GitHub's
    /// refusal is a known one, the switch that fixes it (the contract words it). It is
    /// not put on the row's GitHub line, which is the issue's — the entry did nothing
    /// wrong, and the next refresh must not find a stale merge refusal standing where an
    /// issue error would be.
    /// </para>
    /// <para>
    /// The pull request is read again whether the act worked or not. The contract re-read
    /// its repository after the act, so this read is answered from its cache: after a
    /// success it is what makes the link show auto-merge on, or merged; after a refusal it
    /// is what corrects a status that had moved on since the menu was drawn — a pull
    /// request that went clean in the meantime is offered "merge now" next time rather
    /// than the act GitHub just refused.
    /// </para>
    /// </summary>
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
                if (acted is Error error) AnnounceRowFailure(row, error.Message, GitHubFailureTestId);
                else if (acted is Failure { Error: var failed }) AnnounceRowFailure(row, failed.Message, GitHubFailureTestId);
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

    /// <summary>
    /// Says out loud that one row's integration failed, on top of the line the row
    /// already carries.
    /// <para>
    /// Both, not one or the other, and <c>.devbook/design/interaction-guidelines.md#error-states</c>
    /// is why: a widget that failed is a <em>Section</em>-level error and gets an
    /// inline card within that section, while the push or the read the reader asked
    /// for is an <em>Action</em>-level error and gets a toast. A GitHub failure is
    /// both at once. The inline alert is the record that stays with the entry; the
    /// toast is what reaches a reader who had already scrolled away.
    /// </para>
    /// <para>
    /// It names the row because the toast is detached from it — the band is at the
    /// bottom of the window and the entry that failed may not even be on screen,
    /// so "Couldn't push to GitHub." on its own would be a sentence with no subject.
    /// </para>
    /// <para>
    /// Called where the error is assigned rather than where it is drawn. A publish
    /// from markup would re-raise the toast on every re-render, and this list
    /// re-renders on every keystroke somewhere else in it.
    /// </para>
    /// </summary>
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
            await _entryUseCases.RecordUsageAsync(id, TasksCopilotCli.UsageAction);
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
    /// memory is about the old one. Start over from the new store.</summary>
    private async void OnRootChanged()
    {
        EditingRow = null;
        _editingSubItemCount = -1;
        _entries.Clear();

        // Another folder's entries: nothing on the history is about them.
        _history.Clear();
        _persistedOrder = [];

        // A reload owed to the old folder is paid by the one below.
        _reloadDeferred = false;

        // The new folder brings its own registry and its own entries, so the pass
        // runs again before anything is read: a value that was an alias in the old
        // workspace may name a different repository in this one, or none.
        await ReconcileRepositoryIdsAsync();
        await ReloadRowsAsync();
        Changed?.Invoke();
    }

    /// <summary>
    /// Settles every entry's stored repository identity before the rows are read.
    /// <para>
    /// Before the list rather than after it, so the first render already shows the
    /// resolved repository on every chip instead of showing "No repo" and
    /// correcting itself. <c>ReloadRowsAsync</c> rewrites each row's text from the
    /// entry, so a value this pass changed is on screen the moment the rows arrive.
    /// </para>
    /// <para>
    /// A failure is deliberately not surfaced. The pass is a tidy-up of stored
    /// values, not something the person asked for, and every unreconciled value
    /// still reads exactly as it did before — so the honest response to a store
    /// that would not answer is to open the list anyway and try again next start.
    /// </para>
    /// </summary>
    private async Task ReconcileRepositoryIdsAsync()
    {
        try
        {
            _ = await _entryUseCases.ReconcileRepositoryIdsAsync();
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
            _debounceTimers[row.Key] = timer;
            timer.Change(TimeSpan.FromMilliseconds(DebounceMilliseconds), Timeout.InfiniteTimeSpan);
        }
    }

    private async void OnDebounceElapsed(EntryRow row, ITimer timer)
    {
        lock (_debounceTimers)
        {
            // Not this row's arm any more. Disposing a timer does not stop a
            // callback that has already been scheduled, so the typing thread may
            // have re-armed the row in the meantime — and taking that newer
            // timer's entry out here would leave it with nothing able to cancel
            // it, saving text the person has since moved past.
            if (!_debounceTimers.TryGetValue(row.Key, out var armed) || !ReferenceEquals(armed, timer)) return;

            _debounceTimers.Remove(row.Key);
        }

        timer.Dispose();

        if (_untilDisposed.IsCancellationRequested) return;

        await SaveRowAsync(row, isFlush: false);

        Changed?.Invoke();

        // This save may have been the last one pending, which is what a
        // deferred reload was waiting on. Still under a live caret when the
        // raw hatch is open, and the drain declines again in that case.
        await DrainDeferredReloadAsync();
    }

    /// <summary>Disarms the row's debounce, and answers whether one was still
    /// waiting.</summary>
    private bool CancelDebounce(EntryRow row)
    {
        ITimer? timer;

        lock (_debounceTimers)
        {
            _debounceTimers.Remove(row.Key, out timer);
        }

        timer?.Dispose();
        return timer is not null;
    }

    /// <summary>
    /// Parses and persists a row. While typing (<paramref name="isFlush"/>
    /// false) only the first entry's worth of text is applied and the raw text
    /// is left exactly as typed. On flush, text that grew a second top-level
    /// heading is split off into its own entries — doing that only on flush
    /// keeps the list from rearranging itself under the caret mid-sentence.
    /// </summary>
    /// <remarks>The result is this row's own. An overflow segment is a different
    /// entry, so a refusal on one of those is not a refusal of the save the
    /// caller asked for — reporting it here would blame the wrong row.</remarks>
    /// <param name="expectedUpdatedAt">The version the row's text was read at, when
    /// the save is to be refused should the store hold any other; null saves on
    /// whatever the store holds.</param>
    private async Task<Result> SaveRowAsync(EntryRow row, bool isFlush, DateTimeOffset? expectedUpdatedAt = null)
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

    /// <summary>
    /// Carries a write somebody else made to this row's entry onto the text about
    /// to be saved over it.
    /// <para>
    /// A save sends the whole entry, and the row's text was built on the entry as
    /// this list last read or wrote it — <see cref="_entries"/>. The reload an
    /// outside write asks for is put off while a keystroke's save is pending or the
    /// raw hatch is open, so the save that then runs would put that older text back
    /// and erase the other write: an agent's comment gone, with nothing on screen
    /// to say it had ever landed. Instead, when the store no longer holds what the
    /// row was built on, the reader's edit is merged onto what it does hold (see
    /// <see cref="EntryTextMerge"/>), and the stored entry becomes the row's base.
    /// </para>
    /// <para>
    /// Only asked while an outside write may have happened, since it reads the
    /// store. The row's text is read after that read, so a keystroke typed while
    /// it was in flight is merged rather than overwritten.
    /// </para>
    /// </summary>
    private async Task RebaseOnStoreAsync(EntryRow row)
    {
        if (row.Id is not { } id || !_entries.TryGetValue(id, out var loaded)) return;

        TaskItemDto? stored;
        try
        {
            stored = (await _entryUseCases.ListAsync()).FirstOrDefault(entry => entry.Id == id);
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

        // The change set this save writes under (local ADR 0071 §2): the open typing
        // session's when this save continues one, else the gesture's around it, else
        // one of its own. Opened here rather than in the use cases, so it is still
        // current when the history records the step and keeps it for the next save.
        using var typing = row.Id is { } typedId ? _history.JoinTyping(typedId) : default;
        using var change = ChangeContext.BeginIfNone(
            ChangeActor.Person,
            created ? "adding an entry" : $"editing “{row.PreviewTitle}”");

        Result<SavedTaskDto> saved;
        try
        {
            var order = Math.Max(Rows.IndexOf(row), 0);
            saved = row.Id is { } pinnedId && expectedUpdatedAt is { } version
                ? await _entryUseCases.SaveFromTextAsync(pinnedId, text, order, version)
                : await _entryUseCases.SaveFromTextAsync(row.Id, text, order);
        }
        catch (Exception exception)
        {
            SetSaveState(AppSaveState.Error);

            // Reported rather than rethrown, and only to a caller that asked.
            // A save is a background act everywhere else on this pane — the
            // indicator above is the whole of what a typist is told — but a
            // reader who just asked for one field on twenty rows is owed a count
            // of the ones that did not take (guideline 0004).
            return Result.Failure(Error.Unexpected("entry.save_failed", exception.Message));
        }

        return saved switch
        {
            Ok<SavedTaskDto>(var savedTask) => Applied(savedTask),
            Error error => await RefusedAsync(error),
            Failure { Error: var error } => await RefusedAsync(error),
        };

        async Task<Result> RefusedAsync(Error error)
        {
            // A plan entry is the one refusal here that a person has to be told
            // about. The two below are states somebody is passing through; this
            // is the module saying no to text that is finished and on screen
            // (ADR 0013 ruling 2), and nothing about the row would show it — the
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

        Result Applied(SavedTaskDto savedTask)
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

    /// <summary>
    /// Takes the entry back as the store holds it after a save was refused as
    /// stale (<see cref="TaskEntryErrorCodes.StaleWrite"/>), and says so: on the
    /// row beside the editor, which stays until the next save of the row lands,
    /// and once as a toast for a reader whose eyes are elsewhere.
    /// <para>
    /// Reloaded by merging, not by replacing: the reader's own edit, which was
    /// never written, is carried onto the stored entry the way
    /// <see cref="RebaseOnStoreAsync"/> carries one onto an outside write (see
    /// <see cref="EntryTextMerge"/>), and the stored entry becomes the row's base.
    /// So the next save — the next keystroke's, or the flush when the editor
    /// closes — is made on the version the store holds and is not refused again,
    /// and nothing typed is lost to the reload.
    /// </para>
    /// <para>
    /// The band reads Error rather than Saved until then — the text on screen was
    /// not written, and a band saying otherwise is what this refusal exists to stop.
    /// </para>
    /// </summary>
    private async Task ReloadAfterStaleWriteAsync(EntryRow row)
    {
        SetSaveState(AppSaveState.Error);

        if (row.Id is { } id)
        {
            TaskItemDto? stored = null;
            try
            {
                stored = await _entryUseCases.GetAsync(id);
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

    /// <summary>
    /// Reloads the list when a save spawned the next occurrence of a repeating
    /// entry, so the successor appears rather than waiting for the next reload
    /// somebody else happens to trigger.
    /// <para>
    /// Deferred while an editor is open. A reload replaces every row object, and
    /// doing that under a live caret would take the editor out from under whoever
    /// is typing. The flag survives instead, and blurring the editor flushes
    /// through here on its way out — a debounced save that completed the entry
    /// therefore shows its successor the moment focus leaves, which is also the
    /// first moment the reader could have looked at the list.
    /// </para>
    /// </summary>
    private async Task ShowSpawnedOccurrenceAsync()
    {
        if (!_spawnedOccurrencePending) return;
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
            reordered = await _entryUseCases.ReorderAsync(ids);
        }
        catch
        {
            SetSaveState(AppSaveState.Error);
            return;
        }

        Error? refusal = reordered switch
        {
            Error error => error,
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

        IReadOnlyList<TaskItemDto> stored;
        try
        {
            stored = await _entryUseCases.ListAsync();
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

    /// <summary>
    /// Moves the save-state band, and tells whoever is drawing it.
    /// <para>
    /// The equality guard is not tidiness. <c>Changed</c> re-renders the whole of
    /// TasksPane, and <c>SetSaveState(Saved)</c> runs at the end of every debounce
    /// flush — so without it a person typing would redraw the list on every flush
    /// for a state that had not moved. It is also what
    /// <c>.devbook/design/accessibility.md#screen-reader--announcements</c> requires:
    /// routine Saving/Saved transitions must be throttled, and re-raising a polite
    /// live region for a state that did not change is the flood that rule names.
    /// </para>
    /// <para>
    /// What the guard must not swallow is the dwell. A save is still a save when it
    /// lands on the state the last one left behind, so the settle is rescheduled
    /// before the guard is consulted — see the note on the call.
    /// </para>
    /// </summary>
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

    /// <summary>
    /// Puts "Saved" away again after a moment, so the band the shell shows on every
    /// route is quiet whenever nothing is happening.
    /// <para>
    /// Only <see cref="AppSaveState.Saved"/> settles. <c>Saving</c> ends when the
    /// write does and needs no timer, and <c>Error</c> deliberately has none: a
    /// failure must stay until the next successful save, because there is nowhere
    /// else on the shell a reader could afterwards find out that the write did not
    /// land. <c>.devbook/design/interaction-guidelines.md</c> gives an error a retry
    /// affordance rather than a timeout.
    /// </para>
    /// <para>
    /// Cancellable for <see cref="FlashSaved"/>'s reason, and linked to the same
    /// lifetime token: the state can be disposed inside the wait, and a settle that
    /// came back regardless would re-render a window that is gone.
    /// </para>
    /// </summary>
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

    private static void RefreshRowFromEntry(EntryRow row, TaskItemDto entry, bool rewriteText)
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

    private async Task ReloadRowsAsync()
    {
        // Whatever a save was waiting to show is about to be on screen, whoever
        // asked for the reload and for whatever reason.
        _spawnedOccurrencePending = false;

        // Cleared before the read rather than after it, so a write landing while
        // the list is being read sets it again instead of being forgotten.
        _storeMayBeAhead = false;

        // The plan's tags travel with the reload, so the picker offers planned work
        // the moment the list it sits in refreshes rather than a beat behind it.
        RoadmapTags = await _roadmapTags.TagsInUseAsync();
        PlansOnMyDay = await _roadmapTags.PlansOnMyDayAsync();

        var rows = new List<EntryRow>();
        var previous = Rows.Where(r => r.Id is not null).DistinctBy(r => r.Id).ToDictionary(r => r.Id!.Value);

        foreach (var entry in await _entryUseCases.ListAsync())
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

    /// <summary>
    /// Puts what the last GitHub read found back on the row that replaces
    /// <paramref name="before"/>. A reload is set off by writes the reader never
    /// sees — an agent recording its work through the MCP server, a sync pull — and
    /// without this every one of them turned a merged pull request back into an
    /// unread one until the next sync.
    /// <para>
    /// Only what still applies: the snapshot while the entry names the same issue,
    /// and the states of the pull requests it still records. The read stays in
    /// memory, as <see cref="EntryRow.Snapshot"/> says it must.
    /// </para>
    /// </summary>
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

    /// <summary>
    /// Draws a recorded pull request's merge on a row that has no read of it yet, from
    /// what Repositories keeps — its settled facts after a restart, or another
    /// reader's read in this run (local ADR 0042 §3) — so the list opens with its merged
    /// links coloured before GitHub is asked, and offline too.
    /// <para>
    /// A read already on the row wins: it is this run's own, and no older than what is
    /// kept. A restored merge is never asked about again (<see cref="PullRequestDue"/>),
    /// and counts as acted on only for the entries the finish memory says its finish is
    /// settled for (<see cref="SettleMerge"/>): any other entry recording it is owed the
    /// move, which the next check pass drains.
    /// </para>
    /// <para>
    /// Only the merge. A close is not kept across a restart, and the status — checks,
    /// auto-merge — never is, so a restored link draws no checks mark and offers no merge
    /// until it is read.
    /// </para>
    /// </summary>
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
        // view while show archived is off, whatever the chips hold (local ADR 0029).
        if (!ShowArchivedRepositories)
        {
            rows = rows.Where(row => !RowHiddenWithArchivedRepository(row));
        }

        // The scope is pruned before the rows are filtered by it, never after: turning
        // show archived off, or a repository removed or archived in Settings, can empty
        // it, and rows filtered by the old scope would sit under chips that say every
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

        // And the rail's Without plan, on the same terms again (local ADR 0072 §3).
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
        // typed no longer matches the filter — having an entry disappear
        // mid-sentence is never what someone meant.
        //
        // And so does an unsaved draft the pane is open on, which used to be the
        // same row: creating an entry opened an editor on it, and that is what kept
        // it here. It no longer does (see NewRow), and this one cannot be left to
        // the filter either — it is not in the store, so a filter that dropped it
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
        // the repository, the area, the status or My Day did not, so a reader who
        // narrowed the list to nothing was left reading a panel for an entry the
        // list no longer contained — a detail pane open beside "Nothing here yet."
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

    /// <summary>A repository stops existing when it is removed from settings, and a
    /// scope pointing at one that is gone would filter the list down to nothing with
    /// no chip on screen to say why. It leaves the scope on its own and the others
    /// stay — the reader still has chips pressed for those — which, with one
    /// repository scoped, is the same answer <see cref="SetRepositoryFilter"/>
    /// gives an alias it cannot resolve.
    /// <para>
    /// The Brain (<see cref="BrainScope.Value"/>) is never stale: it names no
    /// repository, so there is nothing settings can take away from it.
    /// </para>
    /// <para>
    /// An archived repository leaves it the same way while show archived is off (local
    /// ADR 0029, §3), since its chip is gone too. Turning the switch off therefore takes
    /// it out of the live scope as well, which is intended.
    /// </para>
    /// <para>
    /// A repository relabelled since (local ADR 0060) stays in the scope under the
    /// alias it now answers to: the old alias still finds it through the alias
    /// moves, but the chips and the row filter compare the row's own alias, and the
    /// scope written back to <c>shell-navigation.json</c> would undo the re-key. A
    /// merge of two scoped repositories leaves the kept one once. Nothing here
    /// listens to the registry: the scope follows at the next filter, by design, as
    /// a removal does, and the shell writes <see cref="FollowedRepositoryAliases"/>
    /// meanwhile.
    /// </para>
    /// </summary>
    private void ForgetStaleRepositoryScope() =>
        ReplaceRepositoryScope(FollowedRepositoryScope(_selectedRepositoryAliases));

    /// <summary>
    /// Tags exist for the same reason areas do — somebody typed one — so the group
    /// is rebuilt from what the scopes — the repository and Brain, My Day and Not
    /// waiting — leave in view, and disappears entirely while nothing in scope
    /// carries a tag. A bar that grew a fourth group
    /// with nothing pressable in it would be charging every reader for a feature only
    /// the taggers use.
    /// <para>
    /// Read off <c>PreviewTags</c>, which is the union of the metadata line, the
    /// title and the body: a <c>#tag</c> written mid-sentence, or an <c>@bob</c>
    /// or <c>+release-q4</c> typed into the title, is a tag the reader can see on
    /// the row, so it is one they can filter by. Values stay lower-cased exactly as
    /// the parser stores them, which for a person tag includes its <c>@</c> and for
    /// a plan tag its <c>+</c>.
    /// </para>
    /// <para>
    /// The label is what the tag <em>reads</em> as, and that is no longer just the
    /// value with a hash bolted on: a person or plan tag already carries its own
    /// sigil, so <c>TagText.Display</c> decides — the same helper the chips on the
    /// rows use, so the filter and the row it filters cannot spell a tag differently.
    /// </para>
    /// <para>
    /// Offered off the entries still in play, though — a tag whose every entry is
    /// finished is not a place anyone is going to file anything, so it is not one of
    /// the places the bar names. It would be a dead end wearing the same shape as a
    /// destination, and a backlog accumulates them: every tag ever typed would stay
    /// on the bar forever, and the ones worth pressing would be the minority.
    /// </para>
    /// <para>
    /// The count follows the same reading. The number on the chip is the
    /// <em>open</em> count — the entries wearing the tag that are not finished —
    /// because that is the question a reader glancing along the bar is asking: how
    /// much is still to do over there. What is finished is counted too, separately,
    /// and carried by the chip's tooltip rather than its face. That split is what
    /// keeps the chip honest twice over: the face answers the question actually
    /// asked, and the tooltip explains why pressing the chip can list more rows
    /// than the number — finished entries are still in the list while no status is
    /// pressed, so they still appear under the tag, they are just not the work.
    /// </para>
    /// </summary>
    /// <summary>
    /// The ids of every row that is open and waiting on nothing, derived over the
    /// whole store.
    /// <para>
    /// <see cref="TaskChain.Resolve"/> is asked rather than re-implemented: it is
    /// the one place that knows an unresolvable id still blocks and that done wins
    /// over what a row once waited for, and a second walk here would be the day
    /// the chip and the row's "Waiting for" line disagree. The rows are handed
    /// over with only what the derivation reads — id, whether they are done, and
    /// what they wait on as <see cref="ResolvedDependsOn"/> reads it — because a
    /// title is not a fact readiness turns on.
    /// </para>
    /// </summary>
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

    /// <summary>
    /// Whether the plan <see cref="ShowPlan"/> holds gathers <paramref name="row"/>, by
    /// the roadmap's rule rather than the chip's: the item's linked task, or any tag that
    /// is the slug with or without its <c>+</c> (<see cref="PlanTagMatch.Carries"/>). A
    /// person tag spelling the slug is not it.
    /// <para>
    /// The one question the list, the held chip's count and <see cref="Reveal"/> all ask
    /// of the shown plan, so the bar cannot count a row the list leaves out, nor Reveal
    /// let go of the plan to show a row the plan already lists.
    /// </para>
    /// </summary>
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
    /// (local ADR 0072 §2). The plan <see cref="ShowPlan"/> holds is counted by what it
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

    /// <summary>
    /// The Plans rail's plans, as chips counted over the whole plan
    /// (<see cref="WholePlanChip"/>): every plan with a live entry the repository scope
    /// leaves in view (<see cref="ScopedRows"/>), whatever slice — My Day, Now across
    /// plans, Waiting, a type or a source — narrows the list. Not off
    /// <see cref="TagFilters"/>, which is built after those slices: with My Day on it held
    /// no plan whose entries were not on today's list, and the rail went empty with
    /// nothing left to press to leave My Day (local ADR 0072 §2). Ordered as the bar's
    /// plan chips are: by name, with the plan <see cref="ShowPlan"/> holds or the pressed
    /// plan first, and the held plan kept while nothing open carries it.
    /// </summary>
    public IReadOnlyList<TagFilterOption> RailPlanChips()
    {
        var tags = ScopedRows
            .Where(row => !IsFinished(row))
            .SelectMany(row => row.PreviewTags)
            .Where(tag => TagText.Kind(tag) is TagKind.Plan)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(tag => tag, StringComparer.Ordinal)
            .ToList();

        if ((_shownPlan ?? SelectedPlan) is { } first)
        {
            var at = tags.FindIndex(tag => string.Equals(tag, first, StringComparison.OrdinalIgnoreCase));

            if (at >= 0)
            {
                var lead = tags[at];
                tags.RemoveAt(at);
                tags.Insert(0, lead);
            }
            else if (_shownPlan is { } held)
            {
                tags.Insert(0, held);
            }
        }

        return [.. tags.Select(tag => WholePlanChip(new TagFilterOption(TagText.Display(tag), tag, 0, 0)))];
    }

    private void RebuildTagFilters(IReadOnlyList<EntryRow> scopedRows)
    {
        // Held only while it is still pressed: a widening that cleared the selection
        // let go of it as surely as a press would.
        if (_shownPlan is not null && !_selectedTags.Contains(_shownPlan)) LetGoOfShownPlan();

        var live = scopedRows.Where(row => !IsFinished(row)).ToList();

        // What the bar is allowed to name. Built from the live rows, then used to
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
        // selection cannot keep a tag that is no longer on a chip — and only that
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

/// <summary>
/// Where the caret is owed, for a control that does not exist until the next
/// render draws it.
/// <para>
/// Two intents rather than one flag, because they are two facts: a hatch that has
/// just been asked for wants the caret in its textarea, and a brand-new entry
/// wants it in its title. A single "focus pending" would leave whichever surface
/// consumed it guessing which of those it was, and the guess would be wrong in
/// exactly the case the surfaces overlap.
/// </para>
/// </summary>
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
/// the parser stores it.
/// <para>
/// The count is two numbers because the chip asks two questions of it.
/// <paramref name="OpenCount"/> is the one on the chip's face: how many entries
/// wearing the tag are still to do. <paramref name="CompletedCount"/> is the
/// finished ones, carried by the tooltip so the reader is not surprised when
/// pressing the chip lists more rows than the number — finished entries are still
/// listed while no status is pressed. Both are occurrence counts rather than a
/// share of the rows, and neither moves when another chip is pressed — see
/// <c>TasksDesktopState.TagFilters</c>. Which kind of tag the chip is for is read
/// off <paramref name="Value"/> with <c>TagText.Kind</c>, the way every other chip
/// reads it, rather than being carried here as a second copy of the sigil.
/// </para></summary>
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
            Interlocked.Increment(ref _edits);
        }
    }

    private Guid? _id;

    /// <summary>
    /// How a list names this row: its stored id once it has one, and its
    /// per-instance key until then.
    /// <para>
    /// Here rather than in the pane because more than one thing now keys off it —
    /// the list's rows, the detail pane's selection, and the picked set — and two
    /// answers to "what is this row called" would be two sets that never
    /// intersect. The stored id first, deliberately: it is the half that survives
    /// a reload, so a persisted row stays picked across one.
    /// </para>
    /// </summary>
    public string TaskId => (Id ?? Key).ToString();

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
    /// (<see cref="ILinkedPullRequestStates.Kept"/>, local ADR 0042 §3); any other state
    /// is read again each launch.</summary>
    public IReadOnlyDictionary<EntryPullRequestLink, LinkedPullRequestState> PullRequestStates { get; set; } =
        new Dictionary<EntryPullRequestLink, LinkedPullRequestState>();

    /// <summary>
    /// Last known status of each recorded pull request, in Work's words — the verdict
    /// Repositories gives it, its checks, its review, whether GitHub is
    /// holding it for auto-merge, and the merge the row may offer. Read in the same
    /// answer as <see cref="PullRequestStates"/>, so the two always agree. Not
    /// persisted by Tasks anywhere: the contract's one cache is what a later read
    /// asks, and it never keeps a status across a restart, because a stale one would
    /// draw checks and offer a merge GitHub may no longer allow.
    /// <para>
    /// Kept beside the state map rather than replacing it, because the state is what
    /// every existing reader asks and the only thing a merge restored from the
    /// settled facts has before it is read.
    /// </para>
    /// </summary>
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
    /// area it inherits from the active filter). Used to tell a genuinely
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

    /// <summary>
    /// The tags the tag editor owns: the metadata line's, then the title's people.
    /// <para>
    /// This is the set <c>EntryTextParser.WithTags</c> takes as "the whole set", so
    /// it is what the picker shows and what a bulk edit starts from. Showing the
    /// metadata line alone was how a person tag vanished: the editor wrote
    /// <c>@bob</c> on to the title, the chips read the metadata line, and the next
    /// change from the picker handed back a set without him — which the writer
    /// took at its word.
    /// </para>
    /// <para>
    /// The people are read off the title itself, not off <see cref="PreviewTags"/>:
    /// a body context <c>#@pc</c> (local ADR 0054 §5) is an <c>@</c> tag in that
    /// union too, and it is prose the editor does not own — handed to the writer, it
    /// would be copied on to the title. A body <c>#tag</c> is left out for the same
    /// reason.
    /// </para>
    /// </summary>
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

    /// <summary>The words a refused token is filed under, matching the kind the
    /// same field reads as when it parses — so "due" appears once in the hint
    /// whether the value was accepted or refused.</summary>
    private static string RefusedKind(string tokenName) => tokenName switch
    {
        "remind" => "reminder",
        "myday" => "my day",
        "at" or "for" => "agenda",
        _ => tokenName
    };

    /// <summary>
    /// Builds the cached reading of <see cref="RawText"/> and publishes it in one
    /// step.
    /// <para>
    /// <c>_renderedFrom</c> is assigned last, deliberately. It is the guard every
    /// other caller reads, so setting it before the fields it stands for would let a
    /// second thread straight through the check above and on to a half-built cache —
    /// a null <c>_parsed</c>, or <c>_blocks</c> still holding the previous text. That
    /// path is live now that the pane stays open across a reload: the debounced save
    /// raises <c>Changed</c> off the renderer's thread while the pane is drawing the
    /// same row.
    /// </para>
    /// <para>
    /// The text is read once into a local for the same reason. Read again per line, a
    /// keystroke landing midway would record a <c>_renderedFrom</c> the blocks beside
    /// it were never built from, and the cache would stay wrong for as long as that
    /// text survived.
    /// </para>
    /// </summary>
    private void Render()
    {
        var text = RawText;

        if (_renderedFrom is not null && string.Equals(_renderedFrom, text, StringComparison.Ordinal)) return;

        var parsed = EntryTextParser.Parse(text);

        // PreviewArea's own answer, read off the local parse rather than through the
        // property — the property calls back into Render, and that re-entrancy is
        // what the old assignment order was really guarding. Reading it here instead
        // removes the cycle, which is what lets _renderedFrom move to the end.
        var area = parsed.Area ?? Area;
        var blocks = MarkdownPreview.Parse(parsed.Body, area, EntryMarkdownMetadataReader.Instance);

        _parsed = parsed;
        _blocks = blocks;
        _bodyBlocks = [.. blocks.TakeWhile(b => b is not MdSubItem)];
        _subItems = [.. blocks.OfType<MdSubItem>()];
        _renderedFrom = text;
    }
}
