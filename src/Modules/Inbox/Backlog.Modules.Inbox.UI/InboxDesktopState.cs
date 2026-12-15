using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.SharedKernel;
using Backlog.UI.Components.Badges;
using Backlog.UI.Components.Feedback;
using Backlog.UI.Components.Selects;

namespace Backlog.Modules.Inbox.UI;

/// <summary>
/// Drives the Inbox pane: the snapshot the module handed over, which slice of it
/// is open, which row is chosen, which kinds are filtered in, which groups are
/// folded and which side-menu row is being renamed. The same shape as
/// <c>TasksDesktopState</c> — one object per window (or per circuit), a
/// <see cref="Changed"/> event the pane re-renders on — and for the same reason:
/// the shell draws the pane in one of two slots depending on which other panes
/// are open, and moving slots re-mounts it. A selection held in the component
/// would drop the moment triage opened the backlog beside it.
/// <para>
/// Everything that reads as a decision goes through <see cref="IInboxItems"/>
/// and comes back as a reload: the module's snapshot is the truth, and this
/// class never edits a DTO in place. What it owns is view state and the
/// derivations a render needs — the rows of a slice, the counts on the side
/// menu, the kind chips — computed here rather than in Razor so they can be
/// asserted without a DOM.
/// </para>
/// <para>
/// <see cref="Routed"/> is the one thing it says to anyone but the pane. Routing
/// creates entries in another context, and the shell — which is allowed to see
/// both — refreshes the Tasks pane on it. The Inbox itself never learns what a
/// backlog row is.
/// </para>
/// </summary>
public sealed class InboxDesktopState : IDisposable
{
    /// <summary>The side menu's fixed row: the unfiled inbox. Every other row's id
    /// is a prefixed guid, so this word can never collide with one.</summary>
    public const string InboxSliceId = "inbox";

    /// <summary>The side menu's second fixed row: every deferred item, whatever
    /// list it is filed in. Not a list — deferral is a lifecycle state, and a
    /// deferred item keeps its list for when it comes back.</summary>
    public const string DeferredSliceId = "deferred";

    private const string ListPrefix = "list:";
    private const string GroupPrefix = "group:";

    /// <summary>The name a list or group is born with. It opens in a rename
    /// field, so the word rarely survives; it is here so a second one can be
    /// numbered rather than refused as a duplicate.</summary>
    private const string NewListName = "New list";
    private const string NewGroupName = "New group";

    private readonly IInboxItems _inbox;
    private readonly GitHubSettingsStore _gitHubSettings;

    /// <summary>Show archived, per device (local ADR 0029, §3); null in a host that
    /// composes none, which offers the active repositories only.</summary>
    private readonly IShowArchivedRepositories? _showArchived;
    private readonly IBacklogTagSource _backlogTags;
    private readonly IBacklogPlanSource _backlogPlans;
    private readonly IToastChannel? _toasts;
    private readonly TimeProvider _clock;

    /// <summary>Where a write outside the pane is announced, or null in a host
    /// that composes none. See <see cref="OnWrittenElsewhere"/>.</summary>
    private readonly IInboxChangeSignal? _writesElsewhere;
    private volatile bool _disposed;

    private readonly HashSet<string> _kindFilter = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Which groups are folded shut. Open is the default, so the set
    /// holds the exceptions — the same rule the old drawers kept.</summary>
    private readonly HashSet<Guid> _collapsedGroups = [];

    /// <summary>The number of the latest reload asked for. A read that comes
    /// back carrying an older number is stale and is dropped — see
    /// <see cref="ReloadAsync"/>. Touched only on the renderer's thread, so a
    /// plain increment is enough.</summary>
    private int _reloadVersion;

    public InboxDesktopState(
        IInboxItems inbox,
        GitHubSettingsStore gitHubSettings,
        IToastChannel? toasts = null,
        TimeProvider? clock = null,
        IBacklogTagSource? backlogTags = null,
        IShowArchivedRepositories? showArchived = null,
        IInboxChangeSignal? writesElsewhere = null,
        IBacklogPlanSource? backlogPlans = null)
    {
        _inbox = inbox;
        _writesElsewhere = writesElsewhere;
        if (_writesElsewhere is not null) _writesElsewhere.Changed += OnWrittenElsewhere;
        _gitHubSettings = gitHubSettings;
        _showArchived = showArchived;
        if (_showArchived is not null) _showArchived.Changed += OnShowArchivedChanged;
        _backlogTags = backlogTags ?? EmptyBacklogTagSource.Instance;
        _backlogPlans = backlogPlans ?? EmptyBacklogPlanSource.Instance;
        _toasts = toasts;
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>Raised whenever anything the pane draws has changed.</summary>
    public event Action? Changed;

    /// <summary>Raised after an item became backlog entries — by "Move to
    /// backlog" or by "Create plan". The shell listens and refreshes the Tasks
    /// pane; nothing in this project does.</summary>
    public event Action<InboxRoutedDto>? Routed;

    /// <summary>Raised once after a batch became backlog entries — by "Move to
    /// backlog" across a selection or "Move list to backlog" — rather than once
    /// per item, so the shell refreshes the Tasks pane once for the lot. Not
    /// raised when nothing was routed.</summary>
    public event Action<InboxBatchRoutedDto>? BatchRouted;

    /// <summary>Raised after an undo deleted the entries a route made, so the
    /// shell refreshes the Tasks pane and they leave it. Not raised for an undone
    /// link, which deleted nothing.</summary>
    public event Action? RouteUndone;

    /// <summary>Raised when the Inbox was written somewhere other than this pane —
    /// the MCP server capturing or archiving for an assistant — on the thread that
    /// wrote it. The shell answers with <see cref="ReloadAsync"/> on its own
    /// dispatcher, which keeps the chosen row and leaves focus alone. Not raised
    /// before the first snapshot: the first load reads the write anyway.</summary>
    public event Action? WrittenElsewhere;

    /// <summary>Raised when the Waiting for card's main act — its button or its
    /// number key — asks for the Waiting for dialog, with the name the model
    /// read. Triage opens the dialog filled with it and no follow-up date, so the
    /// reader confirms or edits before anything is routed.</summary>
    public event Action<string>? WaitingForAsked;

    // --- The snapshot -------------------------------------------------------

    /// <summary>Every item the module knows, archived included. Which of them a
    /// screen shows is decided below.</summary>
    public IReadOnlyList<InboxItemDto> Items { get; private set; } = [];

    public IReadOnlyList<InboxListDto> Lists { get; private set; } = [];

    public IReadOnlyList<InboxGroupDto> Groups { get; private set; } = [];

    /// <summary>The tags the backlog already uses, read through the port with
    /// every snapshot so the picker offers what an entry was tagged with after
    /// the pane opened. Bare words, general tags only — what the port promises.</summary>
    public IReadOnlyList<string> BacklogTags { get; private set; } = [];

    /// <summary>Whether the first snapshot has arrived. Before it the pane has
    /// nothing to say and says nothing, rather than "Nothing captured yet" for
    /// the half-second the store takes.</summary>
    public bool Loaded { get; private set; }

    // --- View state ---------------------------------------------------------

    /// <summary>The list whose rows are on screen, or null for the unfiled
    /// inbox. Null too while <see cref="DeferredSelected"/>, which spans lists.</summary>
    public Guid? SelectedListId { get; private set; }

    /// <summary>Whether the Deferred slice is open.</summary>
    public bool DeferredSelected { get; private set; }

    /// <summary>The selected slice as the side menu names it.</summary>
    public string SelectedSliceId =>
        DeferredSelected ? DeferredSliceId
        : SelectedListId is { } id ? ListNavId(id)
        : InboxSliceId;

    /// <summary>What the open slice is called, for the list's accessible name
    /// and its empty state.</summary>
    public string SliceName =>
        DeferredSelected ? "Deferred"
        : SelectedListId is { } id && FindList(id) is { } list ? list.Name
        : "Inbox";

    public Guid? SelectedItemId { get; private set; }

    /// <summary>The chosen item, looked up in every item rather than the visible
    /// rows on purpose: an item that was just archived or routed has left the
    /// rows, and the detail still owes the reader the line that says so.</summary>
    public InboxItemDto? SelectedItem =>
        SelectedItemId is { } id ? Items.FirstOrDefault(item => item.Id == id) : null;

    /// <summary>The kind slugs filtered in. Empty means every kind.</summary>
    public IReadOnlySet<string> KindFilter => _kindFilter;

    /// <summary>The side-menu row whose name is a field right now, in the menu's
    /// own id vocabulary, or null.</summary>
    public string? EditingId { get; private set; }

    /// <summary>"Create plan" is in flight. The button shows a spinner and the
    /// other acts wait, because a second click would draft a second plan.</summary>
    public bool PlanRunning { get; private set; }

    /// <summary>"Move to backlog" is in flight.</summary>
    public bool RouteRunning { get; private set; }

    public (bool Available, string? Reason) PlanDrafterAvailability => _inbox.PlanDrafterAvailability;

    // --- Derived ------------------------------------------------------------

    /// <summary>The rows of the open slice before the kind filter.
    /// <para>
    /// A list or the inbox: everything filed there that is neither archived nor
    /// deferred, newest capture first. Routed items stay — the reader sees where
    /// a thing went from the row it was on — and archived ones go, because
    /// archived is the terminal state and a slice full of what was dismissed
    /// would not be a queue. Deferred ones go to their own slice for the same
    /// reason: put aside is the opposite of waiting.
    /// </para>
    /// <para>
    /// The Deferred slice: every deferred item in every list, the soonest review
    /// date first and the undated ones last — the order they will come back in.
    /// </para></summary>
    public IReadOnlyList<InboxItemDto> SliceItems =>
        DeferredSelected
            ? [.. Items
                .Where(item => item.Status == InboxStatus.Deferred)
                .OrderBy(item => item.DeferredUntil is null)
                .ThenBy(item => item.DeferredUntil)
                .ThenByDescending(item => item.CapturedAt)]
            : [.. Items
                .Where(item => item.Status is not (InboxStatus.Archived or InboxStatus.Deferred))
                .Where(item => item.ListId == SelectedListId)
                .OrderByDescending(item => item.CapturedAt)];

    /// <summary>The rows on screen: the slice, then the kind filter.</summary>
    public IReadOnlyList<InboxItemDto> VisibleItems =>
        _kindFilter.Count == 0
            ? SliceItems
            : [.. SliceItems.Where(item => _kindFilter.Contains(item.KindSlug))];

    /// <summary>One chip per kind present in the slice, in the library's kind
    /// order with any kind this build does not know after them, each with how
    /// many rows it would keep. Counted before the filter, so pressing a chip
    /// does not change the number on the one beside it.</summary>
    public IReadOnlyList<InboxKindCount> KindCounts
    {
        get
        {
            var counts = SliceItems
                .GroupBy(item => item.KindSlug, StringComparer.OrdinalIgnoreCase)
                .Select(group => new InboxKindCount(group.Key, CaptureKinds.Label(group.Key), group.Count()))
                .ToList();

            return
            [
                .. counts
                    .OrderBy(count => KindOrder(count.Slug))
                    .ThenBy(count => count.Slug, StringComparer.OrdinalIgnoreCase)
            ];
        }
    }

    /// <summary>Whether the filter has emptied a slice that has rows.</summary>
    public bool FilteredOut => _kindFilter.Count > 0 && VisibleItems.Count == 0 && SliceItems.Count > 0;

    /// <summary>How many unfiled items are still waiting on a decision.</summary>
    public int InboxCount => Items.Count(item => IsWaiting(item) && item.ListId is null);

    /// <summary>How many items in a list are still waiting on a decision.
    /// Waiting rather than non-archived: the number on a To Do list is what is
    /// left to do, and a routed item is done as far as the inbox is concerned.
    /// A deferred one is counted on the Deferred row instead, never twice.</summary>
    public int ListCount(Guid listId) => Items.Count(item => IsWaiting(item) && item.ListId == listId);

    /// <summary>How many items are deferred, dated or not.</summary>
    public int DeferredCount => Items.Count(item => item.Status == InboxStatus.Deferred);

    public int GroupCount(Guid groupId) =>
        Lists.Where(list => list.GroupId == groupId).Sum(list => ListCount(list.Id));

    /// <summary>How long an item may wait unprocessed before the queue health
    /// bar calls it out (features.md#queue-health-bar).</summary>
    public const int StaleAfterDays = 14;

    /// <summary>The first part of the queue health bar: items captured fewer
    /// than this many days ago are fresh.</summary>
    public const int FreshUnderDays = 3;

    /// <summary>
    /// The queue health bar's numbers, over every unprocessed item in every
    /// list: how many, how long the oldest has waited, and how they split by
    /// age — under <see cref="FreshUnderDays"/>, from there up to
    /// <see cref="StaleAfterDays"/>, and longer than that. Deferred items are
    /// left out — put aside is not waiting — and age runs from the capture, the
    /// same instant each row's own age is read from.
    /// </summary>
    public InboxQueueHealth QueueHealth
    {
        get
        {
            var waiting = Items.Where(item => item.Status == InboxStatus.Unprocessed).ToList();
            if (waiting.Count == 0) return InboxQueueHealth.Clear;

            var now = _clock.GetUtcNow();
            var oldest = waiting.Min(item => item.CapturedAt);
            var stale = waiting.Count(item => now - item.CapturedAt > TimeSpan.FromDays(StaleAfterDays));
            var fresh = waiting.Count(item => now - item.CapturedAt < TimeSpan.FromDays(FreshUnderDays));

            return new InboxQueueHealth(waiting.Count, oldest, stale)
            {
                Fresh = fresh,
                Aging = waiting.Count - fresh - stale,
            };
        }
    }

    /// <summary>The notes waiting in the Brain's inbox area as of the last reload, or
    /// null while no Brain is set or readable — then the queue health bar says
    /// nothing about the Brain (features.md#queue-health-bar).</summary>
    public InboxBrainUnfiledDto? BrainUnfiled { get; private set; }

    /// <summary>The Brain's count, or none when the Brain could not be read: a Brain
    /// that fails to answer hides its line rather than failing the Inbox's reload.</summary>
    private async Task<InboxBrainUnfiledDto?> BrainUnfiledOrNoneAsync()
    {
        try
        {
            return await _inbox.BrainUnfiledNotesAsync();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            return null;
        }
    }

    /// <summary>How many notes the Brain's inbox area holds; zero without a Brain.</summary>
    public int BrainUnfiledCount => BrainUnfiled?.Count ?? 0;

    /// <summary>The queue health bar's Brain line: "3 notes to file in the Brain",
    /// or null when there is no Brain or nothing in its inbox area to file.</summary>
    public string? BrainUnfiledLine => BrainUnfiledCount > 0
        ? $"{Counted(BrainUnfiledCount, "note", "notes")} to file in the Brain"
        : null;

    /// <summary>The header's short form of the queue's health: "3 waiting ·
    /// oldest 12 days", or "Nothing waiting".</summary>
    public string WaitingSummary
    {
        get
        {
            var health = QueueHealth;
            return health.OldestCapturedAt is { } oldest
                ? $"{health.Unprocessed} waiting · oldest {Waited(oldest)}"
                : "Nothing waiting";
        }
    }

    /// <summary>How long something captured at <paramref name="at"/> has
    /// waited, in words: "under an hour", "5 hours", "12 days".</summary>
    public string Waited(DateTimeOffset at) => Waited(_clock.GetUtcNow() - at);

    /// <summary>The span in words, pure so a test can pin the wording.</summary>
    internal static string Waited(TimeSpan span) => span switch
    {
        _ when span < TimeSpan.FromHours(1) => "under an hour",
        _ when span < TimeSpan.FromDays(1) => Counted((int)span.TotalHours, "hour", "hours"),
        _ => Counted((int)span.TotalDays, "day", "days"),
    };

    /// <summary>
    /// The rows on screen in the groups the list draws them under: one per
    /// local calendar day they were captured on — Today, Yesterday, then the
    /// date ("Thu 10 Sep", with the year when it is not this one). Days follow
    /// the rows' own order and a day with no rows has no group. The Deferred
    /// slice is one group: its rows run in the order they come back, and
    /// splitting them by capture would scramble that.
    /// </summary>
    public IReadOnlyList<InboxAgeGroup> VisibleGroups
    {
        get
        {
            var rows = VisibleItems;
            if (rows.Count == 0) return [];
            if (DeferredSelected) return [new InboxAgeGroup(AllGroupKey, "Deferred", rows)];

            // The day in the reader's own zone, at the offset in force then, so a
            // capture just after local midnight is that day's, not the UTC one's.
            var zone = _clock.LocalTimeZone;
            var today = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

            var groups = new List<InboxAgeGroup>();
            var byDay = new Dictionary<DateOnly, List<InboxItemDto>>();
            foreach (var item in rows)
            {
                var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(item.CapturedAt, zone).DateTime);
                if (!byDay.TryGetValue(day, out var list))
                {
                    list = [];
                    byDay.Add(day, list);
                    groups.Add(new InboxAgeGroup(DayGroupKey(day, today), DayLabel(day, today), list));
                }
                list.Add(item);
            }
            return groups;
        }
    }

    /// <summary>The group's key, which the list's test ids carry: "today",
    /// "yesterday", else the ISO date.</summary>
    internal static string DayGroupKey(DateOnly day, DateOnly today) =>
        day == today ? TodayGroupKey
        : day == today.AddDays(-1) ? YesterdayGroupKey
        : day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The heading for a day: "Today", "Yesterday", else "Thu 10 Sep",
    /// with the year added when it is not the current one.</summary>
    internal static string DayLabel(DateOnly day, DateOnly today) =>
        day == today ? "Today"
        : day == today.AddDays(-1) ? "Yesterday"
        : day.ToString(day.Year == today.Year ? "ddd d MMM" : "ddd d MMM yyyy", CultureInfo.InvariantCulture);

    internal const string TodayGroupKey = "today";
    internal const string YesterdayGroupKey = "yesterday";
    internal const string AllGroupKey = "all";

    /// <summary>Whether the group's lists are showing.</summary>
    public bool IsGroupExpanded(Guid groupId) => !_collapsedGroups.Contains(groupId);

    /// <summary>The repositories an item can be routed to, as the settings
    /// screen has them: the <c>owner/name</c> id is the value the module stores
    /// and the alias is what a reader recognises. Read on every access rather
    /// than cached, so a repository added in Settings is offered at once. An
    /// archived repository is offered only while show archived is on, and then
    /// says so (local ADR 0029, §3).</summary>
    public IReadOnlyList<SelectorOption> RepositoryOptions =>
        [.. OfferedRepositories().Select(repository =>
            new SelectorOption(repository.FullName, ArchivedRepositoryLabel.Of(repository.Alias, repository.Archived)))];

    /// <summary>The header's show archived switch moved: every picker on screen offers a
    /// different set now, so the pane draws again.</summary>
    private void OnShowArchivedChanged() => Changed?.Invoke();

    /// <summary>Lets go of the show-archived port, which outlives this state.</summary>
    public void Dispose()
    {
        _disposed = true;
        if (_showArchived is not null) _showArchived.Changed -= OnShowArchivedChanged;
        if (_writesElsewhere is not null) _writesElsewhere.Changed -= OnWrittenElsewhere;
    }

    /// <summary>Only passed on, never answered here: the signal arrives on a
    /// request thread, and a reload replaces the snapshot the renderer reads, so it
    /// belongs on the shell's dispatcher — as with the Tasks pane's <c>WrittenElsewhere</c>.</summary>
    private void OnWrittenElsewhere()
    {
        if (_disposed || !Loaded) return;

        WrittenElsewhere?.Invoke();
    }

    /// <summary>The configured repositories a picker offers: the active ones, and the
    /// archived ones too while show archived is on. An archived repository stays
    /// configured either way, so <see cref="RepositoryAlias"/> still names it.</summary>
    private IEnumerable<GitHubRepositoryRef> OfferedRepositories() =>
        _showArchived?.Shown == true
            ? _gitHubSettings.Current.Repositories
            : _gitHubSettings.Current.ActiveRepositories;

    /// <summary>Every tag in use across the inbox and the backlog, bare, so the
    /// picker offers what has been typed before on either side. Items of every
    /// status contribute: a tag on an archived item is still a word the reader
    /// uses. The inbox's own come first in the union, so where the two sides
    /// spell a word differently the spelling the inbox already carries is the
    /// one offered.</summary>
    public IReadOnlyList<SelectorOption> TagOptions =>
        [.. Items
            .SelectMany(item => item.Tags)
            .Select(tag => tag.Name)
            .Concat(BacklogTags)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .Select(name => new SelectorOption(name, name))];

    /// <summary>The alias a repository id is known by in Settings, or the id
    /// itself when Settings no longer lists it.</summary>
    public string RepositoryAlias(string repoId) =>
        _gitHubSettings.Current.Repositories
            .FirstOrDefault(repository => string.Equals(repository.FullName, repoId, StringComparison.OrdinalIgnoreCase))
            ?.Alias ?? repoId;

    /// <summary>The identity hue (1–5) a repository's mark may wear, or null when
    /// Settings shows no repository colours or does not list the alias — the
    /// two look the same on screen (color-scheme.md#the-identity-edge).</summary>
    public int? RepositoryColourFor(string alias) => _gitHubSettings.Current.VisibleColourFor(alias);

    /// <summary>The list an item is filed in, or null for the unfiled inbox.</summary>
    public InboxListDto? FindList(Guid listId) => Lists.FirstOrDefault(list => list.Id == listId);

    /// <summary>Where an item is, as a card names it beside another: its list's
    /// name, or "Inbox" when it is filed in none — or in a list that is gone.</summary>
    private string PlaceOf(InboxItemDto item) =>
        item.ListId is { } listId && FindList(listId) is { } list ? list.Name : "Inbox";

    /// <summary>"Reading · Video · 4d": where an item is, its kind and its age,
    /// the label one side of a duplicate pair wears.</summary>
    public string SideLabel(InboxItemDto item) =>
        $"{PlaceOf(item)} · {InboxLabels.Kind(item.KindSlug)} · {Age(item.CapturedAt)}";

    public InboxGroupDto? FindGroup(Guid groupId) => Groups.FirstOrDefault(group => group.Id == groupId);

    /// <summary>How long ago, in the short form a row has room for.</summary>
    public string Age(DateTimeOffset at) => Age(at, _clock.GetUtcNow());

    // --- Loading ------------------------------------------------------------

    /// <summary>Seeds the starter lists and groups if the organiser is empty,
    /// brings back whatever deferred item is due, then loads. Called by the shell
    /// when the pane first shows; idempotent.</summary>
    public async Task InitializeAsync()
    {
        await FollowRepositoryRenamesAsync();
        await _inbox.EnsureDefaultOrganizerAsync();
        await ResurfaceDueItemsAsync();
        await ReloadAsync();
        await RefreshBrainDestinationsAsync();
    }

    /// <summary>Called by the shell each time the pane is shown again after
    /// being closed: the resurface sweep, then a reload. The sweep runs on open
    /// rather than on a timer because opening the pane is the moment a single
    /// reader could notice the difference.</summary>
    public async Task OpenedAsync()
    {
        // The list on screen is the one from when the pane was last open, and is
        // left there while the sweep and the reload are out rather than blanked
        // (interaction-guidelines.md#scoped-loading, Refresh); Reopening is what
        // marks it busy meanwhile. A second opening while the first is out is the
        // same refresh, and the flag stays up until the last of them is back.
        _reopenings++;
        Changed?.Invoke();

        try
        {
            await ResurfaceDueItemsAsync();
            await ReloadAsync();
            await RefreshBrainDestinationsAsync();
        }
        finally
        {
            _reopenings--;
            Changed?.Invoke();
        }
    }

    private int _reopenings;

    /// <summary>Whether the pane is reading the inbox again after being shown
    /// again: the rows on screen are last time's until it lands.</summary>
    public bool Reopening => _reopenings > 0;

    /// <summary>Returns every deferred item whose review date has been reached
    /// to the queue, and says so on a toast when any did — an item appearing in
    /// the inbox with an old capture date would otherwise read as a glitch.</summary>
    private async Task ResurfaceDueItemsAsync()
    {
        var resurfaced = await _inbox.ResurfaceDueAsync();
        if (Report(resurfaced, out var count) || count == 0) return;

        _toasts?.Publish(ToastMessage.Info(
            $"{Counted(count, "deferred item is", "deferred items are")} back in the inbox.",
            ResurfacedTestId));
    }

    /// <summary>
    /// Re-points every item still filed against a coordinate the registry
    /// remembers renaming away — the Inbox's half of what the Tasks reconcile
    /// pass does for entries on every start.
    /// <para>
    /// Here because a rename applied on another install reaches this one as a
    /// record in the shared registry, not as a call into this module, and inbox
    /// items do not travel by the sync service at all: nothing but this pass
    /// would ever move them. Idempotent, like the rename it repeats — once no
    /// item names the old id, every run is a pure read — and a store that will
    /// not answer must not be the reason the inbox will not open, so a refusal
    /// is left for the next start rather than surfaced.
    /// </para>
    /// </summary>
    private async Task FollowRepositoryRenamesAsync()
    {
        foreach (var rename in _gitHubSettings.Current.Renames)
        {
            try
            {
                _ = await _inbox.RenameRepositoryAsync(rename.OldId, rename.NewId);
            }
            catch (Exception)
            {
                // Left for the next start, as the Tasks pass leaves its own.
            }
        }
    }

    /// <summary>Re-reads the snapshot and keeps whatever view state still makes
    /// sense against it: a selected item that has gone is deselected, a selected
    /// list that was deleted falls back to the inbox.
    /// <para>
    /// Reloads are not serialised — the pane, the shell after a sync, and
    /// every act on an item all ask, and nothing queues them — so the read is
    /// numbered on the way out and its answer is dropped on the way back if a
    /// later read has been asked for since. Without that, a slow read started
    /// first and finished last would put its older snapshot over the newer one
    /// already on screen, and a capture that had just arrived would vanish
    /// until the next reload.
    /// </para></summary>
    public async Task ReloadAsync()
    {
        var version = ++_reloadVersion;

        // The Brain's inbox area travels with the snapshot too: a note routed To
        // Brain, or filed away in the Brain, moves the count on the next reload.
        // Started first, as it is a folder walk the other reads need not wait on.
        var brainCount = BrainUnfiledOrNoneAsync();
        var snapshot = await _inbox.GetSnapshotAsync();
        // The backlog's tags travel with the snapshot, and are dropped with it
        // when a later reload has overtaken this one.
        var backlogTags = await _backlogTags.TagsInUseAsync();
        var brainUnfiled = await brainCount;

        if (version != _reloadVersion) return;

        Items = snapshot.Items;
        Lists = snapshot.Lists;
        Groups = snapshot.Groups;
        BacklogTags = backlogTags;
        BrainUnfiled = brainUnfiled;
        Loaded = true;

        // A capture that arrived in the slice being triaged is counted after
        // the rows triage began with (requirements.md, "Triage counts the session").
        if (TriageMode) TakeInTriageArrivals();

        // Whatever the item now carries — a tag just accepted, a suggestion just
        // turned down, a rule the backlog's tags now meet — the suggestions are
        // asked for again on the next render rather than trusted from before.
        // So are the relations: any change may be the one that made or broke one.
        _suggestionsFor = null;
        _relationsFor = null;

        if (SelectedListId is { } listId && FindList(listId) is null)
        {
            SelectedListId = null;
            ForgetSelection();
        }

        if (SelectedItemId is { } itemId && Items.All(item => item.Id != itemId))
        {
            SelectedItemId = null;
        }

        if (EditingId is { } editing && !RowExists(editing))
        {
            EditingId = null;
        }

        PruneSelection();

        Changed?.Invoke();
    }

    // --- Slices, rows and chips -----------------------------------------------

    /// <summary>Opens a side-menu row by its id. The kind filter is cleared on
    /// the way: a filter is a question about the slice it was asked in, and a
    /// list that happens to hold no video would otherwise open empty with no
    /// chip on screen to say why.</summary>
    public void SelectSlice(string navId)
    {
        Guid? listId = null;

        if (string.Equals(navId, DeferredSliceId, StringComparison.Ordinal))
        {
            if (DeferredSelected) return;

            SelectedListId = null;
            DeferredSelected = true;
            SelectedItemId = null;
            ForgetTriagePassForNewRows();
            _kindFilter.Clear();
            ForgetSelection();
            Changed?.Invoke();
            return;
        }

        if (TryParseListId(navId, out var parsed))
        {
            listId = parsed;
        }
        else if (!string.Equals(navId, InboxSliceId, StringComparison.Ordinal))
        {
            return;
        }

        if (listId == SelectedListId && !DeferredSelected) return;

        SelectedListId = listId;
        DeferredSelected = false;
        SelectedItemId = null;
        ForgetTriagePassForNewRows();
        _kindFilter.Clear();
        ForgetSelection();
        Changed?.Invoke();
    }

    public void SelectItem(Guid? id)
    {
        if (id == SelectedItemId) return;

        SelectedItemId = id;
        RememberPosition();
        Changed?.Invoke();
    }

    /// <summary>Opens one item by its id, from wherever it is filed — the Deferred slice, its
    /// list, or the inbox — so the detail shows it with the rows it sits among: how a jump
    /// such as an event's Talk note opens it. An archived item opens over the slice it was
    /// filed in. The queue comes back from the Sources tab and out of triage, and a kind
    /// filter goes, so the item opened is one on screen among its rows. Answers false and
    /// changes nothing for an id the module does not hold.</summary>
    public bool OpenItem(Guid id)
    {
        if (Items.FirstOrDefault(item => item.Id == id) is not { } item) return false;

        ShowSources(false);
        SetTriageMode(false);
        ClearKindFilter();
        SelectSlice(
            item.Status == InboxStatus.Deferred ? DeferredSliceId
            : item.ListId is { } listId && FindList(listId) is not null ? ListNavId(listId)
            : InboxSliceId);
        SelectItem(id);
        return true;
    }

    /// <summary>Presses or releases a kind chip. Several may be pressed at once;
    /// the rows are the union.</summary>
    public void ToggleKind(string slug)
    {
        if (!_kindFilter.Add(slug)) _kindFilter.Remove(slug);
        ForgetTriagePassForNewRows();
        PruneSelection();
        Changed?.Invoke();
    }

    public void ClearKindFilter()
    {
        if (_kindFilter.Count == 0) return;

        _kindFilter.Clear();
        ForgetTriagePassForNewRows();
        PruneSelection();
        Changed?.Invoke();
    }

    public void ToggleGroup(Guid groupId)
    {
        if (!_collapsedGroups.Add(groupId)) _collapsedGroups.Remove(groupId);
        Changed?.Invoke();
    }

    // --- Capture and the item's own acts ------------------------------------

    /// <summary>Captures what was typed into the pane's capture field: a title
    /// and, optionally, notes that become the item's body. Returns whether it
    /// was kept; a refusal is a toast under <c>inbox-add-error</c>, because the
    /// field is a line in the header and there is nowhere in it for a one-off
    /// failure to sit. The new item is selected so the detail opens on it.</summary>
    public async Task<bool> CaptureAsync(InboxCapture capture)
    {
        ArgumentNullException.ThrowIfNull(capture);

        if (string.IsNullOrWhiteSpace(capture.Title)) return false;

        var captured = await _inbox.CaptureAsync(capture.Title.Trim(), capture.Notes);
        if (Report(captured, out var capturedItem, AddErrorTestId)) return false;

        // A capture lands in the unfiled inbox. Opening it there rather than in
        // whatever list was showing, so the row the reader just made is on
        // screen — a capture that vanished into another slice would read as lost.
        if (SelectedListId is not null || DeferredSelected) ForgetSelection();
        SelectedListId = null;
        DeferredSelected = false;
        _kindFilter.Clear();
        SelectedItemId = capturedItem.Id;
        await ReloadAsync();
        return true;
    }

    public async Task SetTagsAsync(IReadOnlyList<string> tags)
    {
        if (SelectedItem is not { } item) return;

        if (Report(await _inbox.SetTagsAsync(item.Id, tags))) return;

        await ReloadAsync();
    }

    public async Task AssignRepositoriesAsync(IReadOnlyList<string> repoIds)
    {
        if (SelectedItem is not { } item) return;

        if (Report(await _inbox.AssignRepositoriesAsync(item.Id, repoIds))) return;

        await ReloadAsync();
    }

    /// <summary>Files the selected item in a list, or back in the inbox with
    /// null. The item stays selected: it moved, the reader did not — except in
    /// triage mode, where every decision moves on to the next item.</summary>
    public Task MoveToListAsync(Guid? listId) =>
        DecideAsync(
            item => _inbox.MoveToListAsync(item.Id, listId),
            item => item.ListId == listId ? null : new InboxMoveUndoStep("Move to list", item.Id, item.ListId));

    public Task ArchiveAsync() =>
        DecideAsync(
            item => _inbox.ArchiveAsync(item.Id),
            item => new InboxRestoreUndoStep(InboxDecisionKind.Archive, "Archive", item.Id, DeferralOf(item)));

    /// <summary>Changes the selected note's title and body, the edit that reaches
    /// the phone on the next sync (<c>.devbook/domain/inbox/features.md#notes-on-the-desktop</c>).
    /// Answers whether it was saved; a refusal is reported as every other act's
    /// is, and leaves the editor open with what was typed.</summary>
    public async Task<bool> EditNoteAsync(string title, string? bodyMd)
    {
        if (SelectedItem is not { } item) return false;

        if (Report(await _inbox.EditNoteAsync(item.Id, title, bodyMd))) return false;

        await ReloadAsync();
        return true;
    }

    /// <summary>Deletes the selected item for good. The detail confirms first;
    /// the reload then finds the item gone and clears the selection.</summary>
    public async Task DeleteAsync()
    {
        if (SelectedItem is not { } item) return;

        if (Report(await _inbox.DeleteAsync(item.Id))) return;

        await ReloadAsync();
    }

    // --- Suggestions ----------------------------------------------------------
    //
    // Classification's proposals for the item on screen. Asked of the module
    // rather than worked out here — which tags the backlog uses, which rules the
    // reader wrote and which suggestions they turned down are all the module's —
    // and applied only through the act each one names, when the reader takes it.

    /// <summary>The item the suggestions on screen were asked for, as the DTO
    /// instance it was then; a reload hands over new instances and clears this,
    /// so the next render asks again.</summary>
    private InboxItemDto? _suggestionsFor;

    /// <summary>What Classification proposes for the selected item, in the order
    /// the chips are drawn. Empty for no item, a decided item, or before the
    /// first answer.</summary>
    public IReadOnlyList<InboxSuggestionDto> Suggestions { get; private set; } = [];

    /// <summary>The suggestions a key takes, in order: the ones that can be taken
    /// at all, as many as the digits left after triage's AI cards, so the digit
    /// on each chip is its position here plus the number of cards.</summary>
    public IReadOnlyList<InboxSuggestionDto> ShortcutSuggestions =>
        [.. Suggestions.Where(suggestion => suggestion.Available).Take(9 - TriageCards.Count)];

    /// <summary>The digit that takes <paramref name="suggestion"/>, or null for
    /// one no key takes. Numbered after the AI cards triage shows, from 1 when
    /// there are none (requirements.md, "AI cards come first and the
    /// suggestions are numbered after them").</summary>
    public string? ShortcutFor(InboxSuggestionDto suggestion)
    {
        var index = ShortcutSuggestions.ToList().IndexOf(suggestion);
        return index < 0 ? null : (index + 1 + TriageCards.Count).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Asks for the selected item's suggestions when the ones on screen
    /// were asked for another item, or before the last reload. Called on every
    /// render of the detail, and a no-op when nothing changed. A failure leaves
    /// no chips rather than a toast: a suggestion is an offer, and an offer that
    /// could not be made is not an error the reader has to deal with.</summary>
    public async Task LoadSuggestionsAsync()
    {
        var item = SelectedItem;
        if (ReferenceEquals(item, _suggestionsFor)) return;

        _suggestionsFor = item;

        if (item is null || item.Status is not (InboxStatus.Unprocessed or InboxStatus.Deferred))
        {
            if (Suggestions.Count == 0) return;

            Suggestions = [];
            Changed?.Invoke();
            return;
        }

        var answer = await _inbox.SuggestAsync(item.Id);

        // Another item was chosen, or a reload landed, while this was asked.
        if (!ReferenceEquals(item, _suggestionsFor)) return;

        Suggestions = answer switch
        {
            Ok<IReadOnlyList<InboxSuggestionDto>>(var suggestions) => suggestions,
            Error => [],
            Failure => [],
        };
        Changed?.Invoke();
    }

    /// <summary>
    /// Takes a suggestion through the act it names: a tag is added to the item's
    /// tags, a repository to its repositories, and a destination decides the item
    /// — the backlog routes it, archive archives it. A suggestion that cannot be
    /// taken is left alone; the chip says why.
    /// </summary>
    public async Task AcceptSuggestionAsync(InboxSuggestionDto suggestion)
    {
        ArgumentNullException.ThrowIfNull(suggestion);

        if (SelectedItem is not { } item || !suggestion.Available || RoutingInFlight) return;

        switch (suggestion.Kind)
        {
            case InboxSuggestionKind.Tag:
                await SetTagsAsync([.. item.Tags.Select(tag => tag.Name), suggestion.Value]);
                break;

            case InboxSuggestionKind.Repository:
                await AssignRepositoriesAsync([.. item.RepoIds, suggestion.Value]);
                break;

            case InboxSuggestionKind.Destination when suggestion.Value == InboxEnumMap.ToWire(RoutingDomain.Tasks):
                // In triage the boxes ticked under "Move to backlog in" go with it.
                await (TriageMode ? RouteFromTriageAsync() : RouteToBacklogAsync());
                break;

            case InboxSuggestionKind.Destination when suggestion.Value == InboxEnumMap.ToWire(RoutingDomain.Archive):
                await ArchiveAsync();
                break;

            case InboxSuggestionKind.Destination when suggestion.Value == InboxEnumMap.ToWire(RoutingDomain.Devbook):
                await RouteToBrainAsync();
                break;
        }
    }

    /// <summary>Takes the suggestion whose chip shows <paramref name="key"/> — a
    /// digit from 1 to 9 — and answers whether one did. Any other key, or a
    /// digit with no chip, is left to whatever else wants it.</summary>
    public async Task<bool> AcceptShortcutAsync(string? key)
    {
        if (key is not { Length: 1 } || key[0] is < '1' or > '9') return false;

        var index = key[0] - '1';
        var cards = TriageCards.Count;
        if (index < cards)
        {
            await TakeTriageCardAsync(index);
            return true;
        }

        var shortcuts = ShortcutSuggestions;
        if (index - cards >= shortcuts.Count) return false;

        await AcceptSuggestionAsync(shortcuts[index - cards]);
        return true;
    }

    /// <summary>Turns a suggestion down for the selected item. The module records
    /// it, so it is not offered for this item again — after a reload, a restart
    /// or another reason to propose it.</summary>
    public async Task DismissSuggestionAsync(InboxSuggestionDto suggestion)
    {
        ArgumentNullException.ThrowIfNull(suggestion);

        if (SelectedItem is not { } item) return;

        if (Report(await _inbox.DismissSuggestionAsync(item.Id, suggestion.Key))) return;

        // Gone from the row at once rather than after the reload's round trip,
        // so a second press of the same digit cannot reach a chip already refused.
        Suggestions = [.. Suggestions.Where(other => other.Key != suggestion.Key)];
        await ReloadAsync();
    }

    // --- The rows' "suggested" marker ------------------------------------------

    /// <summary>Per row on screen: the reload it was asked after, and whether
    /// Classification had anything to propose for it. Any reload makes every
    /// answer stale — a tag just added, a suggestion just turned down, a rule
    /// the backlog's tags now meet — for the reason <see cref="_suggestionsFor"/>
    /// is cleared by one; the old answer stays on screen until the new one is
    /// in, so the marker does not flicker.</summary>
    private readonly Dictionary<Guid, (int Reload, bool Has)> _rowSuggestions = [];

    private bool _rowSuggestionsLoading;

    /// <summary>Whether the row carries the "suggested" marker: the item is
    /// still open and has a rule-based suggestion the reader has not turned
    /// down.</summary>
    public bool HasSuggestions(Guid itemId) =>
        _rowSuggestions.TryGetValue(itemId, out var entry) && entry.Has;

    /// <summary>Asks, in one batch, for the suggestions of every open row on
    /// screen whose answer is missing or older than the last reload, and raises
    /// <see cref="Changed"/> once if any marker moved. Called whenever the list's
    /// parameters are set, and a no-op when nothing is stale. One pass at a
    /// time: a reload that lands mid-pass is caught by the pass going round
    /// again. Only a suggestion that can be taken counts — the marker promises
    /// something the detail lets the reader do. A failure, or a throw from the
    /// store, counts as nothing to suggest, as it does for the detail's chips:
    /// a marker is an offer, never an error.</summary>
    public async Task LoadRowSuggestionsAsync()
    {
        if (_rowSuggestionsLoading) return;

        _rowSuggestionsLoading = true;
        var moved = false;

        try
        {
            while (VisibleItems.Where(IsRowSuggestionStale).Select(item => item.Id).ToList() is { Count: > 0 } stale)
            {
                var version = _reloadVersion;
                IReadOnlyDictionary<Guid, IReadOnlyList<InboxSuggestionDto>> answers;
                try
                {
                    var answer = await _inbox.SuggestManyAsync(stale);
                    answers = answer is Ok<IReadOnlyDictionary<Guid, IReadOnlyList<InboxSuggestionDto>>>(var suggested)
                        ? suggested
                        : new Dictionary<Guid, IReadOnlyList<InboxSuggestionDto>>();
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    answers = new Dictionary<Guid, IReadOnlyList<InboxSuggestionDto>>();
                }

                foreach (var id in stale)
                {
                    var has = answers.TryGetValue(id, out var offered) && offered.Any(suggestion => suggestion.Available);
                    moved |= !_rowSuggestions.TryGetValue(id, out var before) || before.Has != has;
                    _rowSuggestions[id] = (version, has);
                }
            }

            // Rows that have left the snapshot — archived away, deleted — are
            // forgotten rather than carried for the session.
            foreach (var gone in _rowSuggestions.Keys.Where(id => Items.All(item => item.Id != id)).ToList())
            {
                _rowSuggestions.Remove(gone);
            }
        }
        finally
        {
            _rowSuggestionsLoading = false;
        }

        if (moved) Changed?.Invoke();
    }

    private bool IsRowSuggestionStale(InboxItemDto item)
    {
        if (item.Status is not (InboxStatus.Unprocessed or InboxStatus.Deferred)) return false;

        return !_rowSuggestions.TryGetValue(item.Id, out var entry) || entry.Reload != _reloadVersion;
    }

    // --- Relations ------------------------------------------------------------
    //
    // What the item on screen already has to do with the rest of the backlog —
    // other items that look like the same capture, tasks that already carry it.
    // Asked of the module, which holds the join through its task port, and read
    // the way the suggestions are: once per item, again after any reload. The
    // Inbox never acts on one; the two acts below are the person's.

    /// <summary>The item the relations on screen were asked for, as the DTO
    /// instance it was then — cleared by a reload, like the suggestions'.</summary>
    private InboxItemDto? _relationsFor;

    /// <summary>What the selected item relates to, or null before the first
    /// answer or when it could not be read. Its <see cref="InboxRelationsDto.ItemId"/>
    /// says which item it is for, so a render between two items can tell.</summary>
    public InboxRelationsDto? Relations { get; private set; }

    /// <summary>Asks for the selected item's relations when the ones on screen
    /// were asked for another item, or before the last reload. Called on every
    /// render of the detail and a no-op when nothing changed. A failure leaves
    /// none rather than a toast, for the reason a suggestion's does: a relation
    /// is information, and one that could not be read is not an error to deal
    /// with.</summary>
    public async Task LoadRelationsAsync()
    {
        var item = SelectedItem;
        if (ReferenceEquals(item, _relationsFor)) return;

        _relationsFor = item;

        if (item is null)
        {
            if (Relations is null) return;

            Relations = null;
            Changed?.Invoke();
            return;
        }

        var answer = await _inbox.RelatedAsync(item.Id);

        // Another item was chosen, or a reload landed, while this was asked.
        if (!ReferenceEquals(item, _relationsFor)) return;

        Relations = answer is Ok<InboxRelationsDto>(var related) ? related : null;
        Changed?.Invoke();
    }

    /// <summary>The relations of <paramref name="item"/>, when the ones on
    /// screen are its; otherwise null.</summary>
    public InboxRelationsDto? RelationsOf(InboxItemDto item) =>
        Relations is { } relations && item is not null && relations.ItemId == item.Id ? relations : null;

    /// <summary>What "Archive as duplicate of…" offers for the selected item:
    /// the related items first, in the order they relate, then every other item,
    /// newest capture first — narrowed to the titles that hold
    /// <paramref name="query"/>, without regard to case. Never the item itself,
    /// and never an item already archived as a duplicate of it, directly or down
    /// a chain: the module refuses those as circular, so they are not offered.</summary>
    public IReadOnlyList<InboxItemDto> DuplicateCandidates(string? query)
    {
        if (SelectedItem is not { } item) return [];

        var byId = Items.ToDictionary(other => other.Id);
        var related = (RelationsOf(item)?.Items ?? [])
            .Select(relation => byId.GetValueOrDefault(relation.Id))
            .OfType<InboxItemDto>();
        var rest = Items.OrderByDescending(other => other.CapturedAt);

        return [.. related.Concat(rest)
            .Where(other => other.Id != item.Id && !LeadsTo(other, item.Id, byId))
            .DistinctBy(other => other.Id)
            .Where(other => Matches(other.Title, query))];
    }

    /// <summary>Whether <paramref name="other"/>'s duplicate chain reaches
    /// <paramref name="itemId"/>, as far as the items on screen show it.</summary>
    private static bool LeadsTo(InboxItemDto other, Guid itemId, Dictionary<Guid, InboxItemDto> byId)
    {
        var seen = new HashSet<Guid>();

        for (var next = other.DuplicateOf; next is { } id && seen.Add(id); next = byId.GetValueOrDefault(id)?.DuplicateOf)
        {
            if (id == itemId) return true;
        }

        return false;
    }

    /// <summary>The reason an item relates to the selected one, or null for
    /// one that does not — the note a picker row carries.</summary>
    public string? RelationReason(Guid otherId) =>
        SelectedItem is { } item ? RelationsOf(item)?.Items.FirstOrDefault(relation => relation.Id == otherId)?.Reason : null;

    /// <summary>What "Link to task…" offers for the selected item: the related
    /// tasks first, each with its reason, then the backlog's open tasks, each
    /// once — narrowed to the titles that hold <paramref name="query"/>.</summary>
    public IReadOnlyList<InboxTaskChoice> LinkCandidates(string? query)
    {
        if (SelectedItem is not { } item || RelationsOf(item) is not { } relations) return [];

        return [.. relations.Tasks
            .Select(task => new InboxTaskChoice(task.Id, task.Title, task.Reason, task.IsOpen))
            .Concat(relations.OpenTasks.Select(task => new InboxTaskChoice(task.Id, task.Title, null, true)))
            .DistinctBy(task => task.Id)
            .Where(task => Matches(task.Title, query))];
    }

    /// <summary>"Archive as duplicate of…": dismisses the selected item as the
    /// same capture as <paramref name="duplicateOf"/>. A decision like Archive,
    /// so triage moves on from it.</summary>
    public Task ArchiveAsDuplicateAsync(Guid duplicateOf) =>
        DecideAsync(
            item => _inbox.ArchiveAsDuplicateAsync(item.Id, duplicateOf),
            item => new InboxRestoreUndoStep(InboxDecisionKind.Archive, ArchiveAsDuplicateLabel, item.Id, DeferralOf(item)));

    /// <summary>"Link to task…": records that the selected item is already the
    /// task <paramref name="taskId"/>, so it leaves the queue routed to it and no
    /// new task is made.</summary>
    public Task LinkToTaskAsync(Guid taskId) =>
        DecideAsync(
            item => _inbox.LinkToTaskAsync(item.Id, taskId),
            item => new InboxRouteUndoStep(InboxDecisionKind.LinkToTask, "Link to task", item.Id, DeleteTasks: false, DeferralOf(item)));

    /// <summary>"Merge into a task": folds the item <paramref name="itemId"/>
    /// into the backlog task <paramref name="taskId"/> it repeats — its title,
    /// link and notes become a comment on the task, and it is archived as a
    /// duplicate of the task. A decision like Archive, so when the item is the
    /// one selected, triage moves on from it; any other item is merged where it
    /// is and the selection stays. A refusal is toasted and changes nothing.</summary>
    public async Task MergeIntoTaskAsync(Guid itemId, Guid taskId)
    {
        if (SelectedItem?.Id == itemId)
        {
            await DecideAsync(item => _inbox.MergeIntoTaskAsync(item.Id, taskId), MergeUndo);
            return;
        }

        var merged = Items.FirstOrDefault(item => item.Id == itemId);

        if (Report(await _inbox.MergeIntoTaskAsync(itemId, taskId))) return;

        _undo.Record(merged is not null
            ? MergeUndo(merged)
            : new InboxRestoreUndoStep(InboxDecisionKind.MergeIntoTask, "Merge into a task", itemId));

        await ReloadAsync();
    }

    private static InboxUndoStep MergeUndo(InboxItemDto item) =>
        new InboxRestoreUndoStep(InboxDecisionKind.MergeIntoTask, "Merge into a task", item.Id, DeferralOf(item));

    private static bool Matches(string title, string? query) =>
        string.IsNullOrWhiteSpace(query) || (title ?? string.Empty).Contains(query.Trim(), StringComparison.OrdinalIgnoreCase);

    // --- Attachments --------------------------------------------------------

    /// <summary>The largest picture drawn as a thumbnail. A bigger one is shown
    /// as a file row instead: a thumbnail travels to the page as a data URI, and
    /// in the web harness that is a render batch over the circuit.</summary>
    internal const long ThumbnailMaxBytes = 8L * 1024 * 1024;

    /// <summary>Thumbnails already read, by attachment id, as data URIs. Kept for
    /// the window's life: a file on this machine does not change under its id.</summary>
    private readonly Dictionary<Guid, string> _thumbnails = [];

    /// <summary>The file a Retry is running for, so its row can show it busy.</summary>
    public Guid? RetryingAttachmentId { get; private set; }

    /// <summary>Whether a picture on the item is drawn as a thumbnail rather than
    /// listed as a file: it is an image, it is on this machine, and it is small
    /// enough to draw.</summary>
    public static bool ShowsAsThumbnail(InboxAttachmentDto attachment) =>
        attachment.IsImage && attachment.Downloaded && attachment.SizeBytes <= ThumbnailMaxBytes;

    /// <summary>The thumbnail for one attachment, once <see cref="LoadThumbnailsAsync"/>
    /// has read it; null before, or when it could not be read.</summary>
    public string? Thumbnail(Guid attachmentId) => _thumbnails.GetValueOrDefault(attachmentId);

    /// <summary>Reads every thumbnail the item shows that is not read yet, and
    /// re-renders once when any arrived. A file that cannot be read is left out
    /// silently: its row still names it, and a toast per picture on every render
    /// would be noise about something the row already says.</summary>
    public async Task LoadThumbnailsAsync(InboxItemDto item)
    {
        var loaded = false;

        foreach (var attachment in item.Attachments.Where(ShowsAsThumbnail))
        {
            if (_thumbnails.ContainsKey(attachment.Id)) continue;

            var read = await _inbox.ReadAttachmentAsync(item.Id, attachment.Id);
            if (read is not Ok<byte[]>(var bytes)) continue;

            _thumbnails[attachment.Id] = $"data:{attachment.ContentType};base64,{Convert.ToBase64String(bytes)}";
            loaded = true;
        }

        if (loaded) Changed?.Invoke();
    }

    /// <summary>Whether a file plays in its row: a sound file on this machine. One
    /// still waiting or failed keeps its row's state and Retry instead.</summary>
    public static bool PlaysInPlace(InboxAttachmentDto attachment) =>
        attachment.IsAudio && attachment.Downloaded;

    /// <summary>Reads one of an item's files for its player. Null when the file is no
    /// longer on this machine — removed since the list was drawn — and an
    /// <see cref="IOException"/> for any other failure, so the player does not say a
    /// file was removed when it was only unreadable. The player turns the bytes into
    /// a blob URL, not a data URI, so a 24 MB recording does not cross the web
    /// harness's circuit as one string.</summary>
    public async Task<Stream?> OpenAttachmentStreamAsync(Guid itemId, Guid attachmentId, CancellationToken cancellationToken)
    {
        var read = await _inbox.ReadAttachmentAsync(itemId, attachmentId, cancellationToken);

        return read switch
        {
            Ok<byte[]>(var bytes) => new MemoryStream(bytes, writable: false),
            Error error when error.Code == InboxErrors.AttachmentNotDownloaded.Code || error.Code == InboxErrors.AttachmentNotFound.Code => null,
            Error error => throw new IOException(error.Message),
            Failure { Error: var error } when error.Code == InboxErrors.AttachmentNotDownloaded.Code || error.Code == InboxErrors.AttachmentNotFound.Code => null,
            Failure { Error: var error } => throw new IOException(error.Message),
        };
    }

    /// <summary>Opens one of the selected item's files with the machine's own
    /// application for it.</summary>
    public async Task OpenAttachmentAsync(Guid attachmentId)
    {
        if (SelectedItem is not { } item) return;

        Report(await _inbox.OpenAttachmentAsync(item.Id, attachmentId));
    }

    /// <summary>Fetches one of the selected item's files again, then reloads so
    /// the row shows the file or the new reason it failed.</summary>
    public Task RetryAttachmentAsync(Guid attachmentId) =>
        RetryAsync(attachmentId, (itemId, fileId) => _inbox.RetryAttachmentAsync(itemId, fileId));

    /// <summary>Sends one of the selected note's recordings to transcription again, after
    /// three failures (local ADR 0049 §6), then reloads so the row drops the failure. The
    /// recording itself goes out in the background; a success takes it off the note.</summary>
    public Task RetryTranscriptionAsync(Guid attachmentId) =>
        RetryAsync(attachmentId, (itemId, fileId) => _inbox.RetryTranscriptionAsync(itemId, fileId));

    /// <summary>One Retry on a file row at a time: the row shows it busy, the answer is
    /// reported, and the reload shows what came of it.</summary>
    private async Task RetryAsync(Guid attachmentId, Func<Guid, Guid, Task<Result>> retry)
    {
        if (SelectedItem is not { } item || RetryingAttachmentId is not null) return;

        RetryingAttachmentId = attachmentId;
        Changed?.Invoke();

        try
        {
            Report(await retry(item.Id, attachmentId));
        }
        finally
        {
            RetryingAttachmentId = null;
        }

        await ReloadAsync();
    }

    /// <summary>Puts the selected item aside until <paramref name="until"/>, or
    /// with no date until the reader returns it; on a deferred item it changes
    /// the date. The item stays selected: it leaves the queue's rows, and the
    /// detail still owes the reader the line that says until when.</summary>
    public Task DeferAsync(DateOnly? until) =>
        DecideAsync(
            item => _inbox.DeferAsync(item.Id, until),
            item => item.Status == InboxStatus.Deferred && item.DeferredUntil == until
                ? null
                : new InboxDeferUndoStep("Defer", item.Id, item.Status == InboxStatus.Deferred, item.DeferredUntil));

    /// <summary>The reader's calendar date, which is what a review date is
    /// counted from — the same local "today" the resurface sweep uses.</summary>
    public DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    /// <summary>Returns the selected deferred item to the queue now.</summary>
    public async Task ResurfaceAsync()
    {
        if (SelectedItem is not { } item) return;

        if (Report(await _inbox.ResurfaceAsync(item.Id))) return;

        await ReloadAsync();
    }

    /// <summary>Turns the selected item into backlog entries and tells the shell
    /// so. The item stays selected: its detail now says where it went.</summary>
    public Task RouteToBacklogAsync() => RouteSelectedAsync(previousRepoIds: null);

    /// <summary>The due date and My Day chosen beside Move to backlog, per item,
    /// until the item is routed. Held here rather than in either view so the
    /// column's detail, triage and the <c>r</c> key all route with the same
    /// choice. An item with no entry has chosen neither.</summary>
    private readonly Dictionary<Guid, InboxRouteScheduleDto> _routeSchedules = [];

    private static readonly InboxRouteScheduleDto NoSchedule = new();

    /// <summary>The due date and My Day the selected item will be routed with;
    /// empty when neither is chosen, which routes it the plain way.</summary>
    public InboxRouteScheduleDto RouteSchedule => SelectedItem is { } item ? ScheduleOf(item.Id) : NoSchedule;

    private InboxRouteScheduleDto ScheduleOf(Guid itemId) =>
        _routeSchedules.TryGetValue(itemId, out var schedule) ? schedule : NoSchedule;

    /// <summary>Chooses the due date the selected item's tasks get when it is
    /// moved to the backlog, or none with null.</summary>
    public void SetRouteDue(DateOnly? dueOn) => SetRouteSchedule(schedule => schedule with { DueOn = dueOn });

    /// <summary>Chooses whether the selected item's tasks go into today's My Day
    /// when it is moved to the backlog.</summary>
    public void SetRouteToMyDay(bool on) => SetRouteSchedule(schedule => schedule with { AddToMyDay = on });

    private void SetRouteSchedule(Func<InboxRouteScheduleDto, InboxRouteScheduleDto> change)
    {
        if (SelectedItem is not { } item || !IsOpen(item) || RoutingInFlight) return;

        var next = change(ScheduleOf(item.Id));
        if (next.IsEmpty) _routeSchedules.Remove(item.Id);
        else _routeSchedules[item.Id] = next;

        Changed?.Invoke();
    }

    /// <summary><see cref="RouteToBacklogAsync"/>, with the repositories the item
    /// had before a write made for this route, for its undo to put back.</summary>
    private async Task RouteSelectedAsync(IReadOnlyList<string>? previousRepoIds)
    {
        if (SelectedItem is not { } item || RoutingInFlight) return;

        var before = VisibleItems;
        RememberPosition();
        RouteRunning = true;
        Changed?.Invoke();

        try
        {
            var schedule = ScheduleOf(item.Id);
            var routed = await _inbox.RouteToBacklogAsync(item.Id, schedule: schedule.IsEmpty ? null : schedule);
            if (Report(routed, out var routedItem)) return;

            _routeSchedules.Remove(item.Id);

            _undo.Record(new InboxRouteUndoStep(InboxDecisionKind.MoveToBacklog, "Move to backlog", item.Id, DeleteTasks: true, DeferralOf(item), previousRepoIds));

            await ReloadAsync();
            if (TriageMode) AdvancePast(before, item.Id);
            Routed?.Invoke(routedItem);
        }
        finally
        {
            RouteRunning = false;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// To Brain into the Brain's inbox area: what the destination picker starts
    /// on, and what taking the <i>Keep as knowledge</i> suggestion does.
    /// </summary>
    public Task RouteToBrainAsync() => RouteToBrainAsync(folder: null);

    /// <summary>
    /// To Brain: writes the selected item into the person's Brain as a note — into
    /// <paramref name="folder"/>, a destination the picker listed
    /// (<see cref="LoadBrainDestinationsAsync"/>), or the inbox area when it is
    /// null — and moves on, as a route to the backlog does. The toast names the
    /// area and the note. A Brain that is not set up, or cannot be written, is said
    /// in a toast in the Brain's own words, and the item stays where it was. Its
    /// undo returns the item to the queue; the note is the person's file now, in
    /// their own folder, and stays.
    /// </summary>
    public Task RouteToBrainAsync(string? folder) => RouteToBrainAsync(folder, ToBrainLabel);

    /// <summary>
    /// Someday (<c>s</c>, local ADR 0054): To Brain with the Brain's
    /// <c>someday</c> area chosen, in one press — no picker. Everything else is
    /// To Brain's: routed once, the toast names the area and the note, the undo
    /// returns the item and leaves the note. A Brain whose areas have no
    /// <c>someday</c> is not asked (<see cref="SomedayUnavailableReason"/>), and
    /// one that refuses all the same says so in its own words while the item stays
    /// where it was.
    /// </summary>
    public Task RouteToSomedayAsync() => SomedayUnavailableReason is null
        ? RouteToBrainAsync(InboxBrainDestinationDto.SomedayFolder, SomedayLabel)
        : Task.CompletedTask;

    private async Task RouteToBrainAsync(string? folder, string label)
    {
        if (SelectedItem is not { } item || !IsOpen(item) || RoutingInFlight) return;

        var before = VisibleItems;
        RememberPosition();
        RouteRunning = true;
        Changed?.Invoke();

        try
        {
            var routed = await _inbox.RouteToBrainAsync(item.Id, string.IsNullOrWhiteSpace(folder) ? null : folder);
            if (Report(routed, out var brainRouted, BrainErrorTestId)) return;

            _undo.Record(new InboxRouteUndoStep(InboxDecisionKind.ToBrain, label, item.Id, DeleteTasks: false, DeferralOf(item)));

            await ReloadAsync();
            if (TriageMode) AdvancePast(before, item.Id);
            _toasts?.Publish(ToastMessage.Info(BrainRoutedMessage(ItemTitle(item), brainRouted), "inbox-brain-routed"));
        }
        finally
        {
            RouteRunning = false;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Done now (<c>n</c>, local ADR 0054 — the two-minute rule): routes the
    /// selected item to one task created already ticked, Done and
    /// <c>completed:</c> today, carrying the item's id as its provenance, and
    /// moves on as Move to backlog does. A due date or My Day chosen beside Move
    /// to backlog is not given to it: the work is over. Its undo deletes that task
    /// while it is still Done, and returns the item to the queue.
    /// </summary>
    public async Task DoneNowAsync()
    {
        if (SelectedItem is not { } item || !IsOpen(item) || RoutingInFlight) return;

        var before = VisibleItems;
        RememberPosition();
        RouteRunning = true;
        Changed?.Invoke();

        try
        {
            var routed = await _inbox.RouteDoneNowAsync(item.Id);
            if (Report(routed, out var routedItem)) return;

            _routeSchedules.Remove(item.Id);

            _undo.Record(new InboxRouteUndoStep(InboxDecisionKind.MoveToBacklog, DoneNowLabel, item.Id, DeleteTasks: true, DeferralOf(item)) { MadeDone = true });

            await ReloadAsync();
            if (TriageMode) AdvancePast(before, item.Id);
            Routed?.Invoke(routedItem);
            _toasts?.Publish(ToastMessage.Info($"Recorded \"{ItemTitle(item)}\" as done.", DoneNowToastTestId));
        }
        finally
        {
            RouteRunning = false;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Waiting for (<c>w</c>, local ADR 0054 §4): routes the selected item as Move
    /// to backlog does — one task per repository, with the due date and My Day
    /// chosen beside it — every task waiting on <paramref name="who"/>, free
    /// text, with the optional <paramref name="followUpOn"/> day to chase them.
    /// Moves on, and undoes, as Move to backlog does. A blank who, or one holding
    /// a backtick, is not sent: the dialog asking for it keeps its button off
    /// until the name can be written. In triage the repositories ticked there are
    /// written first, as triage's Move to backlog writes them, and the undo puts
    /// back the ones the item had.
    /// </summary>
    /// <returns>Whether the item was routed, so the dialog knows to close.</returns>
    public async Task<bool> WaitingForAsync(string who, DateOnly? followUpOn)
    {
        var waitingFor = new InboxWaitingForDto(who ?? string.Empty, followUpOn);
        if (!waitingFor.IsValid || SelectedItem is not { } item || !IsOpen(item) || RoutingInFlight) return false;

        IReadOnlyList<string>? previousRepoIds = null;
        var picked = TriageRepositories;
        if (TriageMode && !SameRepositories(picked, item.RepoIds))
        {
            if (!await TryAssignRepositoriesAsync(item.Id, picked)) return false;
            previousRepoIds = item.RepoIds;
        }

        var before = VisibleItems;
        RememberPosition();
        RouteRunning = true;
        Changed?.Invoke();

        try
        {
            var schedule = ScheduleOf(item.Id);
            var routed = await _inbox.RouteWaitingForAsync(item.Id, waitingFor, schedule.IsEmpty ? null : schedule);
            if (Report(routed, out var routedItem)) return false;

            _routeSchedules.Remove(item.Id);

            _undo.Record(new InboxRouteUndoStep(InboxDecisionKind.MoveToBacklog, WaitingForLabel, item.Id, DeleteTasks: true, DeferralOf(item), previousRepoIds));

            await ReloadAsync();
            if (TriageMode) AdvancePast(before, item.Id);
            Routed?.Invoke(routedItem);
            _toasts?.Publish(ToastMessage.Info($"\"{ItemTitle(item)}\" is waiting on {waitingFor.Who.Trim()}.", WaitingForToastTestId));
            return true;
        }
        finally
        {
            RouteRunning = false;
            Changed?.Invoke();
        }
    }

    /// <summary>Waiting for's name, on its buttons, its dialog and its undo.</summary>
    public const string WaitingForLabel = "Waiting for";

    /// <summary>What the Waiting for buttons say on hover: the act and its key.</summary>
    public const string WaitingForTitle = "Someone else has the next step: a task that waits on them (w)";

    /// <summary>The toast a Waiting for publishes.</summary>
    public const string WaitingForToastTestId = "inbox-waiting-for-routed";

    /// <summary>The Brain's destinations as last listed — each time the pane is
    /// opened or shown again, and each time the destination picker opens — or
    /// null before the first.</summary>
    private IReadOnlyList<InboxBrainDestinationDto>? _brainDestinations;

    /// <summary>
    /// Why Someday cannot be taken now, or null while it can: To Brain's own
    /// reason while the Brain cannot take a note, or — for a Brain whose areas,
    /// as last listed, have no <c>someday</c> (one that declares its own) — that
    /// it has none. Asked on render, so the buttons, <c>s</c> and the outcome card
    /// are disabled with the reason rather than offered and then refused.
    /// </summary>
    public string? SomedayUnavailableReason =>
        ToBrainUnavailableReason
        ?? (_brainDestinations is { Count: > 0 } listed
            && !listed.Any(destination => string.Equals(destination.Folder, InboxBrainDestinationDto.SomedayFolder, StringComparison.OrdinalIgnoreCase))
                ? NoSomedayArea
                : null);

    /// <summary>What Someday says while the Brain has no <c>someday</c> area.</summary>
    public const string NoSomedayArea = "Your Brain has no someday area. Declare one in its CONVENTIONS.md to keep possibilities there.";

    /// <summary>Someday's name, on its button and its undo.</summary>
    public const string SomedayLabel = "Someday";

    /// <summary>What the Someday buttons say on hover: the act and its key.</summary>
    public const string SomedayTitle = "Keep it in your Brain's someday area, not committed to (s)";

    /// <summary>Done now's name, on its button and its undo.</summary>
    public const string DoneNowLabel = "Done now";

    /// <summary>What the Done now buttons say on hover: the act and its key.</summary>
    public const string DoneNowTitle = "Done in two minutes: record it as a task already ticked (n)";

    /// <summary>The toast a Done now publishes.</summary>
    public const string DoneNowToastTestId = "inbox-done-now-routed";

    /// <summary>What the toast after a route To Brain says: the item, the area it
    /// went into, and the note it became.</summary>
    internal static string BrainRoutedMessage(string title, InboxBrainRoutedDto routed) =>
        $"Kept \"{title}\" in your Brain's {routed.Area} area as {routed.NotePath}.";

    /// <summary>
    /// Where To Brain can file the selected item, in the order its destination
    /// picker lists them: the Brain's inbox area first — the one the picker starts
    /// on — then its other areas in tab order and its projects. Read each time the
    /// picker opens, so an area or a project note made a moment ago is offered.
    /// With nothing listed — a Brain that answers none — the inbox area alone is,
    /// so the picker always has today's route on it.
    /// </summary>
    public async Task<IReadOnlyList<InboxBrainDestinationDto>> LoadBrainDestinationsAsync()
    {
        var listed = await _inbox.ListBrainDestinationsAsync();
        _brainDestinations = listed;
        if (listed.Count == 0) return [DefaultBrainDestination];

        var inbox = listed.FirstOrDefault(destination => destination.IsInbox);
        return inbox is null || ReferenceEquals(inbox, listed[0])
            ? listed
            : [inbox, .. listed.Where(destination => !ReferenceEquals(destination, inbox))];
    }

    /// <summary>Lists the Brain's destinations for <see cref="SomedayUnavailableReason"/>
    /// when the pane opens or is shown again. A Brain that cannot be listed
    /// leaves the last answer standing rather than failing the pane's open: the
    /// route itself still refuses in the Brain's own words.</summary>
    private async Task RefreshBrainDestinationsAsync()
    {
        try
        {
            await LoadBrainDestinationsAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>The picker's one row when the Brain lists no destination: the
    /// inbox area, whichever folder the Brain names it.</summary>
    internal static InboxBrainDestinationDto DefaultBrainDestination { get; } = new(string.Empty, "Inbox", IsInbox: true);

    /// <summary>To Brain's name, on its button and its undo.</summary>
    public const string ToBrainLabel = "To Brain";

    /// <summary>What the To Brain buttons say on hover: the act and its key, or —
    /// while the Brain cannot take a note — why not, in the words the route would
    /// refuse in.</summary>
    public const string ToBrainTitle = "Keep it as a note in your Brain, in the area you pick (b)";

    /// <summary>Why To Brain cannot be taken now, or null while it can. Asked on
    /// render, so a Brain folder set a moment ago enables the button at once.</summary>
    public string? ToBrainUnavailableReason => _inbox.BrainUnavailableReason;

    /// <summary>The test id of the toast a refused To Brain raises.</summary>
    internal const string BrainErrorTestId = "inbox-brain-error";

    /// <summary>
    /// To Event: makes the selected item a Spotted knowledge event and moves on,
    /// as To Brain does (<c>.devbook/domain/inbox/features.md#route-to-event</c>).
    /// Nothing happens while the Events area is off, because the route is not
    /// offered. A failure on Events' side is said in a toast and the item stays.
    /// Its undo returns the item to the queue; the event stays in Events.
    /// </summary>
    public async Task RouteToEventAsync()
    {
        if (!ToEventOffered || SelectedItem is not { } item || !IsOpen(item) || RoutingInFlight) return;

        var before = VisibleItems;
        RememberPosition();
        RouteRunning = true;
        Changed?.Invoke();

        try
        {
            var routed = await _inbox.RouteToEventAsync(item.Id);
            if (Report(routed, out _, EventErrorTestId)) return;

            _undo.Record(new InboxRouteUndoStep(InboxDecisionKind.ToEvent, ToEventLabel, item.Id, DeleteTasks: false, DeferralOf(item)));

            await ReloadAsync();
            if (TriageMode) AdvancePast(before, item.Id);
            _toasts?.Publish(ToastMessage.Info($"Spotted \"{ItemTitle(item)}\" as an event.", "inbox-event-routed"));
        }
        finally
        {
            RouteRunning = false;
            Changed?.Invoke();
        }
    }

    /// <summary>To Event's name, on its button and its undo.</summary>
    public const string ToEventLabel = "To Event";

    /// <summary>What the To Event buttons say on hover: the act and its key.</summary>
    public const string ToEventTitle = "Track it as a knowledge event (e)";

    /// <summary>Whether To Event is offered: while the Events area is on. Asked on
    /// render, so switching the flag shows or withdraws the route at once.</summary>
    public bool ToEventOffered => _inbox.ToEventOffered;

    /// <summary>The test id of the toast a refused To Event raises.</summary>
    internal const string EventErrorTestId = "inbox-event-error";

    /// <summary>Asks the drafter for a plan about the selected item and imports
    /// it. Refused up front when the drafter is unavailable — the button is
    /// disabled then, but a keyboard can still reach a disabled act's handler
    /// through a stale render, and the module answers with the same code.</summary>
    public async Task CreatePlanAsync()
    {
        if (SelectedItem is not { } item || RoutingInFlight) return;

        PlanRunning = true;
        Changed?.Invoke();

        try
        {
            // Asked only while the Brain can take a note: the checkbox is disabled
            // otherwise, and a choice made before the Brain went away is not one
            // the reader can see any more.
            var startProjectNote = StartProjectNote && ToBrainUnavailableReason is null;
            var routed = await _inbox.CreatePlanAsync(item.Id, startProjectNote);
            if (Report(routed, out var planned)) return;

            StartProjectNote = false;
            _undo.Record(new InboxRouteUndoStep(InboxDecisionKind.MoveToBacklog, "Create plan", item.Id, DeleteTasks: true, DeferralOf(item))
            {
                TakeBackPlan = planned.ProjectNotePath is { Length: > 0 },
            });

            await ReloadAsync();
            _toasts?.Publish(ToastMessage.Info(PlanCreatedMessage(item.Title, planned), "inbox-plan-created"));
            Routed?.Invoke(planned);
        }
        finally
        {
            PlanRunning = false;
            Changed?.Invoke();
        }
    }

    /// <summary>Whether the next Create plan also starts a project note in the
    /// Brain — <b>Also start a project note</b>, off until the reader ticks it, and
    /// off again once a plan is made.</summary>
    public bool StartProjectNote { get; private set; }

    /// <summary>Ticks or clears <b>Also start a project note</b>.</summary>
    public void SetStartProjectNote(bool on)
    {
        if (StartProjectNote == on) return;

        StartProjectNote = on;
        Changed?.Invoke();
    }

    /// <summary>The label of the Create plan option that starts a project note.</summary>
    public const string StartProjectNoteLabel = "Also start a project note";

    /// <summary>What the option says on hover while the Brain can take a note.</summary>
    public const string StartProjectNoteTitle = "Write a note for the plan in your Brain's projects area, and link the plan to it";

    /// <summary>What the toast after Create plan says: the entries, and the project
    /// note when one was started.</summary>
    internal static string PlanCreatedMessage(string title, InboxRoutedDto routed) =>
        routed.ProjectNotePath is { Length: > 0 } note
            ? $"Planned {Counted(routed.TaskIds.Count, "entry", "entries")} from \"{title}\", with its project note {note}."
            : $"Planned {Counted(routed.TaskIds.Count, "entry", "entries")} from \"{title}\".";

    // --- Triage, one item at a time ---------------------------------------------
    //
    // A triage session is a run of decisions over the rows on screen, and the
    // mode exists to make it short: one item at a time, "12 of 40" over it, and
    // each decision — archive, defer, move to a list, route — moving straight on
    // to the next item instead of leaving the reader on the one just decided.
    // Tags and repositories are not decisions; they refine the item and leave it
    // where it is. Held here rather than in the pane for the reason the picks
    // are: the shell re-mounts the pane when it moves slots, and a session that
    // forgot where it was would be a session started over.
    //
    // Leaving the mode changes nothing but the view: the item the reader stopped
    // at stays selected, so the queue opens on it.

    // --- AI triage (local ADR 0023) ----------------------------------------------
    // Asked of the module only while the advisor says it can run. While it
    // cannot — no Foundry, or none registered — nothing is asked and nothing is
    // exposed, so the pane draws no AI surface at all (ADR 0023 §4). A call that
    // fails, or throws, is the same as no answer: the item shows no cards, the
    // pass shows nothing, and triage carries on with the rule-based suggestions.

    /// <summary>The cards already asked for, by item, for the app session — one
    /// model call per item opened in triage (ADR 0023 §2), and one more each time
    /// the person presses Ask again. An item whose call failed is kept too, as no
    /// advice, so moving back to it does not ask again.</summary>
    private readonly Dictionary<Guid, InboxTriageAdviceDto?> _triageAdvice = [];

    /// <summary>The items whose cards are being asked for right now.</summary>
    private readonly HashSet<Guid> _triageAdvicePending = [];

    /// <summary>Whether any AI triage surface may be shown: the advisor is
    /// registered and can run. Read live, so configuring Foundry in Settings
    /// shows the surfaces without a restart, and removing it hides them.</summary>
    public bool TriageAdvisorAvailable => _inbox.TriageAdvisorAvailable;

    /// <summary>The AI cards for <paramref name="itemId"/>, or null — before
    /// they were asked for, when the call failed, when the advisor is not
    /// available, and when the answer has no card left to show. The answer is
    /// kept for the session, but the inbox moves on under it: a duplicate of a
    /// capture since decided, and plan members since decided, are left out, so
    /// a card never names what the reader can no longer find.</summary>
    public InboxTriageAdviceDto? TriageAdviceFor(Guid itemId)
    {
        if (!TriageAdvisorAvailable || !_triageAdvice.TryGetValue(itemId, out var advice) || advice is null) return null;

        var waiting = Items.Where(IsUndecided).Select(item => item.Id).ToHashSet();

        var duplicate = advice.Duplicate is { TargetKind: InboxTriageTargetKind.InboxItem } twin && !waiting.Contains(twin.TargetId)
            ? null
            : advice.Duplicate;
        if (_dismissedTriageCards.Contains((itemId, InboxTriageCardKind.Duplicate))) duplicate = null;

        var plan = _dismissedTriageCards.Contains((itemId, InboxTriageCardKind.Plan)) ? null : advice.Plan;
        if (plan is not null)
        {
            var members = plan.ItemIds.Where(waiting.Contains).ToList();
            plan = members.Count >= 2 ? plan with { ItemIds = members } : null;
        }

        var outcome = _dismissedTriageCards.Contains((itemId, InboxTriageCardKind.Outcome)) ? null : advice.Outcome;

        // A Waiting for card must name who: one that names no one the route can
        // write is not shown, whatever advisor sent it.
        if (outcome is { Outcome: InboxClarifyOutcome.WaitingFor } waitingFor && !new InboxWaitingForDto(waitingFor.Who ?? string.Empty).IsValid) outcome = null;

        var current = advice with { Duplicate = duplicate, Plan = plan, Outcome = outcome };
        return current.HasCards ? current : null;
    }

    /// <summary>The AI cards for the item being read, as <see cref="TriageAdviceFor"/>.</summary>
    public InboxTriageAdviceDto? TriageAdvice =>
        SelectedItemId is { } id ? TriageAdviceFor(id) : null;

    /// <summary>
    /// Asks for the AI cards of the item being read, when triage mode is on, the
    /// advisor can run, and they were not asked for before in this app session.
    /// Called when an item is opened in triage, and a no-op otherwise — never on
    /// intake, on a timer or while the list is browsed (ADR 0023 §2). The
    /// repositories sent are the ones Settings lists.
    /// </summary>
    public async Task LoadTriageAdviceAsync()
    {
        if (!TriageMode || SelectedItem is not { } item || !IsUndecided(item)) return;
        if (!TriageAdvisorAvailable) return;
        if (_triageAdvice.ContainsKey(item.Id) || !_triageAdvicePending.Add(item.Id)) return;

        await AskTriageAdvisorAsync(item, again: false);
    }

    /// <summary>Whether the advisor's answer for the item being read in triage has
    /// arrived — with cards, with none, or as a failure — while the advisor can
    /// run: when the AI section offers Ask again.</summary>
    public bool TriageAdviceAnswered =>
        TriageAdvisorAvailable
        && TriageMode
        && SelectedItem is { } item
        && IsUndecided(item)
        && _triageAdvice.ContainsKey(item.Id);

    /// <summary>Whether a call for the item being read is out right now: Ask again
    /// is disabled until it answers.</summary>
    public bool TriageAdvicePending =>
        SelectedItemId is { } id && _triageAdvicePending.Contains(id);

    /// <summary>
    /// Ask again: sends the item being read to the advisor once more, on the
    /// person's press, and replaces its cards with the new answer (ADR 0023 §2,
    /// requirements.md#ai-triage). Cards turned down for the item are forgotten
    /// when the answer lands, so one comes back only if the new answer carries
    /// it. The cards already on screen stay until then. A no-op outside triage,
    /// without the advisor, before the item's first answer, and while a call for
    /// it is out.
    /// </summary>
    public async Task AskTriageAdviceAgainAsync()
    {
        if (!TriageAdviceAnswered || SelectedItem is not { } item) return;
        if (!_triageAdvicePending.Add(item.Id)) return;

        Changed?.Invoke();
        await AskTriageAdvisorAsync(item, again: true);
    }

    /// <summary>The one call to the advisor both asks make; the caller has
    /// marked the item pending. A failed Ask again is no answer: the cards held
    /// and the ones turned down stay as they were.</summary>
    private async Task AskTriageAdvisorAsync(InboxItemDto item, bool again)
    {
        InboxTriageAdviceDto? advice = null;
        var answered = false;
        try
        {
            var answer = await _inbox.AdviseTriageAsync(item.Id, ConfiguredRepositories());
            advice = answer is Ok<InboxTriageAdviceDto>(var advised) ? advised : null;
            answered = advice is not null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A card is a proposal; one that could not be made is no card, not
            // an error the reader has to deal with.
            advice = null;
        }
        finally
        {
            _triageAdvicePending.Remove(item.Id);
        }

        if (again && !answered)
        {
            Changed?.Invoke();
            return;
        }

        if (again) _dismissedTriageCards.RemoveWhere(card => card.ItemId == item.Id);
        _triageAdvice[item.Id] = advice;
        Changed?.Invoke();
    }

    /// <summary>The AI triage pass on screen, or null — before it was asked
    /// for, after it was put away, when it failed, and while the advisor is not
    /// available.</summary>
    public InboxTriagePassDto? TriagePass => TriageAdvisorAvailable ? _triagePass : null;

    private InboxTriagePassDto? _triagePass;

    /// <summary>The one sentence that names why the last pass failed, or null —
    /// and null while the advisor is not available, like every AI surface.
    /// The reader stays in triage and nothing changed (ADR 0023 §4).</summary>
    public string? TriagePassError => TriageAdvisorAvailable ? _triagePassError : null;

    private string? _triagePassError;

    /// <summary>The number of the latest pass asked for, so an answer that
    /// lands after the pass was put away, or asked again, is dropped.</summary>
    private int _triagePassVersion;

    /// <summary>While the pass is being asked for.</summary>
    public bool TriagePassRunning { get; private set; }

    /// <summary>How many items the latest pass was asked about — the items
    /// still waiting in the slice when it was asked. "Reading n items…" while it
    /// runs, and "Read the n items still waiting" over its review.</summary>
    public int TriagePassItemCount { get; private set; }

    /// <summary>
    /// "Let AI propose the rest": asks for the pass over every unprocessed item
    /// of the slice being triaged, and answers whether one came back. Asked only
    /// when the advisor can run and a pass is not already running; a failure,
    /// thrown or returned, leaves no pass and one sentence in
    /// <see cref="TriagePassError"/>. Nothing is applied — the pass is a
    /// proposal until the reader presses Apply (ADR 0023 §5).
    /// </summary>
    public async Task<bool> ProposeTriagePassAsync()
    {
        if (TriagePassRunning || RoutingInFlight || !TriageAdvisorAvailable) return false;

        var ids = SliceItems.Where(IsUndecided).Select(item => item.Id).ToList();
        if (ids.Count == 0) return false;

        var version = ++_triagePassVersion;
        TriagePassRunning = true;
        TriagePassItemCount = ids.Count;
        _triagePassError = null;
        _triagePass = null;
        _triagePassDraft = null;
        _triagePassApplyError = null;
        Changed?.Invoke();

        InboxTriagePassDto? pass = null;
        string? error = null;
        try
        {
            var answer = await _inbox.ProposeTriagePassAsync(ids, ConfiguredRepositories());
            (pass, error) = answer switch
            {
                Ok<InboxTriagePassDto>(var proposed) => (proposed, null),
                Error refused => ((InboxTriagePassDto?)null, refused.Message),
                Failure { Error: var refused } => ((InboxTriagePassDto?)null, refused.Message),
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            error = $"The AI triage pass failed: {ex.Message}";
        }
        finally
        {
            TriagePassRunning = false;
        }

        // Put away, or asked again, while this one was out: its answer is stale.
        if (version != _triagePassVersion)
        {
            Changed?.Invoke();
            return false;
        }

        _triagePass = pass;
        _triagePassError = error;

        // The review is drawn over what the pass proposes for items still
        // waiting; a pass with nothing in it has nothing to review, and says so
        // rather than opening an empty screen.
        if (pass is not null)
        {
            // Someday cannot be taken while the Brain has no someday area or
            // cannot take a note, so the pass does not offer it either: those
            // items are left for the reader rather than stopping Apply.
            if (SomedayUnavailableReason is not null && pass.Outcomes.Any(outcome => outcome.Outcome == InboxClarifyOutcome.Someday))
            {
                var proposed = pass;
                var dropped = proposed.Outcomes
                    .Where(outcome => outcome.Outcome == InboxClarifyOutcome.Someday && !proposed.Unplaced.Contains(outcome.ItemId))
                    .Select(outcome => outcome.ItemId)
                    .ToList();
                pass = proposed with
                {
                    Outcomes = [.. proposed.Outcomes.Where(outcome => outcome.Outcome != InboxClarifyOutcome.Someday)],
                    Unplaced = [.. proposed.Unplaced, .. dropped],
                };
            }

            var draft = new InboxTriagePassDraft(pass, Items, Lists);
            if (draft.IsEmpty) _triagePassError = NothingProposed;
            else _triagePassDraft = draft;
        }

        Changed?.Invoke();

        return pass is not null;
    }

    /// <summary>What triage says when the pass came back with nothing for the
    /// items still waiting.</summary>
    internal const string NothingProposed = "The AI had nothing to propose for the items still waiting.";

    /// <summary>Puts the pass, or its failure, away — Discard and Back on the
    /// review screen, and Escape while it is shown. Nothing it proposed is
    /// applied.</summary>
    public void DismissTriagePass()
    {
        // Never under an Apply in flight: it is applying this draft, and what
        // it stops at is reported on it.
        if (BulkRunning) return;

        // A pass still out is put away too: its answer will be dropped.
        _triagePassVersion++;

        if (_triagePass is null && _triagePassError is null && _triagePassDraft is null && _triagePassApplyError is null) return;

        ForgetTriagePass();
        Changed?.Invoke();
    }

    /// <summary>The pass was asked about one slice and its rows: opening
    /// another, or filtering these, puts it away — but never under an Apply in
    /// flight, which is applying it.</summary>
    private void ForgetTriagePassForNewRows()
    {
        if (BulkRunning) return;

        _triagePassVersion++;
        ForgetTriagePass();
    }

    private void ForgetTriagePass()
    {
        _triagePass = null;
        _triagePassError = null;
        _triagePassDraft = null;
        _triagePassApplyError = null;
    }

    // --- Reviewing and applying the pass -----------------------------------------
    //
    // The pass is a proposal until the reader presses Apply (ADR 0023 §5). The
    // review screen edits a draft of it; Apply runs the accepted decisions through
    // the port, one act each, and every one that lands goes onto the undo history
    // as its own step, so U takes them back one at a time.

    /// <summary>The pass under review, or null — before a pass came back, after
    /// it was applied or put away, and while the advisor is not available.
    /// While it is not null the triage body is the review screen.</summary>
    public InboxTriagePassDraft? TriagePassDraft => TriageAdvisorAvailable ? _triagePassDraft : null;

    private InboxTriagePassDraft? _triagePassDraft;

    /// <summary>The sentence saying which decision Apply stopped at and why, or
    /// null. The draft stays open on what is left.</summary>
    public string? TriagePassApplyError => TriageAdvisorAvailable ? _triagePassApplyError : null;

    private string? _triagePassApplyError;

    /// <summary>The toast an Apply answers with, applied or stopped.</summary>
    public const string TriagePassResultTestId = "inbox-pass-result";

    /// <summary>
    /// Apply on the review screen: runs the accepted decisions in order through
    /// <see cref="InboxTriagePassApply"/>, records each one that landed as its
    /// own undo step, and reloads. Applied whole, the review closes with a
    /// sentence counting what was done and what is left for the reader. Stopped
    /// part way, the review stays open on what was not applied, with the
    /// sentence naming the item it stopped at, and what did land stays — and
    /// can be undone. Answers whether every decision was applied.
    /// </summary>
    public async Task<bool> ApplyTriagePassAsync()
    {
        if (TriagePassDraft is not { DecisionCount: > 0 } draft || RoutingInFlight) return false;

        var decisions = draft.Decisions();
        var before = Items.ToDictionary(item => item.Id);
        var titles = draft.Titles;

        BulkRunning = true;
        _triagePassApplyError = null;
        Changed?.Invoke();

        try
        {
            var outcome = await InboxTriagePassApply.ApplyAsync(_inbox, decisions, titles);

            foreach (var applied in outcome.Applied) RecordApplied(applied, before);

            await ReloadAsync();

            if (outcome.Failure is { } failure)
            {
                draft.Remove(outcome.Applied.Select(applied => applied.Decision), Items, SliceItems);
                _triagePassApplyError = failure.Sentence;
                _toasts?.Publish(ToastMessage.Warning(failure.Sentence, TriagePassResultTestId));
            }
            else
            {
                var left = draft.Unplaced.Count(id => Items.Any(item => item.Id == id && IsUndecided(item)));
                _triagePassVersion++;
                ForgetTriagePass();

                var sentence = $"Applied {Counted(outcome.Applied.Count, "decision", "decisions")}."
                    + (left > 0 ? $" {left} left for you." : string.Empty);
                _toasts?.Publish(ToastMessage.Info(sentence, TriagePassResultTestId));
            }

            // The item triage was reading may be one the pass decided: triage
            // goes on from the first item still waiting.
            if (TriageMode && (SelectedItem is not { } reading || !IsUndecided(reading)))
            {
                SelectedItemId = VisibleItems.FirstOrDefault(IsUndecided)?.Id;
                RememberPosition();
            }

            foreach (var applied in outcome.Applied)
            {
                if (applied.Batch is { Routed.Count: > 0 } batch) BatchRouted?.Invoke(batch);
                if (applied.Routed is { } routed) Routed?.Invoke(routed);
            }

            return outcome.Succeeded;
        }
        finally
        {
            BulkRunning = false;
            Changed?.Invoke();
        }
    }

    /// <summary>"Triage them": puts the review away — nothing applied — and opens
    /// triage on the first item the pass left for the reader. Triage still walks
    /// the whole slice from there.</summary>
    public void TriageLeftOver()
    {
        if (RoutingInFlight) return;

        // Only an item triage can land on: one in the rows on screen.
        var first = TriagePassDraft?.Unplaced
            .Select(id => VisibleItems.FirstOrDefault(item => item.Id == id))
            .FirstOrDefault(item => item is not null && IsUndecided(item));

        DismissTriagePass();

        if (first is null) return;

        SelectedItemId = first.Id;
        RememberPosition();
        Changed?.Invoke();
    }

    /// <summary>One applied decision as one undo step — a plan as one group of
    /// its routed members and the duplicates its batch archived.</summary>
    private void RecordApplied(InboxTriageApplied applied, IReadOnlyDictionary<Guid, InboxItemDto> before)
    {
        InboxDeferral? Deferral(Guid id) => before.TryGetValue(id, out var item) ? DeferralOf(item) : null;

        switch (applied.Decision)
        {
            case InboxTriagePlanDecision when applied.Batch is { } batch:
                RecordGroup(
                    InboxDecisionKind.MoveToBacklog,
                    "Move to backlog",
                    [
                        .. batch.Routed.Select(routed => (InboxUndoStep)new InboxRouteUndoStep(
                            InboxDecisionKind.MoveToBacklog, "Move to backlog", routed.InboxItemId, DeleteTasks: true, Deferral(routed.InboxItemId))),
                        .. batch.Archived.Select(archived => (InboxUndoStep)new InboxRestoreUndoStep(
                            InboxDecisionKind.Archive, ArchiveAsDuplicateLabel, archived, Deferral(archived))),
                    ]);
                break;
            case InboxTriageDuplicateDecision { Choice: InboxTriageDuplicateChoice.Merge, TargetKind: InboxTriageTargetKind.Task } merge:
                _undo.Record(before.TryGetValue(merge.ItemId, out var merged)
                    ? MergeUndo(merged)
                    : new InboxRestoreUndoStep(InboxDecisionKind.MergeIntoTask, "Merge into a task", merge.ItemId));
                break;
            case InboxTriageDuplicateDecision { Choice: InboxTriageDuplicateChoice.Merge } duplicate:
                _undo.Record(new InboxRestoreUndoStep(InboxDecisionKind.Archive, ArchiveAsDuplicateLabel, duplicate.ItemId, Deferral(duplicate.ItemId)));
                break;
            case InboxTriageDuplicateDecision archived:
                _undo.Record(new InboxRestoreUndoStep(InboxDecisionKind.Archive, "Archive", archived.ItemId, Deferral(archived.ItemId)));
                break;
            case InboxTriageArchiveDecision archive:
                _undo.Record(new InboxRestoreUndoStep(InboxDecisionKind.Archive, "Archive", archive.ItemId, Deferral(archive.ItemId)));
                break;
            case InboxTriageRouteDecision route:
                // Apply wrote the route's repositories before routing (when it
                // named any); the undo puts back what the item had before.
                var previousRepoIds = route.Repositories.Count > 0 && before.TryGetValue(route.ItemId, out var routedItem)
                    ? routedItem.RepoIds
                    : null;
                _undo.Record(new InboxRouteUndoStep(InboxDecisionKind.MoveToBacklog, "Move to backlog", route.ItemId, DeleteTasks: true, Deferral(route.ItemId), previousRepoIds));
                break;
            case InboxTriageFilingDecision filing:
                // Filed where it already was: nothing moved, so nothing to take back.
                var previous = before.TryGetValue(filing.ItemId, out var filed) ? filed.ListId : null;
                if (previous != filing.ListId) _undo.Record(new InboxMoveUndoStep("Move to list", filing.ItemId, previous));
                break;
            case InboxTriageOutcomeDecision { Outcome: InboxClarifyOutcome.Someday } someday:
                _undo.Record(new InboxRouteUndoStep(InboxDecisionKind.ToBrain, SomedayLabel, someday.ItemId, DeleteTasks: false, Deferral(someday.ItemId)));
                break;
            case InboxTriageOutcomeDecision { Outcome: InboxClarifyOutcome.WaitingFor } waiting:
                _undo.Record(new InboxRouteUndoStep(InboxDecisionKind.MoveToBacklog, WaitingForLabel, waiting.ItemId, DeleteTasks: true, Deferral(waiting.ItemId)));
                break;
            case InboxTriageOutcomeDecision doneNow:
                _undo.Record(new InboxRouteUndoStep(InboxDecisionKind.MoveToBacklog, DoneNowLabel, doneNow.ItemId, DeleteTasks: true, Deferral(doneNow.ItemId)) { MadeDone = true });
                break;
        }
    }

    /// <summary>Waiting for its first decision: unprocessed and never routed.</summary>
    private static bool IsUndecided(InboxItemDto item) =>
        item.Status == InboxStatus.Unprocessed && item.Routing is null;

    /// <summary>The repositories Settings lists, <c>owner/name</c>, as the
    /// advisor may name them: the ones the pickers offer, so the advisor does not
    /// propose an archived repository the reader cannot see.</summary>
    private IReadOnlyList<string> ConfiguredRepositories() =>
        [.. OfferedRepositories().Select(repository => repository.FullName)];

    /// <summary>Where the item being read sat in the rows, the last time it was
    /// in them. A decision takes an item out of the rows while it stays
    /// selected, and "next" from there means the row that slid into its place.</summary>
    private int _lastPosition;

    /// <summary>Whether the pane shows one item at a time.</summary>
    public bool TriageMode { get; private set; }

    /// <summary>Whether the pane shows its Sources tab rather than the queue.
    /// Held here, not on the pane, for the reason triage mode is: the pane
    /// re-mounts when it changes slot, and a tab that snapped back to the
    /// queue on that would be one the reader keeps choosing again.</summary>
    public bool SourcesShown { get; private set; }

    /// <summary>Shows the Sources tab, or the queue again.</summary>
    public void ShowSources(bool shown)
    {
        if (SourcesShown == shown) return;

        SourcesShown = shown;
        Changed?.Invoke();
    }

    /// <summary>The zero-based place of the item being read among the rows on
    /// screen, or -1 when none is chosen or it has left them.</summary>
    public int TriagePosition => SelectedItemId is { } id ? IndexOf(VisibleItems, id) : -1;

    /// <summary>Opens or leaves triage mode. Opening it on nothing, or on an
    /// item no longer in the rows, starts at the first row still waiting for a
    /// decision; opening it on a routed row starts at the first waiting row
    /// after it — triage reads only what is still open.</summary>
    public void SetTriageMode(bool on)
    {
        if (TriageMode == on) return;

        TriageMode = on;

        // The pass, and its review, belong to the triage it was asked from.
        if (!on) ForgetTriagePassForNewRows();

        if (on && (TriagePosition < 0 || SelectedItem is { } chosen && !IsOpen(chosen)))
        {
            var rows = VisibleItems;
            var from = Math.Max(TriagePosition, 0);
            SelectedItemId = (rows.Skip(from).FirstOrDefault(IsOpen) ?? rows.FirstOrDefault(IsOpen))?.Id;
            RememberPosition();
        }

        // The session is counted against the rows it began with: a decision
        // takes a row out of the slice, and a total that shrank with every one
        // would never say how far along the reader is.
        _triageStartedWith.Clear();
        _triageStartedAs.Clear();
        _triageRepositoryPicks.Clear();
        if (on) TakeInTriageArrivals();

        Changed?.Invoke();
    }

    // --- Triage's progress, picker, cards and aside ----------------------------

    /// <summary>The ids of the rows triage has counted, in order: the rows on
    /// screen when it began, then any row that arrived in the slice since — a
    /// capture made during the session — after them. Empty outside triage.</summary>
    private readonly List<Guid> _triageStartedWith = [];

    /// <summary>What each counted row looked like when triage first counted it,
    /// so progress can tell which of them a decision has since changed.</summary>
    private readonly Dictionary<Guid, TriageRowState> _triageStartedAs = [];

    private readonly record struct TriageRowState(InboxStatus Status, bool Routed, Guid? ListId, DateOnly? DeferredUntil)
    {
        public static TriageRowState Of(InboxItemDto item) =>
            new(item.Status, item.Routing is not null, item.ListId, item.DeferredUntil);
    }

    /// <summary>Counts every open row on screen not counted yet, after the ones
    /// that are: an arrival gets the next number and grows the total, so no two
    /// items share a number and none reads "0 of N". A row already routed when it
    /// is first seen is not counted: triage never lands on it, so a total that
    /// held it could never be reached. A counted row that is decided stays counted.</summary>
    private void TakeInTriageArrivals()
    {
        foreach (var item in VisibleItems)
        {
            if (_triageStartedAs.ContainsKey(item.Id) || !IsOpen(item)) continue;

            _triageStartedWith.Add(item.Id);
            _triageStartedAs[item.Id] = TriageRowState.Of(item);
        }
    }

    /// <summary>How many of the rows triage counts have been decided since it
    /// began — their status, routing, list or review date changed, or they left
    /// the inbox — which is what the progress bar fills with. An undone decision
    /// puts the row back as it was, and it stops counting.</summary>
    public int TriageProgressed
    {
        get
        {
            var byId = Items.ToDictionary(item => item.Id);
            return _triageStartedWith.Count(id =>
                !byId.TryGetValue(id, out var item) || TriageRowState.Of(item) != _triageStartedAs[id]);
        }
    }

    /// <summary>The repositories ticked in triage, by item, for the session —
    /// a pick made here wins over the advisor's and the item's own.</summary>
    private readonly Dictionary<Guid, IReadOnlyList<string>> _triageRepositoryPicks = [];

    /// <summary>The AI cards turned down this app session, by item and kind.</summary>
    private readonly HashSet<(Guid ItemId, InboxTriageCardKind Kind)> _dismissedTriageCards = [];

    /// <summary>How many items the slice held still waiting for a decision when
    /// triage began, plus any that arrived since — the "total" of "n of total"
    /// (requirements.md, "Triage counts the session"). A row already routed is
    /// not counted: triage never lands on it.</summary>
    public int TriageTotal => _triageStartedWith.Count;

    /// <summary>The one-based place of the item shown among the rows triage
    /// counts; 0 only when no item is shown. Every row on screen is counted by
    /// the reload that brought it, so an item the reader can step to has one.</summary>
    public int TriageNumber => SelectedItemId is { } id ? _triageStartedWith.IndexOf(id) + 1 : 0;

    /// <summary>The AI cards shown for the item being read in triage, in the
    /// order they are numbered: the duplicate first, then the plan. Empty outside
    /// triage, for a decided item, and whenever <see cref="TriageAdvice"/> is
    /// null — the advisor unavailable, failed, or with nothing left to say.</summary>
    public IReadOnlyList<InboxTriageCardKind> TriageCards
    {
        get
        {
            if (!TriageMode || SelectedItem is not { } item || !IsUndecided(item) || TriageAdvice is not { } advice) return [];

            var cards = new List<InboxTriageCardKind>(3);
            if (advice.Duplicate is not null) cards.Add(InboxTriageCardKind.Duplicate);
            if (advice.Plan is not null) cards.Add(InboxTriageCardKind.Plan);
            if (advice.Outcome is not null) cards.Add(InboxTriageCardKind.Outcome);
            return cards;
        }
    }

    /// <summary>Turns an AI card down for the item for this app session — "Not
    /// a duplicate" and "Dismiss". Nothing is recorded with the module: the
    /// card is a proposal, and one turned down simply is not shown again.</summary>
    public void DismissTriageCard(Guid itemId, InboxTriageCardKind kind)
    {
        if (!_dismissedTriageCards.Add((itemId, kind))) return;

        Changed?.Invoke();
    }

    /// <summary>Takes the card with the zero-based <paramref name="index"/> in
    /// <see cref="TriageCards"/> through its main act, as its number key does.</summary>
    public async Task TakeTriageCardAsync(int index)
    {
        var cards = TriageCards;
        if (index < 0 || index >= cards.Count) return;

        switch (cards[index])
        {
            case InboxTriageCardKind.Duplicate:
                await MergeTriageDuplicateAsync();
                break;

            case InboxTriageCardKind.Plan:
                await MakeTriagePlanAsync();
                break;

            case InboxTriageCardKind.Outcome:
                await TakeTriageOutcomeAsync();
                break;
        }
    }

    /// <summary>The outcome card's main act: Someday or Done now, the decision
    /// the card names, taken as its button and key take it. Waiting for decides
    /// nothing yet: it asks for the Waiting for dialog (<see cref="WaitingForAsked"/>)
    /// filled with the name the model read.</summary>
    public Task TakeTriageOutcomeAsync()
    {
        switch (TriageAdvice?.Outcome)
        {
            case { Outcome: InboxClarifyOutcome.Someday }:
                return RouteToSomedayAsync();
            case { Outcome: InboxClarifyOutcome.DoneNow }:
                return DoneNowAsync();
            case { Outcome: InboxClarifyOutcome.WaitingFor, Who: { } who }:
                if (SelectedItem is { } item && IsOpen(item) && !RoutingInFlight) WaitingForAsked?.Invoke(who);
                return Task.CompletedTask;
            default:
                return Task.CompletedTask;
        }
    }

    /// <summary>The duplicate card's main act: merge the item into the backlog
    /// task it repeats, or archive it as a duplicate of the inbox item it
    /// repeats. A decision, so triage moves on.</summary>
    public Task MergeTriageDuplicateAsync()
    {
        if (SelectedItem is not { } item || RoutingInFlight || TriageAdvice?.Duplicate is not { } duplicate) return Task.CompletedTask;

        return duplicate.TargetKind == InboxTriageTargetKind.Task
            ? MergeIntoTaskAsync(item.Id, duplicate.TargetId)
            : ArchiveAsDuplicateAsync(duplicate.TargetId);
    }

    /// <summary>The other undecided inbox item that relates to the one being
    /// read, when the duplicate card's target is a backlog task — the third of
    /// "Merge all three". Null otherwise.</summary>
    public InboxItemDto? TriageDuplicateCompanion
    {
        get
        {
            if (SelectedItem is not { } item || TriageAdvice?.Duplicate is not { TargetKind: InboxTriageTargetKind.Task }) return null;

            var byId = Items.ToDictionary(other => other.Id);
            return (RelationsOf(item)?.Items ?? [])
                .Select(relation => byId.GetValueOrDefault(relation.Id))
                .OfType<InboxItemDto>()
                .FirstOrDefault(other => other.Id != item.Id && IsUndecided(other));
        }
    }

    /// <summary>"Merge all three": merges <see cref="TriageDuplicateCompanion"/>
    /// and then the item being read into the backlog task, recorded as one undo
    /// step, and moves triage on as a decision does. The companion is merged
    /// first, so a refusal there leaves the item being read untouched.</summary>
    public async Task MergeAllIntoTaskAsync()
    {
        if (SelectedItem is not { } item
            || RoutingInFlight
            || TriageAdvice?.Duplicate is not { TargetKind: InboxTriageTargetKind.Task } duplicate
            || TriageDuplicateCompanion is not { } companion)
        {
            return;
        }

        var before = VisibleItems;
        RememberPosition();

        if (Report(await _inbox.MergeIntoTaskAsync(companion.Id, duplicate.TargetId))) return;

        var steps = new List<InboxUndoStep> { MergeUndo(companion) };
        var merged = !Report(await _inbox.MergeIntoTaskAsync(item.Id, duplicate.TargetId));
        if (merged) steps.Add(MergeUndo(item));

        RecordGroup(InboxDecisionKind.MergeIntoTask, MergeAllLabel, steps);

        await ReloadAsync();
        if (merged && TriageMode) AdvancePast(before, item.Id);
    }

    internal const string MergeAllLabel = "Merge all into a task";

    /// <summary>The members of the plan card other than the item being read, as
    /// the inbox has them, in the card's order.</summary>
    public IReadOnlyList<InboxItemDto> TriagePlanMembers
    {
        get
        {
            if (SelectedItemId is not { } id || TriageAdvice?.Plan is not { } plan) return [];

            var byId = Items.ToDictionary(item => item.Id);
            return [.. plan.ItemIds
                .Where(member => member != id)
                .Select(member => byId.GetValueOrDefault(member))
                .OfType<InboxItemDto>()];
        }
    }

    /// <summary>The plan card's main act: opens "Before you route" on the item
    /// and the captures the card groups with it — the batch path the bulk bar
    /// takes, under a tag minted from the card's title rather than the
    /// selection's stem. A batch that routes the item moves triage on.</summary>
    public Task<InboxBulkOutcome> MakeTriagePlanAsync()
    {
        if (SelectedItem is null || TriageAdvice?.Plan is not { } plan) return Task.FromResult(InboxBulkOutcome.Nothing);

        var byId = Items.ToDictionary(item => item.Id);
        IReadOnlyList<InboxItemDto> members = [.. plan.ItemIds.Select(id => byId.GetValueOrDefault(id)).OfType<InboxItemDto>()];

        return BeginRouteAsync(members, listId: null, plan.Title);
    }

    internal const string AddToPlanLabel = "Add to an existing plan";

    /// <summary>The plans "Add to an existing plan…" offers, as
    /// <see cref="LoadExistingPlansAsync"/> last read them: the open plans by tag
    /// and title, sorted by title. Empty before the first read and when there
    /// are none.</summary>
    public IReadOnlyList<InboxBacklogPlanDto> ExistingPlans { get; private set; } = [];

    /// <summary>Reads the plans to offer again, each time the picker opens, so a
    /// plan made a moment ago is there. A read that fails offers none.</summary>
    public async Task<IReadOnlyList<InboxBacklogPlanDto>> LoadExistingPlansAsync()
    {
        try
        {
            ExistingPlans = await _backlogPlans.ListPlansAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The picker says there are no plans rather than failing the pane.
            ExistingPlans = [];
        }

        Changed?.Invoke();
        return ExistingPlans;
    }

    /// <summary>
    /// The plan card's "Add to an existing plan…": routes the item being read and
    /// the captures the card groups with it into the plan <paramref name="planTag"/>
    /// names — one at a time, each as a single route carrying the tag, never an
    /// import, which would clear the plan's not-started entries
    /// (<see cref="InboxPlanTag"/>). The other captures go first, so a refusal
    /// there leaves the item being read untouched. Recorded as one undo step;
    /// a decision on the item read, so triage moves on.
    /// </summary>
    public async Task<InboxBulkOutcome> AddTriagePlanToExistingAsync(string planTag)
    {
        if (string.IsNullOrWhiteSpace(planTag) || RoutingInFlight) return InboxBulkOutcome.Nothing;
        if (SelectedItem is not { } item || !IsUndecided(item) || TriageAdvice?.Plan is null) return InboxBulkOutcome.Nothing;

        // The advice is kept for the session, so only the members still open go.
        IReadOnlyList<InboxItemDto> members = [.. TriagePlanMembers.Where(IsOpen), item];
        var title = ExistingPlans.FirstOrDefault(existing => string.Equals(existing.Tag, planTag, StringComparison.OrdinalIgnoreCase))?.Title ?? planTag;

        var before = VisibleItems;
        RememberPosition();
        RouteRunning = true;
        Changed?.Invoke();

        var steps = new List<InboxUndoStep>();
        var routed = new List<InboxRoutedDto>();
        var failures = new List<InboxBulkFailure>();
        try
        {
            foreach (var member in members)
            {
                Result<InboxRoutedDto> result;
                try
                {
                    result = await _inbox.RouteToPlanAsync(member.Id, planTag);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Thrown rather than refused: the members already routed are
                    // still real, so the gesture stops here and stays undoable.
                    result = Result.Failure<InboxRoutedDto>(Error.Unexpected("inbox.route.failed", ex.Message));
                }

                if (result.Value is Error refused)
                {
                    failures.Add(new InboxBulkFailure(member.Id, ItemTitle(member), refused));
                    break;
                }

                if (result.Value is Failure { Error: var firstRefused })
                {
                    failures.Add(new InboxBulkFailure(member.Id, ItemTitle(member), firstRefused));
                    break;
                }

                if (result.Value is Ok<InboxRoutedDto>(var done))
                {
                    routed.Add(done);
                    steps.Add(new InboxRouteUndoStep(InboxDecisionKind.MoveToBacklog, AddToPlanLabel, member.Id, DeleteTasks: true, DeferralOf(member)));
                }
            }
        }
        finally
        {
            // Recorded whatever ended the loop, so what was routed can be taken back.
            RecordGroup(InboxDecisionKind.MoveToBacklog, AddToPlanLabel, steps);
            RouteRunning = false;
        }

        await ReloadAsync();
        if (TriageMode && routed.Any(done => done.InboxItemId == item.Id)) AdvancePast(before, item.Id);
        Changed?.Invoke();

        foreach (var done in routed) Routed?.Invoke(done);

        var outcome = new InboxBulkOutcome(routed.Count, 0, failures);
        var message = failures.Count == 0
            ? $"Added {Counted(routed.Count, "item", "items")} to the plan {title}."
            : $"Added {Counted(routed.Count, "item", "items")} to the plan {title}; {failures[0].Title} could not go: {failures[0].Error.Message}";
        _toasts?.Publish(failures.Count > 0
            ? ToastMessage.Warning(message, BulkResultTestId)
            : ToastMessage.Info(message, BulkResultTestId));

        return outcome;
    }

    /// <summary>The repositories the advisor would route the item being read
    /// to, as far as Settings still lists them — the boxes marked "AI". Empty
    /// outside triage, for a decided item, and while the advisor is unavailable.</summary>
    public IReadOnlyList<string> TriageSuggestedRepositories
    {
        get
        {
            if (!TriageMode || !TriageAdvisorAvailable || SelectedItem is not { } item || !IsOpen(item)) return [];
            if (!_triageAdvice.TryGetValue(item.Id, out var advice) || advice is null) return [];

            var configured = ConfiguredRepositories();
            return [.. advice.Repositories
                .Where(repository => configured.Contains(repository, StringComparer.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)];
        }
    }

    /// <summary>The boxes ticked under "Move to backlog in" for the item being
    /// read: a pick made in triage, else the advisor's repositories, else the
    /// item's own.</summary>
    public IReadOnlyList<string> TriageRepositories
    {
        get
        {
            if (SelectedItem is not { } item) return [];
            if (_triageRepositoryPicks.TryGetValue(item.Id, out var picked)) return picked;

            return TriageSuggestedRepositories is { Count: > 0 } suggested ? suggested : item.RepoIds;
        }
    }

    /// <summary>What Move to backlog makes with the boxes ticked now.</summary>
    public string TriageRouteHint => RouteHint(TriageRepositories.Count);

    internal static string RouteHint(int repositories) => repositories switch
    {
        0 => $"one entry, in the {Backlog.SharedKernel.BrainScope.Name}",
        1 => "one entry",
        _ => $"{repositories} linked entries",
    };

    /// <summary>Ticks or unticks one repository for the item being read and
    /// writes the new set to the item — ticking writes its repositories.</summary>
    public async Task SetTriageRepositoryAsync(string repoId, bool picked)
    {
        if (string.IsNullOrWhiteSpace(repoId) || SelectedItem is not { } item || !IsOpen(item) || RoutingInFlight) return;

        var current = TriageRepositories.Where(id => !string.Equals(id, repoId, StringComparison.OrdinalIgnoreCase));
        var chosen = (picked ? current.Append(repoId) : current).ToList();

        // Settings' order, so the set reads the same whichever box was ticked first.
        var order = ConfiguredRepositories();
        IReadOnlyList<string> next = [.. chosen.OrderBy(id => IndexOrLast(order, id))];

        _triageRepositoryPicks[item.Id] = next;
        if (!await TryAssignRepositoriesAsync(item.Id, next))
        {
            _triageRepositoryPicks.Remove(item.Id);
            Changed?.Invoke();
        }
    }

    /// <summary>Move to backlog from triage, by R or its button: the ticked
    /// repositories are written first when they are not what the item carries —
    /// the advisor's preselection, say — and then the item is routed. Its undo
    /// puts back the repositories the item had before that write; ticks made
    /// earlier were their own edits, and stay.</summary>
    public async Task RouteFromTriageAsync()
    {
        if (SelectedItem is not { } item || !IsOpen(item) || RoutingInFlight) return;

        var picked = TriageRepositories;
        IReadOnlyList<string>? previous = null;

        if (!SameRepositories(picked, item.RepoIds))
        {
            if (!await TryAssignRepositoriesAsync(item.Id, picked)) return;
            previous = item.RepoIds;
        }

        await RouteSelectedAsync(previous);
    }

    private async Task<bool> TryAssignRepositoriesAsync(Guid itemId, IReadOnlyList<string> repoIds)
    {
        if (Report(await _inbox.AssignRepositoriesAsync(itemId, repoIds))) return false;

        await ReloadAsync();
        return true;
    }

    private static bool SameRepositories(IReadOnlyList<string> one, IReadOnlyList<string> other) =>
        one.Count == other.Count && one.All(id => other.Contains(id, StringComparer.OrdinalIgnoreCase));

    private static int IndexOrLast(IReadOnlyList<string> order, string id)
    {
        for (var i = 0; i < order.Count; i++)
        {
            if (string.Equals(order[i], id, StringComparison.OrdinalIgnoreCase)) return i;
        }

        return order.Count;
    }

    /// <summary>"Up next", at most four, in the order triage will show them:
    /// the open rows after the item shown, then — the way a decision past the
    /// last row goes back to the first item still waiting — the open rows above
    /// it. A routed row stays in the slice but is never shown in triage.</summary>
    public IReadOnlyList<InboxItemDto> TriageUpNext
    {
        get
        {
            var rows = VisibleItems;
            var at = TriagePosition;

            var after = (at >= 0 ? rows.Skip(at + 1) : rows.Where(row => row.Id != SelectedItemId)).Where(IsOpen);
            var before = at >= 0 ? rows.Take(at).Where(IsOpen) : [];

            return [.. after.Concat(before).Take(UpNextCount)];
        }
    }

    internal const int UpNextCount = 4;

    /// <summary>What U would take back, in words — the item and what became of
    /// it — or null when the session has decided nothing yet.</summary>
    public InboxLatestDecision? LatestDecision => _undo.Latest is { } step ? Describe(step) : null;

    private InboxLatestDecision Describe(InboxUndoStep step)
    {
        if (step is InboxGroupUndoStep group)
        {
            return new InboxLatestDecision($"{InboxUndoHistory.Decisions(group).Count()} items", group.Label);
        }

        var item = ItemOf(step) is { } id ? Items.FirstOrDefault(candidate => candidate.Id == id) : null;
        var title = item is null ? "An item" : ItemTitle(item);

        var outcome = step switch
        {
            InboxRestoreUndoStep { Kind: InboxDecisionKind.MergeIntoTask } => "Merged into a task",
            InboxRestoreUndoStep { Label: ArchiveAsDuplicateLabel } => "Archived as a duplicate",
            InboxRestoreUndoStep => "Archived",
            InboxDeferUndoStep when item?.DeferredUntil is { } until =>
                $"Deferred until {until.ToString("d MMM", System.Globalization.CultureInfo.InvariantCulture)}",
            InboxDeferUndoStep => "Deferred",
            InboxMoveUndoStep => item?.ListId is { } listId ? FindList(listId)?.Name ?? "a list" : "Inbox",
            InboxRouteUndoStep { Kind: InboxDecisionKind.LinkToTask } => "Linked to a task",
            InboxRouteUndoStep { Kind: InboxDecisionKind.ToBrain, Label: SomedayLabel } => "Someday",
            InboxRouteUndoStep { Kind: InboxDecisionKind.ToBrain } => "Brain",
            InboxRouteUndoStep { Kind: InboxDecisionKind.ToEvent } => "Event",
            InboxRouteUndoStep { MadeDone: true } => "Done",
            InboxRouteUndoStep { Kind: InboxDecisionKind.MoveToBacklog, Label: WaitingForLabel } => "Waiting for",
            InboxRouteUndoStep => "Backlog",
            _ => step.Label,
        };

        return new InboxLatestDecision(title, outcome);
    }

    internal const string ArchiveAsDuplicateLabel = "Archive as duplicate";

    /// <summary>Reads the next row (<paramref name="delta"/> 1) or the previous
    /// one (-1), stopping at either end rather than wrapping — a reader who
    /// pressed past the last row has read them all, and landing back on the first
    /// would hide that. From an item that has just left the rows, next is the row
    /// now in its place and previous the one above it. In triage a routed row is
    /// stepped over, as if it were not there; with no open row left that way,
    /// the reader stays where they are.</summary>
    public void Step(int delta)
    {
        var order = VisibleItems;
        if (order.Count == 0 || delta == 0) return;

        var at = TriagePosition;
        var next = at >= 0
            ? at + delta
            : delta > 0 ? _lastPosition : _lastPosition - 1;

        if (!TriageMode)
        {
            SelectItem(order[Math.Clamp(next, 0, order.Count - 1)].Id);
            return;
        }

        if (at < 0) next = Math.Clamp(next, 0, order.Count - 1);

        var direction = Math.Sign(delta);
        for (var index = next; index >= 0 && index < order.Count; index += direction)
        {
            if (IsOpen(order[index]))
            {
                SelectItem(order[index].Id);
                return;
            }
        }

        // Nothing open that way. An item that has left the rows still needs a
        // successor, so take the nearest open row the other way.
        if (at < 0)
        {
            for (var index = next - direction; index >= 0 && index < order.Count; index -= direction)
            {
                if (IsOpen(order[index]))
                {
                    SelectItem(order[index].Id);
                    return;
                }
            }
        }
    }

    private void RememberPosition()
    {
        var at = TriagePosition;
        if (at >= 0) _lastPosition = at;
    }

    /// <summary>One decision on the selected item: the module's act, a reload,
    /// and in triage mode the step on to the next item.</summary>
    private async Task DecideAsync(Func<InboxItemDto, Task<Result>> act, Func<InboxItemDto, InboxUndoStep?> undo)
    {
        if (SelectedItem is not { } item || UndoRunning) return;

        var before = VisibleItems;
        RememberPosition();

        if (Report(await act(item))) return;

        if (undo(item) is { } step) _undo.Record(step);

        await ReloadAsync();
        if (TriageMode) AdvancePast(before, item.Id);
    }

    /// <summary>Selects what comes after <paramref name="decided"/> in the rows as
    /// they were before the decision — the first of them still on screen and
    /// still open, so neither an item that left the rows nor a routed one that
    /// stays in them is landed on. Past the last row it goes back
    /// to the first item still waiting for a decision, which is where a reader
    /// who skipped some with j left them; with none left, nothing is selected
    /// and the mode says the queue is done.</summary>
    private void AdvancePast(IReadOnlyList<InboxItemDto> before, Guid decided)
    {
        var now = VisibleItems;
        var open = now.Where(IsOpen).Select(item => item.Id).ToHashSet();
        var at = IndexOf(before, decided);

        Guid? next = null;
        for (var index = at + 1; at >= 0 && index < before.Count && next is null; index++)
        {
            if (open.Contains(before[index].Id)) next = before[index].Id;
        }

        next ??= now.FirstOrDefault(item => item.Id != decided && IsOpen(item))?.Id;

        SelectedItemId = next;
        RememberPosition();
        Changed?.Invoke();
    }

    // --- Taking a decision back ---------------------------------------------------
    //
    // Every decision above records its inverse as it lands, and U takes the
    // newest back (interaction-guidelines.md, "Undo and history"). The history
    // lives here, in the one object that outlives the pane's re-mounts, for the
    // life of the app; it is never written anywhere.

    private readonly InboxUndoHistory _undo = new();

    /// <summary>The toast an undo answers with — what it took back, or why it
    /// could not.</summary>
    public const string UndoResultTestId = "inbox-undo-result";

    /// <summary>Whether U has anything to take back.</summary>
    public bool CanUndo => _undo.CanUndo;

    /// <summary>An undo is in flight; another U waits for it.</summary>
    public bool UndoRunning { get; private set; }

    /// <summary>How many decisions of <paramref name="kind"/> this session made
    /// and kept — what the inbox-zero screen sums up.</summary>
    public int DecisionCount(InboxDecisionKind kind) => _undo.CountOf(kind);

    /// <summary>Every decision kind the session made and kept, with its count.</summary>
    public IReadOnlyDictionary<InboxDecisionKind, int> DecisionCounts => _undo.Counts;

    // --- Inbox zero -----------------------------------------------------------
    //
    // When the unfiled Inbox has nothing left waiting and this session decided
    // something, the columns give way to a summary of the session
    // (features.md#inbox-zero): what was decided, what comes back, and where
    // to go next. With no decision this session the first-use empty state
    // stays, because a summary of nothing would say nothing.

    /// <summary>How many coming-back rows the inbox-zero screen lists.</summary>
    public const int ComingBackLimit = 5;

    /// <summary>The decision kinds the summary counts, in its order, with the
    /// words under each number. "Link to task" is not one: it leaves the item
    /// where it was, so it is counted in the session's total and nowhere else.</summary>
    internal static readonly IReadOnlyList<(InboxDecisionKind Kind, string Label)> ZeroStatKinds =
    [
        (InboxDecisionKind.MoveToBacklog, "moved to backlog"),
        (InboxDecisionKind.MoveToList, "filed in lists"),
        (InboxDecisionKind.Defer, "deferred"),
        (InboxDecisionKind.Archive, "archived"),
        (InboxDecisionKind.MergeIntoTask, "merged"),
        (InboxDecisionKind.ToBrain, "kept in your Brain"),
        (InboxDecisionKind.ToEvent, "spotted as events"),
    ];

    /// <summary>Every decision this session made and kept, of every kind.</summary>
    public int SessionDecisionTotal => _undo.Counts.Values.Sum();

    /// <summary>Whether the inbox-zero screen takes the place of the rows and
    /// the detail: the unfiled Inbox is open, nothing in it is still waiting,
    /// and the session has decided something. Not while a route, a bulk act or
    /// a list's confirmation is under way — their panels live in the rows. Nor
    /// while the Brain's inbox area still holds notes: the inbox is only clear when
    /// both are (features.md#inbox-zero).</summary>
    public bool ShowsInboxZero =>
        Loaded
        && !DeferredSelected
        && SelectedListId is null
        && InboxCount == 0
        && BrainUnfiledCount == 0
        && SessionDecisionTotal > 0
        && !SelectionMode
        && !RoutingInFlight
        && RouteDraft is null
        && !ListRouteConfirmOpen;

    /// <summary>The session's count per decision kind, in the summary's order,
    /// a kind with no decisions left out.</summary>
    public IReadOnlyList<InboxZeroStat> ZeroStats =>
    [
        .. ZeroStatKinds
            .Select(stat => new InboxZeroStat(stat.Kind, stat.Label, _undo.CountOf(stat.Kind)))
            .Where(stat => stat.Count > 0)
    ];

    /// <summary>The deferred items with a review date, soonest first, at most
    /// <see cref="ComingBackLimit"/>. An undated deferral has no "when" to show.</summary>
    public IReadOnlyList<InboxItemDto> ComingBack =>
    [
        .. Items
            .Where(item => item.Status == InboxStatus.Deferred && item.DeferredUntil is not null)
            .OrderBy(item => item.DeferredUntil)
            .ThenByDescending(item => item.CapturedAt)
            .Take(ComingBackLimit)
    ];

    /// <summary>The list holding the most items still waiting, the first in the
    /// side menu's order on a tie; null when no list holds any.</summary>
    public (InboxListDto List, int Count)? BusiestList
    {
        get
        {
            (InboxListDto List, int Count)? busiest = null;
            foreach (var list in Lists)
            {
                var count = ListCount(list.Id);
                if (count > 0 && (busiest is null || count > busiest.Value.Count)) busiest = (list, count);
            }

            return busiest;
        }
    }

    /// <summary>When a deferred item comes back, said the way a person says it:
    /// today, tomorrow, the weekday within the week, else the date.</summary>
    public string ComesBackLabel(DateOnly until)
    {
        var today = DateOnly.FromDateTime(_clock.GetLocalNow().Date);
        var days = until.DayNumber - today.DayNumber;

        return days switch
        {
            <= 0 => "today",
            1 => "tomorrow",
            < 7 => until.ToString("dddd", System.Globalization.CultureInfo.InvariantCulture),
            _ => until.ToString("d MMM", System.Globalization.CultureInfo.InvariantCulture),
        };
    }

    /// <summary>The history itself, for tests that assert what a decision recorded.</summary>
    internal InboxUndoHistory UndoHistory => _undo;

    /// <summary>
    /// Takes the newest decision back through the module, reloads, and selects
    /// the item it brought back. Answers whether anything was taken back.
    /// <para>
    /// A refusal — the item changed since, or a route whose entry has started —
    /// is toasted in the module's own words and the step is dropped, so the next
    /// U reaches the decision before it. A way back that throws is the store
    /// failing, not a refusal: the decision still stands, so it keeps its place
    /// in the tally and goes back on top of the history for the next U to try
    /// again, and the failure is toasted rather than thrown out of the key. In a
    /// group, only the members that threw go back.
    /// </para>
    /// </summary>
    public async Task<bool> UndoLatestAsync()
    {
        if (RoutingInFlight) return false;

        if (_undo.TakeLatest() is not { } step)
        {
            _toasts?.Publish(ToastMessage.Info("Nothing to undo.", UndoResultTestId));
            return false;
        }

        UndoRunning = true;
        Changed?.Invoke();

        try
        {
            var decisions = InboxUndoHistory.Decisions(step).ToList();
            var undone = new List<InboxUndoStep>();
            var failed = new List<InboxUndoStep>();
            Error? refusal = null;
            var refused = 0;

            foreach (var decision in decisions)
            {
                Result result;
                try
                {
                    result = await InverseAsync(decision);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    failed.Add(decision);
                    continue;
                }

                if (result is Error inverseRefused)
                {
                    refusal ??= inverseRefused;
                    refused++;
                    continue;
                }

                if (result is Failure { Error: var firstInverseRefused })
                {
                    refusal ??= firstInverseRefused;
                    refused++;
                    continue;
                }

                undone.Add(decision);
            }

            _undo.Undone(undone);
            if (failed.Count > 0) _undo.PutBack(Remaining(step, decisions, failed));
            await ReloadAsync();

            // An undo taken while the pass is under review changes what it is
            // about: what came back and no proposal covers is left for the reader.
            _triagePassDraft?.Prune(Items, SliceItems);

            if (undone.Any(decision => decision is InboxRouteUndoStep { DeleteTasks: true })) RouteUndone?.Invoke();

            if (undone.Count > 0 && ItemOf(undone[^1]) is { } id && Items.Any(item => item.Id == id))
            {
                SelectedItemId = id;
                RememberPosition();
            }

            _toasts?.Publish(UndoToast(step, decisions.Count, undone.Count, failed.Count, refused, refusal));

            return undone.Count > 0;
        }
        finally
        {
            UndoRunning = false;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// The sentence an undo answers with. The refusal's reason comes first, in
    /// the module's words, then the failure, which the reader can act on by
    /// pressing U again. "The rest was undone" is said only when it is true —
    /// every other decision landed; when a refusal and a failure both stand,
    /// the toast counts what landed instead.
    /// </summary>
    private static ToastMessage UndoToast(InboxUndoStep step, int total, int undone, int failed, int refused, Error? refusal)
    {
        var label = step.Label.ToLowerInvariant();

        if (failed == 0 && refusal is null) return ToastMessage.Info($"Undid {label}.", UndoResultTestId);

        var sentences = new List<string>();
        if (refusal is { } error) sentences.Add(failed == 0 && undone == 0 ? error.Message : $"{error.Message}.");
        if (failed > 0) sentences.Add($"Couldn't undo {label} — try again.");

        if (undone > 0)
        {
            // "The rest" only when what did not land is the one thing named:
            // the failures alone, or a single refusal alone.
            var restLanded = refused == 0 || (failed == 0 && refused == 1);
            sentences.Add(restLanded ? "The rest was undone." : $"{undone} of {total} {(undone == 1 ? "was" : "were")} undone.");
        }

        return ToastMessage.Error(string.Join(' ', sentences), UndoResultTestId);
    }

    /// <summary>What goes back on the history after some of a step's decisions
    /// threw: the step itself when all of them did, the one decision when one
    /// did, else a group of those that did under the gesture's kind and label.</summary>
    private static InboxUndoStep Remaining(InboxUndoStep step, List<InboxUndoStep> decisions, List<InboxUndoStep> failed) =>
        failed.Count == decisions.Count ? step
        : failed.Count == 1 ? failed[0]
        : new InboxGroupUndoStep(step.Kind, step.Label, failed);

    /// <summary>The module's way back for one decision, and what the decision
    /// cleared or wrote on the way put back — the repositories a route wrote
    /// just before it went, and the deferral it cleared: the module's way back
    /// ends unprocessed, and the item is to be as it was.</summary>
    private async Task<Result> InverseAsync(InboxUndoStep step)
    {
        var result = await ModuleInverseAsync(step);

        if (result is Error or Failure || ItemOf(step) is not { } id) return result;

        // The decision itself is taken back by now; repositories or a deferral
        // that will not go back on — refused or thrown — are said, but the undo
        // still counts as done.
        if (step is InboxRouteUndoStep { PreviousRepoIds: { } previous }
            && Items.FirstOrDefault(item => item.Id == id)?.RepoIds is var current
            && (current is null || !SameRepositories(previous, current)))
        {
            try
            {
                Report(await _inbox.AssignRepositoriesAsync(id, previous));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _toasts?.Publish(ToastMessage.Error("Couldn't put the item's repositories back. The undo itself went through.", ErrorTestId));
            }
        }

        var deferred = step switch
        {
            InboxRestoreUndoStep restore => restore.Deferred,
            InboxRouteUndoStep route => route.Deferred,
            _ => null,
        };

        if (deferred is not null)
        {
            // A throw here must not reach the caller, which would keep a
            // decision that has already been taken back.
            try
            {
                Report(await _inbox.DeferAsync(id, deferred.Until));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _toasts?.Publish(ToastMessage.Error("Couldn't defer the item again. The undo itself went through.", ErrorTestId));
            }
        }

        return result;
    }

    private static InboxDeferral? DeferralOf(InboxItemDto item) =>
        item.Status == InboxStatus.Deferred ? new InboxDeferral(item.DeferredUntil) : null;

    private static InboxDeferral? DeferralOf(IReadOnlyList<InboxItemDto> items, Guid id) =>
        items.FirstOrDefault(item => item.Id == id) is { } item ? DeferralOf(item) : null;

    private Task<Result> ModuleInverseAsync(InboxUndoStep step) => step switch
    {
        InboxRestoreUndoStep restore => _inbox.RestoreAsync(restore.ItemId),
        InboxDeferUndoStep { WasDeferred: true } defer => _inbox.DeferAsync(defer.ItemId, defer.PreviousUntil),
        InboxDeferUndoStep defer => _inbox.ResurfaceAsync(defer.ItemId),
        InboxMoveUndoStep move => _inbox.MoveToListAsync(move.ItemId, move.PreviousListId),
        InboxRouteUndoStep { MadeDone: true } doneNow => _inbox.ReturnDoneNowToInboxAsync(doneNow.ItemId),
        InboxRouteUndoStep { TakeBackPlan: true } plan => _inbox.ReturnPlanToInboxAsync(plan.ItemId),
        InboxRouteUndoStep route => _inbox.ReturnToInboxAsync(route.ItemId, route.DeleteTasks),
        _ => throw new InvalidOperationException($"No way back for {step.GetType().Name}."),
    };

    private static Guid? ItemOf(InboxUndoStep step) => step switch
    {
        InboxRestoreUndoStep restore => restore.ItemId,
        InboxDeferUndoStep defer => defer.ItemId,
        InboxMoveUndoStep move => move.ItemId,
        InboxRouteUndoStep route => route.ItemId,
        _ => null,
    };

    /// <summary>Records one gesture over several items as one step — or as the
    /// single step it is when it changed one item, and nothing when it changed none.</summary>
    private void RecordGroup(InboxDecisionKind kind, string label, IReadOnlyList<InboxUndoStep> steps)
    {
        switch (steps.Count)
        {
            case 0:
                return;
            case 1:
                _undo.Record(steps[0]);
                return;
            default:
                _undo.Record(new InboxGroupUndoStep(kind, label, steps));
                return;
        }
    }

    // --- Picking several items -------------------------------------------------
    //
    // A set beside SelectedItemId rather than an extension of it, on the terms
    // TasksDesktopState sets for its own: SelectedItemId is "which item am I
    // reading" and drives the detail, this is "which items am I about to act on"
    // and drives the bar. Held here rather than in the list component because
    // the shell re-mounts the pane when it moves slots, and a selection held in
    // the component would drop with it.
    //
    // Mode and selection are one state, enforced both ways as Tasks enforces it:
    // leaving the mode empties the selection, and a pick turns the mode on.

    private readonly HashSet<Guid> _selection = [];

    /// <summary>The last box pressed, and so where a Shift press measures its
    /// range from.</summary>
    private Guid? _selectionAnchor;

    /// <summary>Whether the rows carry a box, because the reader asked for them.</summary>
    public bool SelectionMode { get; private set; }

    public IReadOnlyCollection<Guid> SelectedIds => _selection;

    public int SelectionCount => _selection.Count;

    public bool IsPicked(Guid id) => _selection.Contains(id);

    /// <summary>The picked items in the order the list draws them, and a
    /// snapshot: a bulk act reloads, and the reload prunes the live set.</summary>
    public IReadOnlyList<InboxItemDto> SelectedItems =>
        [.. VisibleItems.Where(item => _selection.Contains(item.Id))];

    /// <summary>A bulk act is in flight; the bar's acts wait, because a second
    /// press would run the batch again over whatever the first left.</summary>
    public bool BulkRunning { get; private set; }

    /// <summary>A route of any kind is in flight — one item, a drafted plan, or
    /// an act across the selection, a batch route among them. Each waits for
    /// the others: two routes at once could send one item to the backlog twice.</summary>
    public bool RoutingInFlight => RouteRunning || PlanRunning || BulkRunning || UndoRunning;

    /// <summary>Turns the boxes on, or off and empty.</summary>
    public void SetSelectionMode(bool on)
    {
        if (SelectionMode == on) return;

        SelectionMode = on;
        if (!on) ForgetSelection();

        Changed?.Invoke();
    }

    /// <summary>
    /// A row's box pressed. Plain, it is that row; with Shift and an anchor still
    /// in view, every row from the anchor to this one takes the state this box
    /// now reads as — a state rather than a flip, so the run comes out uniform.
    /// The anchor moves either way: extending twice means "from where I just got
    /// to". The same gesture <c>TaskListView</c> gives the Tasks list.
    /// </summary>
    public void TogglePicked(Guid id, bool picked, bool range)
    {
        var order = VisibleItems;
        var pressed = IndexOf(order, id);
        if (pressed < 0) return;

        var anchor = range && _selectionAnchor is { } previous ? IndexOf(order, previous) : -1;

        if (anchor >= 0)
        {
            for (var index = Math.Min(anchor, pressed); index <= Math.Max(anchor, pressed); index++)
            {
                if (picked) _selection.Add(order[index].Id);
                else _selection.Remove(order[index].Id);
            }
        }
        else if (picked)
        {
            _selection.Add(id);
        }
        else
        {
            _selection.Remove(id);
        }

        _selectionAnchor = id;
        if (_selection.Count > 0) SelectionMode = true;

        Changed?.Invoke();
    }

    /// <summary>Takes every row in view, or gives them all back. In view rather
    /// than in the slice: "select all" under a kind filter means what is shown,
    /// which is also what the bar's count is counting.</summary>
    public void SetSelectAllVisible(bool picked)
    {
        _selection.Clear();

        if (picked)
        {
            foreach (var item in VisibleItems) _selection.Add(item.Id);
            SelectionMode = true;
        }

        Changed?.Invoke();
    }

    /// <summary>Puts the whole thing down: the picked items and the boxes.</summary>
    public void ClearSelection()
    {
        SelectionMode = false;
        ForgetSelection();
        Changed?.Invoke();
    }

    /// <summary>Archives every picked item. A routed item is refused by the
    /// command and named, rather than quietly skipped.</summary>
    public Task<InboxBulkOutcome> BulkArchiveAsync() =>
        RunBulkAsync(
            "archived",
            refuse: _ => null,
            alreadyThere: item => item.Status == InboxStatus.Archived,
            apply: items => _inbox.ArchiveAsync(Ids(items)),
            undo: item => new InboxRestoreUndoStep(InboxDecisionKind.Archive, "Archive", item.Id, DeferralOf(item)));

    /// <summary>Deletes every picked item for good — the bar asks first. Nothing
    /// is already there: an item on screen has not been deleted.</summary>
    public Task<InboxBulkOutcome> BulkDeleteAsync() =>
        RunBulkAsync(
            "deleted",
            refuse: _ => null,
            alreadyThere: _ => false,
            apply: items => _inbox.DeleteAsync(Ids(items)));

    /// <summary>Files every picked item in one list, or back in the unfiled
    /// inbox with null. They leave the slice, and the selection with it.</summary>
    public Task<InboxBulkOutcome> BulkMoveToListAsync(Guid? listId)
    {
        var name = listId is { } id ? FindList(id)?.Name ?? "the list" : "Inbox";

        return RunBulkAsync(
            $"moved to {name}",
            refuse: _ => null,
            alreadyThere: item => item.ListId == listId,
            apply: items => _inbox.MoveToListAsync(Ids(items), listId),
            undo: item => new InboxMoveUndoStep("Move to list", item.Id, item.ListId));
    }

    /// <summary>
    /// Adds tags to every picked item, keeping each item's own. Union rather
    /// than replace, for the reason Tasks gives: a bulk tag change that wrote the
    /// picked set would take every other tag off every item. So each item's
    /// target set is worked out here, from its own tags, and the batch hands the
    /// command one set per item.
    /// </summary>
    public Task<InboxBulkOutcome> BulkAddTagsAsync(IEnumerable<string> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);

        var added = tags
            .Where(tag => !string.IsNullOrWhiteSpace(tag))
            .Select(tag => tag.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (added.Count == 0) return Task.FromResult(InboxBulkOutcome.Nothing);

        return RunBulkAsync(
            $"tagged {string.Join(", ", added)}",
            refuse: RefuseDecided,
            alreadyThere: item => added.All(tag => HasTag(item, tag)),
            apply: items => _inbox.SetTagsAsync(items.ToDictionary(
                item => item.Id,
                item => (IReadOnlyList<string>)[.. TagNames(item).Concat(added).Distinct(StringComparer.OrdinalIgnoreCase)])));
    }

    /// <summary>Takes one tag off every picked item, leaving the rest. An item
    /// that never had it is unchanged rather than rewritten.</summary>
    public Task<InboxBulkOutcome> BulkRemoveTagAsync(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return Task.FromResult(InboxBulkOutcome.Nothing);

        var removed = tag.Trim();

        return RunBulkAsync(
            $"no longer tagged {removed}",
            refuse: RefuseDecided,
            alreadyThere: item => !HasTag(item, removed),
            apply: items => _inbox.SetTagsAsync(items.ToDictionary(
                item => item.Id,
                item => (IReadOnlyList<string>)[.. TagNames(item).Where(name => !string.Equals(name, removed, StringComparison.OrdinalIgnoreCase))])));
    }

    /// <summary>Points every picked item at these repositories, replacing what
    /// each targeted before — "these all belong here now". Set-only, as in
    /// Tasks: an empty pick is a reader who has not chosen yet, not one asking
    /// to untarget the lot.</summary>
    public Task<InboxBulkOutcome> BulkAssignRepositoriesAsync(IReadOnlyList<string> repoIds)
    {
        ArgumentNullException.ThrowIfNull(repoIds);

        var chosen = repoIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (chosen.Count == 0) return Task.FromResult(InboxBulkOutcome.Nothing);

        return RunBulkAsync(
            $"pointed at {string.Join(", ", chosen.Select(RepositoryAlias))}",
            refuse: RefuseDecided,
            alreadyThere: item => item.RepoIds.Count == chosen.Count
                && chosen.All(id => item.RepoIds.Contains(id, StringComparer.OrdinalIgnoreCase)),
            apply: items => _inbox.AssignRepositoriesAsync(Ids(items), chosen));
    }

    /// <summary>The open list's items still open to a decision — what "Move
    /// list to backlog" would route. Empty for the unfiled inbox and the
    /// Deferred slice, which are not lists.</summary>
    public IReadOnlyList<InboxItemDto> ListOpenItems =>
        SelectedListId is null || DeferredSelected ? [] : [.. SliceItems.Where(IsOpen)];

    /// <summary>How many of the open list's items are deferred. They stay in the
    /// list when it is routed — put aside is not decided — and the confirm says
    /// so. Counted from every item, since the list's slice leaves them out.</summary>
    public int ListDeferredCount =>
        SelectedListId is { } listId && !DeferredSelected
            ? Items.Count(item => item.ListId == listId && item.Status == InboxStatus.Deferred)
            : 0;

    /// <summary>Routes the open list's open items to the backlog as one batch,
    /// tagged after the list. The list stays; what it held leaves it for the
    /// backlog, and a routed row stays on screen marked, as a single route's does.</summary>
    public Task<InboxBulkOutcome> RouteListToBacklogAsync()
    {
        ListRouteConfirmOpen = false;

        return SelectedListId is { } listId && !DeferredSelected
            ? RouteBatchAsync(ListOpenItems, listId)
            : Task.FromResult(InboxBulkOutcome.Nothing);
    }

    /// <summary>Whether the list's plain "Move this list to the backlog?"
    /// confirm is open — the question a list of one is asked, since it has
    /// nothing to order. Held here rather than in the list component because
    /// the panel's path can end in it too.</summary>
    public bool ListRouteConfirmOpen { get; private set; }

    /// <summary>Move list to backlog: the panel for two or more open items,
    /// the plain confirm for one. A list route always asks first.</summary>
    public Task<InboxBulkOutcome> AskListRouteAsync()
    {
        if (ListOpenItems.Count > 1) return BeginListRouteAsync();

        OpenListRouteConfirm();
        return Task.FromResult(InboxBulkOutcome.Nothing);
    }

    /// <summary>Cancel on the list's confirm: nothing is routed.</summary>
    public void CancelListRouteConfirm()
    {
        if (!ListRouteConfirmOpen) return;

        ListRouteConfirmOpen = false;
        Changed?.Invoke();
    }

    private void OpenListRouteConfirm()
    {
        if (SelectedListId is null || DeferredSelected || ListOpenItems.Count == 0) return;

        ListRouteConfirmOpen = true;
        Changed?.Invoke();
    }

    // --- Before you route -------------------------------------------------------
    //
    // A batch of two or more items is decided in a panel before it goes: the
    // order, the dependencies the module can see between the items and on the
    // backlog, a repository per item, the shared tag, the count. One item has
    // nothing to order and keeps the act it always had.

    /// <summary>The batch the "Before you route" panel is showing, or null when
    /// the panel is closed.</summary>
    public InboxRouteDraft? RouteDraft { get; private set; }

    /// <summary>The bulk bar's Move to backlog: the panel for two or more
    /// routable items, the route itself for one.</summary>
    public Task<InboxBulkOutcome> BeginBulkRouteAsync() => BeginRouteAsync(SelectedItems, listId: null);

    /// <summary>Move list to backlog: the panel for the open list's items. The
    /// list's own confirm asks about a list of one, so this is only reached with
    /// two or more.</summary>
    public Task<InboxBulkOutcome> BeginListRouteAsync() =>
        SelectedListId is { } listId && !DeferredSelected
            ? BeginRouteAsync(ListOpenItems, listId)
            : Task.FromResult(InboxBulkOutcome.Nothing);

    /// <summary>
    /// Asks the module what the batch would do and opens the panel on its
    /// answer. Fewer than two routable items — here, or in the module's answer
    /// — is a batch with nothing to decide, so it routes at once as it always
    /// did. The ask counts as a route in flight, so a second press while it is
    /// out opens nothing twice. A <paramref name="planTitle"/> names the tag
    /// ahead of the list, on the panel and on a route that goes at once.
    /// </summary>
    private async Task<InboxBulkOutcome> BeginRouteAsync(IReadOnlyList<InboxItemDto> picked, Guid? listId, string? planTitle = null)
    {
        if (picked.Count == 0 || RoutingInFlight || RouteDraft is not null) return InboxBulkOutcome.Nothing;

        var pending = picked.Where(item => RefuseDecided(item) is null).ToList();
        if (pending.Count < 2) return await RouteOneOrAskAsync(picked, listId, planTitle);

        InboxBatchProposalDto proposal;

        BulkRunning = true;
        Changed?.Invoke();

        try
        {
            var result = await _inbox.ProposeBatchAsync(Ids(pending), listId, planTitle);
            if (Report(result, out var proposed, BulkResultTestId))
            {
                // The list went while the pane was open; the reload takes the
                // pane off it.
                await ReloadAsync();
                return InboxBulkOutcome.Nothing;
            }

            proposal = proposed;
        }
        finally
        {
            BulkRunning = false;
            Changed?.Invoke();
        }

        if (proposal.Items.Count < 2)
        {
            // The module sees fewer to route than the pane did: something was
            // decided since the pane last looked. Read again first, so what
            // follows counts what is really there.
            await ReloadAsync();
            return await RouteOneOrAskAsync(picked, listId, planTitle);
        }

        RouteDraft = new InboxRouteDraft(proposal, listId, picked);
        Changed?.Invoke();
        return InboxBulkOutcome.Nothing;
    }

    /// <summary>A batch with nothing to order. A selection of one routes on
    /// the press, as it always did; a list never routes unasked, so it gets
    /// the list's plain confirm.</summary>
    private async Task<InboxBulkOutcome> RouteOneOrAskAsync(IReadOnlyList<InboxItemDto> picked, Guid? listId, string? planTitle = null)
    {
        if (listId is null) return await RouteBatchAsync(picked, listId, planTitle: planTitle);

        OpenListRouteConfirm();
        return InboxBulkOutcome.Nothing;
    }

    /// <summary>Cancel on the panel: it closes, and nothing is routed or changed.</summary>
    public void CancelRoute()
    {
        if (RouteDraft is null) return;

        RouteDraft = null;
        Changed?.Invoke();
    }

    /// <summary>
    /// "Ask the AI to order" on the panel: the drafter's reading of the batch,
    /// added to the panel as dependencies the person keeps or turns off. Asked
    /// only on the press — every ask is a model call — and refused up front
    /// when the drafter is unavailable, as the button is. The repositories sent
    /// are the panel's current choices, the only ones the answer may name. An
    /// answer that lands after the panel was closed, or replaced, is dropped.
    /// </summary>
    public async Task InferRouteOrderAsync()
    {
        if (RouteDraft is not { Inferring: false } draft || RoutingInFlight || !PlanDrafterAvailability.Available) return;

        draft.Inferring = true;
        Changed?.Invoke();

        try
        {
            var result = await _inbox.InferBatchOrderAsync(
                [.. draft.Proposal.Items.Select(item => item.Id)],
                draft.PlanTag,
                draft.Choices().Repositories);

            if (!ReferenceEquals(RouteDraft, draft)) return;

            var refused = result switch
            {
                Ok<IReadOnlyList<ProposedDependency>>(var inferred) => Added(inferred),
                Error error => error.Message,
                Failure { Error: var error } => error.Message,
            };
            if (refused is not null) draft.InferenceRefused(refused);
        }
        finally
        {
            draft.Inferring = false;
            Changed?.Invoke();
        }

        // Null, as nothing was refused.
        string? Added(IReadOnlyList<ProposedDependency> inferred)
        {
            draft.AddInferred(inferred);
            return null;
        }
    }

    /// <summary>Confirm on the panel: routes the batch as one import with the
    /// choices made — the tag the panel showed, the repositories, the
    /// dependencies left on. Refused while a loop is on, as the panel's Confirm
    /// is, so a keyboard reaching this anyway routes nothing.</summary>
    public async Task<InboxBulkOutcome> ConfirmRouteAsync()
    {
        if (RouteDraft is not { CanConfirm: true } draft || RoutingInFlight) return InboxBulkOutcome.Nothing;

        RouteDraft = null;

        return await RouteBatchAsync(draft.Picked, draft.ListId, draft.Choices());
    }

    /// <summary>
    /// One batch route, end to end — <see cref="RunBulkAsync"/>'s shape with the
    /// one difference a batch has: the module answers once, for the lot, and
    /// either routed every item sent or none of them. So there is no "already
    /// there" to skip, the sentence names the plan the batch became, and the shell
    /// hears of it once.
    /// </summary>
    private async Task<InboxBulkOutcome> RouteBatchAsync(
        IReadOnlyList<InboxItemDto> picked,
        Guid? listId,
        InboxBatchRouteChoicesDto? choices = null,
        string? planTitle = null)
    {
        if (picked.Count == 0 || RoutingInFlight) return InboxBulkOutcome.Nothing;

        var refused = new Dictionary<Guid, Error>();
        var pending = new List<InboxItemDto>();

        foreach (var item in picked)
        {
            if (RefuseDecided(item) is { } error) refused[item.Id] = error;
            else pending.Add(item);
        }

        // A batch that takes the item being read in triage — the plan card's —
        // is a decision on it, so triage moves on as it does after any other.
        var before = VisibleItems;
        var reading = SelectedItemId;

        BulkRunning = true;
        Changed?.Invoke();

        try
        {
            InboxBatchRoutedDto? batch = null;

            if (pending.Count > 0)
            {
                var result = await _inbox.RouteToBacklogAsync(Ids(pending), listId, choices, planTitle);
                if (Report(result, out var routedBatch, BulkResultTestId))
                {
                    // The list went while the dialog was open; the reload takes
                    // the pane off it.
                    await ReloadAsync();
                    return InboxBulkOutcome.Nothing;
                }

                batch = routedBatch;
                foreach (var failure in batch.Failed) refused[failure.Id] = failure.Error;

                RecordGroup(
                    InboxDecisionKind.MoveToBacklog,
                    "Move to backlog",
                    [
                        .. batch.Routed.Select(routed => (InboxUndoStep)new InboxRouteUndoStep(
                            InboxDecisionKind.MoveToBacklog, "Move to backlog", routed.InboxItemId, DeleteTasks: true, DeferralOf(pending, routed.InboxItemId))),
                        .. batch.Archived.Select(archived => (InboxUndoStep)new InboxRestoreUndoStep(
                            InboxDecisionKind.Archive, ArchiveAsDuplicateLabel, archived, DeferralOf(pending, archived))),
                    ]);
            }

            var failures = picked
                .Where(item => refused.ContainsKey(item.Id))
                .Select(item => new InboxBulkFailure(item.Id, ItemTitle(item), refused[item.Id]))
                .ToList();

            var outcome = new InboxBulkOutcome(batch?.Routed.Count ?? 0, 0, failures);

            await ReloadAsync();

            if (TriageMode
                && reading is { } read
                && batch is not null
                && (batch.Routed.Any(routed => routed.InboxItemId == read) || batch.Archived.Contains(read)))
            {
                AdvancePast(before, read);
            }

            var message = BatchRouteMessage(outcome, batch?.PlanTag);
            _toasts?.Publish(failures.Count > 0
                ? ToastMessage.Warning(message, BulkResultTestId)
                : ToastMessage.Info(message, BulkResultTestId));

            if (batch is { Routed.Count: > 0 }) BatchRouted?.Invoke(batch);

            return outcome;
        }
        finally
        {
            BulkRunning = false;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// What a batch route did. Landed, it is the bulk sentence with the plan the
    /// batch became. Refused by Tasks, every item sent carries the same refusal,
    /// and naming it once per item would bury the one thing to know — nothing
    /// moved — under repeats; so the refusal is the sentence, said once, and only
    /// the items refused before anything was sent are named after it.
    /// </summary>
    internal static string BatchRouteMessage(InboxBulkOutcome outcome, string? planTag)
    {
        if (!outcome.Failures.Any(failure => failure.Error.Code == InboxErrors.BatchRefusedCode))
        {
            return BulkMessage(outcome, $"moved to the backlog as {planTag}");
        }

        var refusal = outcome.Failures.First(failure => failure.Error.Code == InboxErrors.BatchRefusedCode).Error;
        var named = outcome.Failures
            .Where(failure => failure.Error.Code != InboxErrors.BatchRefusedCode)
            .Select(failure => $"\"{failure.Title}\": {failure.Error.Message}")
            .ToList();

        return named.Count == 0
            ? refusal.Message
            : $"{refusal.Message} Not sent either — {string.Join(" ", named)}";
    }

    /// <summary>The tags every picked item's union offers to take off: each tag
    /// carried by at least one picked item, once.</summary>
    public IReadOnlyList<string> SelectedTags =>
        [.. SelectedItems
            .SelectMany(TagNames)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// One bulk act, end to end: sort the picked items into refused up front,
    /// already there, and to be written; hand the last to the module's batch;
    /// fold its refusals in; reload; and say what happened.
    /// <para>
    /// An item already at the value is not written, the skip-if-unchanged
    /// the Tasks pane's bulk edit does: a save per item where nothing moved overstates the
    /// count. An item refused — here or by its command — is named in the
    /// sentence, so a batch that only partly landed never reads as a success.
    /// </para>
    /// </summary>
    private async Task<InboxBulkOutcome> RunBulkAsync(
        string did,
        Func<InboxItemDto, Error?> refuse,
        Func<InboxItemDto, bool> alreadyThere,
        Func<IReadOnlyList<InboxItemDto>, Task<InboxBatchResultDto>> apply,
        Func<InboxItemDto, InboxUndoStep>? undo = null)
    {
        var picked = SelectedItems;
        if (picked.Count == 0 || BulkRunning || UndoRunning) return InboxBulkOutcome.Nothing;

        var refused = new Dictionary<Guid, Error>();
        var unchanged = 0;
        var pending = new List<InboxItemDto>();

        foreach (var item in picked)
        {
            if (refuse(item) is { } error) refused[item.Id] = error;
            else if (alreadyThere(item)) unchanged++;
            else pending.Add(item);
        }

        BulkRunning = true;
        Changed?.Invoke();

        try
        {
            var result = pending.Count == 0 ? InboxBatchResultDto.Nothing : await apply(pending);

            foreach (var failure in result.Failed) refused[failure.Id] = failure.Error;

            if (undo is not null)
            {
                var landed = pending.Where(item => result.Changed.Contains(item.Id)).Select(undo).ToList();
                if (landed.Count > 0) RecordGroup(landed[0].Kind, landed[0].Label, landed);
            }

            var failures = picked
                .Where(item => refused.ContainsKey(item.Id))
                .Select(item => new InboxBulkFailure(item.Id, ItemTitle(item), refused[item.Id]))
                .ToList();

            var outcome = new InboxBulkOutcome(result.Changed.Count, unchanged, failures);

            await ReloadAsync();

            var message = BulkMessage(outcome, did);
            _toasts?.Publish(failures.Count > 0
                ? ToastMessage.Warning(message, BulkResultTestId)
                : ToastMessage.Info(message, BulkResultTestId));

            return outcome;
        }
        finally
        {
            BulkRunning = false;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// What a bulk act did, in one sentence and then the names. The count of
    /// what landed leads, so it never goes missing behind a refusal; every item
    /// refused follows by title with its own reason, because "2 could not be
    /// saved" leaves the reader hunting for which two.
    /// </summary>
    internal static string BulkMessage(InboxBulkOutcome outcome, string did)
    {
        var clauses = new List<string>
        {
            outcome.Changed > 0 ? $"{Counted(outcome.Changed, "item", "items")} {did}" : "No items changed"
        };

        if (outcome.Unchanged > 0) clauses.Add($"{outcome.Unchanged} already up to date");

        var sentence = string.Join(", ", clauses) + ".";

        if (outcome.Failures.Count == 0) return sentence;

        var named = outcome.Failures.Select(failure => $"\"{failure.Title}\": {failure.Error.Message}");

        return $"{sentence} Not changed — {string.Join(" ", named)}";
    }

    private static Error? RefuseDecided(InboxItemDto item) => IsOpen(item) ? null : InboxErrors.ItemAlreadyDecided;

    private static IEnumerable<string> TagNames(InboxItemDto item) => item.Tags.Select(tag => tag.Name);

    private static bool HasTag(InboxItemDto item, string tag) =>
        item.Tags.Any(existing => string.Equals(existing.Name, tag, StringComparison.OrdinalIgnoreCase));

    private static IReadOnlyList<Guid> Ids(IReadOnlyList<InboxItemDto> items) => [.. items.Select(item => item.Id)];

    private static string ItemTitle(InboxItemDto item) =>
        string.IsNullOrWhiteSpace(item.Title) ? "Untitled" : item.Title;

    private static int IndexOf(IReadOnlyList<InboxItemDto> items, Guid id)
    {
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].Id == id) return i;
        }

        return -1;
    }

    /// <summary>Drops every pick that is no longer on screen — archived, moved
    /// away, filtered out — and keeps the rest. What a refresh does to the
    /// selection: it survives, less what left.</summary>
    private void PruneSelection()
    {
        if (_selection.Count == 0 && _selectionAnchor is null) return;

        var visible = VisibleItems.Select(item => item.Id).ToHashSet();

        _selection.IntersectWith(visible);
        if (_selectionAnchor is { } anchor && !visible.Contains(anchor)) _selectionAnchor = null;
    }

    /// <summary>Empties the picks without leaving the mode: the slice changed,
    /// and a pick made in another slice is not one the reader can see.</summary>
    private void ForgetSelection()
    {
        _selection.Clear();
        _selectionAnchor = null;
    }

    // --- Lists and groups ------------------------------------------------------

    /// <summary>Makes a list and opens its name for typing. Born with a
    /// numbered placeholder rather than an empty name, because the module
    /// refuses an empty one and a list that could not be created could not be
    /// renamed either.</summary>
    public async Task CreateListAsync(Guid? groupId)
    {
        var name = UniqueName(NewListName, Lists.Where(list => list.GroupId == groupId).Select(list => list.Name));

        var created = await _inbox.CreateListAsync(name, groupId);
        if (Report(created, out var list)) return;

        if (groupId is { } group) _collapsedGroups.Remove(group);

        ForgetSelection();
        SelectedListId = list.Id;
        DeferredSelected = false;
        SelectedItemId = null;
        _kindFilter.Clear();
        EditingId = ListNavId(list.Id);
        await ReloadAsync();
    }

    public async Task CreateGroupAsync()
    {
        var name = UniqueName(NewGroupName, Groups.Select(group => group.Name));

        var created = await _inbox.CreateGroupAsync(name);
        if (Report(created, out var group)) return;

        EditingId = GroupNavId(group.Id);
        await ReloadAsync();
    }

    /// <summary>Opens the rename field on a side-menu row. The inbox row has no
    /// name to change, so asking on it does nothing.</summary>
    public void BeginRename(string navId)
    {
        if (!RowExists(navId)) return;

        EditingId = navId;
        Changed?.Invoke();
    }

    public void CancelRename()
    {
        if (EditingId is null) return;

        EditingId = null;
        Changed?.Invoke();
    }

    /// <summary>Applies a settled rename. On a refusal — a duplicate, say — the
    /// field stays open with the reason on a toast, so the reader can try
    /// another name rather than start over.</summary>
    public async Task CommitRenameAsync(string navId, string name)
    {
        Result result;

        if (TryParseListId(navId, out var listId))
        {
            result = await _inbox.RenameListAsync(listId, name);
        }
        else if (TryParseGroupId(navId, out var groupId))
        {
            result = await _inbox.RenameGroupAsync(groupId, name);
        }
        else
        {
            return;
        }

        if (Report(result)) return;

        EditingId = null;
        await ReloadAsync();
    }

    /// <summary>Deletes a list; its items return to the inbox. Confirmation is
    /// the pane's business — this is the act after the question.</summary>
    public async Task DeleteListAsync(Guid listId)
    {
        if (Report(await _inbox.DeleteListAsync(listId))) return;

        await ReloadAsync();
    }

    public async Task MoveListToGroupAsync(Guid listId, Guid? groupId)
    {
        if (Report(await _inbox.MoveListToGroupAsync(listId, groupId))) return;

        if (groupId is { } group) _collapsedGroups.Remove(group);

        await ReloadAsync();
    }

    /// <summary>Dissolves a group; its lists move to the top level.</summary>
    public async Task UngroupAsync(Guid groupId)
    {
        if (Report(await _inbox.UngroupAsync(groupId))) return;

        _collapsedGroups.Remove(groupId);
        await ReloadAsync();
    }

    // --- Side-menu ids -------------------------------------------------------

    /// <summary>The side menu addresses lists and groups by one string id, so
    /// the two are prefixed to keep a list and a group with the same guid — which
    /// cannot happen, and is guarded against anyway — apart.</summary>
    public static string ListNavId(Guid listId) => ListPrefix + listId.ToString("D");

    public static string GroupNavId(Guid groupId) => GroupPrefix + groupId.ToString("D");

    public static bool TryParseListId(string? navId, out Guid listId) => TryParse(navId, ListPrefix, out listId);

    public static bool TryParseGroupId(string? navId, out Guid groupId) => TryParse(navId, GroupPrefix, out groupId);

    /// <summary>The relative age, pure so a test can pin the wording.</summary>
    internal static string Age(DateTimeOffset at, DateTimeOffset now)
    {
        var elapsed = now - at;

        if (elapsed < TimeSpan.FromMinutes(1)) return "just now";
        if (elapsed < TimeSpan.FromHours(1)) return $"{(int)elapsed.TotalMinutes}m ago";
        if (elapsed < TimeSpan.FromDays(1)) return $"{(int)elapsed.TotalHours}h ago";
        if (elapsed < TimeSpan.FromDays(30)) return $"{(int)elapsed.TotalDays}d ago";

        return at.ToLocalTime().ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>"1 entry", "3 entries".</summary>
    internal static string Counted(int count, string singular, string plural) =>
        count == 1 ? $"1 {singular}" : $"{count} {plural}";

    // --- Internals -------------------------------------------------------------

    /// <summary>Still open to a decision: unprocessed or deferred. A deferred
    /// item can still be tagged, filed, archived or routed.</summary>
    internal static bool IsOpen(InboxItemDto item) => item.Status is InboxStatus.Unprocessed or InboxStatus.Deferred;

    /// <summary>Still in the queue: not routed, not archived, not put aside.</summary>
    private static bool IsWaiting(InboxItemDto item) =>
        item.Routing is null && item.Status is InboxStatus.Unprocessed or InboxStatus.Triaged;

    private static int KindOrder(string slug)
    {
        for (var i = 0; i < CaptureKinds.All.Count; i++)
        {
            if (string.Equals(CaptureKinds.All[i], slug, StringComparison.OrdinalIgnoreCase)) return i;
        }

        return CaptureKinds.All.Count;
    }

    private bool RowExists(string navId) =>
        (TryParseListId(navId, out var listId) && FindList(listId) is not null)
        || (TryParseGroupId(navId, out var groupId) && FindGroup(groupId) is not null);

    private static bool TryParse(string? navId, string prefix, out Guid id)
    {
        id = Guid.Empty;

        return navId is not null
            && navId.StartsWith(prefix, StringComparison.Ordinal)
            && Guid.TryParseExact(navId.AsSpan(prefix.Length), "D", out id);
    }

    /// <summary>The base name, or the base name with the first number that is
    /// not already taken beside it — compared the way the module compares.</summary>
    private static string UniqueName(string baseName, IEnumerable<string> taken)
    {
        var names = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase);
        if (!names.Contains(baseName)) return baseName;

        for (var suffix = 2; ; suffix++)
        {
            var candidate = $"{baseName} {suffix}";
            if (!names.Contains(candidate)) return candidate;
        }
    }

    /// <summary>The toast an item act's refusal lands on, and the one the Add
    /// dialog's refusal lands on. Two ids because a test — and a driver — needs
    /// to tell "the add failed" from "the archive failed" without reading the
    /// sentence.</summary>
    private const string ErrorTestId = "inbox-error";
    private const string AddErrorTestId = "inbox-add-error";

    /// <summary>The toast the resurface sweep leaves when it brought items back.</summary>
    internal const string ResurfacedTestId = "inbox-resurfaced";

    /// <summary>The toast a bulk act's sentence lands on, success or not.</summary>
    public const string BulkResultTestId = "inbox-bulk-result";

    /// <summary>Puts a refused result on a toast and says whether it was one.
    /// Action-level feedback per the interaction guidelines: an error toast, and
    /// the control that failed is left as it was so the reader can try again.</summary>
    private bool Report(Result result, string testId = ErrorTestId)
    {
        Error error;
        if (result is Error refused) error = refused;
        else if (result is Failure { Error: var firstRefused }) error = firstRefused;
        else return false;

        _toasts?.Publish(ToastMessage.Error(error.Message, testId));
        return true;
    }

    /// <summary>The same for a result that carries a value, handed out when
    /// there is one.</summary>
    private bool Report<TValue>(Result<TValue> result, [MaybeNullWhen(true)] out TValue value, string testId = ErrorTestId)
    {
        (value, var refused) = result switch
        {
            Ok<TValue>(var produced) => (produced, false),
            Error error => (default(TValue), Report(error, testId)),
            Failure { Error: var error } => (default(TValue), Report(error, testId)),
        };
        return refused;
    }
}

/// <summary>A task "Link to task…" can offer: its reason when it relates to the
/// item, and whether it is still open.</summary>
public sealed record InboxTaskChoice(Guid Id, string Title, string? Reason, bool IsOpen);

/// <summary>An AI card triage can show for an item (local ADR 0023), in the
/// order the cards are numbered.</summary>
public enum InboxTriageCardKind
{
    /// <summary>"Probably a duplicate".</summary>
    Duplicate,

    /// <summary>"Group into a plan".</summary>
    Plan,

    /// <summary>"Someday", "Done now" or "Waiting on" (local ADR 0054).</summary>
    Outcome,
}

/// <summary>The session's latest decision as triage's "Just decided" reads it:
/// "<paramref name="Title"/> → <paramref name="Outcome"/>".</summary>
public sealed record InboxLatestDecision(string Title, string Outcome);

/// <summary>What the queue health bar shows: the unprocessed count, when the
/// oldest of them was captured (null with none), how many have waited too long,
/// and how the rest split between fresh and aging.</summary>
public sealed record InboxQueueHealth(int Unprocessed, DateTimeOffset? OldestCapturedAt, int Stale)
{
    public static readonly InboxQueueHealth Clear = new(0, null, 0);

    /// <summary>Captured under <see cref="InboxDesktopState.FreshUnderDays"/> ago.</summary>
    public int Fresh { get; init; }

    /// <summary>From <see cref="InboxDesktopState.FreshUnderDays"/> up to
    /// <see cref="InboxDesktopState.StaleAfterDays"/>.</summary>
    public int Aging { get; init; }
}

/// <summary>One heading of the list and the rows under it: a capture day —
/// Today, Yesterday or its date.</summary>
public sealed record InboxAgeGroup(string Key, string Label, IReadOnlyList<InboxItemDto> Items);

/// <summary>One number on the inbox-zero screen: how many decisions of a kind
/// the session made and kept, and the words under it.</summary>
public sealed record InboxZeroStat(InboxDecisionKind Kind, string Label, int Count);

/// <summary>One kind chip: the slug the marker draws, the word beside it, and
/// how many rows of the slice it stands for.</summary>
public sealed record InboxKindCount(string Slug, string Label, int Count);

/// <summary>
/// What a bulk act across the picked items did: how many it changed, how many
/// were already at the value and left alone, and which it could not change.
/// Three answers, as Work's <c>BulkEditOutcome</c> gives — the Inbox keeps its
/// own because its pane may not reach into Work's.
/// </summary>
public sealed record InboxBulkOutcome(int Changed, int Unchanged, IReadOnlyList<InboxBulkFailure> Failures)
{
    public static readonly InboxBulkOutcome Nothing = new(0, 0, []);

    public int Total => Changed + Unchanged + Failures.Count;
}

/// <summary>One item a bulk act could not change: which, what it is called, and
/// why.</summary>
public readonly record struct InboxBulkFailure(Guid Id, string Title, Error Error);
