using Backlog.Modules.Events.Contracts;
using Backlog.SharedKernel.Changes;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Events.UI;

/// <summary>
/// What the Events pane reads and changes through (<c>.devbook/domain/events/features.md#events-pane</c>,
/// <c>#prep-tasks</c>), one per window. Every change sends the module's use case (<see cref="EventsDesktopHandlers"/>),
/// which loads the event, applies it on the aggregate, saves it, and answers the event as the editor reads it,
/// or the aggregate's refusal with its <see cref="EventsErrors"/> code. A refusal saves nothing.
/// <para>
/// Scoped: one per window, holding what a window keeps between its calls — the per-event lock around its own
/// load-change-save, the address lookups it queued, and the mark that tells its own saves from those made
/// elsewhere. Writers in other windows and over MCP keep the store's last write wins.
/// </para>
/// </summary>
public sealed class EventsDesktopState(EventsDesktopHandlers handlers, ILogger<EventsDesktopState>? log = null)
{
    private static readonly Action<ILogger, Exception?> LogHandlerFailed = LoggerMessage.Define(
        LogLevel.Warning, new EventId(1, nameof(LogHandlerFailed)), "An Events pane handler failed on an event saved elsewhere.");

    // The exception itself is left out: its message can carry the address, which no log may (local ADR 0101 §10).
    private static readonly Action<ILogger, string, Exception?> LogAddressLookUpFailed = LoggerMessage.Define<string>(
        LogLevel.Warning, new EventId(2, nameof(LogAddressLookUpFailed)), "Looking up an event's address failed with {ExceptionType}.");

    /// <summary>
    /// The self-write mark: the write running on this flow, begun at the top of each write method and
    /// ended when it returns, so this pane's own save is not heard back by <see cref="OnSaved"/>.
    /// </summary>
    /// <remarks>
    /// Later work the save starts (a settle timer, a <c>Task.Run</c>) inherits the mark, so it holds the
    /// pane's identity token, not the pane, and stops counting once its write is over.
    /// </remarks>
    private static readonly AsyncLocal<WriteMark?> Writing = new();

    private readonly EventsDesktopHandlers _handlers = handlers ?? throw new ArgumentNullException(nameof(handlers));

    private readonly ILogger _log = log ?? NullLogger<EventsDesktopState>.Instance;

    private readonly Lock _gate = new();

    /// <summary>This pane's identity in a <see cref="WriteMark"/>; a pane is one per window scope.</summary>
    private readonly object _identity = new();

    /// <summary>The <see cref="Changed"/> handlers that hear saves made elsewhere; subscribed to
    /// the singleton notice only while there is one, so a disposed window's pane is not kept.</summary>
    private Action? _savedElsewhere;

    /// <summary>The lookups running or queued per event, one at a time per event; guarded by
    /// <see cref="_gate"/>. An event leaves it once its last lookup is over.</summary>
    private readonly Dictionary<Guid, LookUpQueue> _lookUps = [];

    /// <summary>One lock per event, around every load-change-save this pane makes of it — the
    /// person's edits and a lookup's record alike — so a write that loaded before an answer was
    /// kept never writes over it. Never held across a geocoder call. Guarded by <see cref="_gate"/>.
    /// Writers in other windows and over MCP keep the store's last write wins.</summary>
    private readonly Dictionary<Guid, SemaphoreSlim> _eventLocks = [];

    /// <summary>Every lookup queued and not over, for <see cref="LookUpsSettledAsync"/>;
    /// guarded by <see cref="_gate"/>.</summary>
    private readonly List<Task> _queued = [];

    /// <summary>Why no Brain note can be linked right now, in words; null while one can.</summary>
    public string? BrainUnavailableReason => _handlers.BrainNotes.UnavailableReason;

    /// <summary>Raised when a task or the Brain changed underneath, so an open event's chips are
    /// read again, and when an event or a series was saved anywhere but through this instance —
    /// another window's pane, the MCP server, the To Event route, the Harvest Task Policy's
    /// worker — so an open list shows it. This instance's own saves are not raised: their answer
    /// is the event as saved. A copy pulled from another device is not raised either. On the
    /// writer's thread; a screen marshals to its own.</summary>
    public event Action? Changed
    {
        add
        {
            _handlers.TaskTarget.Changed += value;
            _handlers.BrainNotes.Changed += value;
            lock (_gate)
            {
                if (_savedElsewhere is null && _handlers.ChangeNotice is { } notice) notice.Changed += OnSaved;
                _savedElsewhere += value;
            }
        }
        remove
        {
            _handlers.TaskTarget.Changed -= value;
            _handlers.BrainNotes.Changed -= value;
            lock (_gate)
            {
                _savedElsewhere -= value;
                if (_savedElsewhere is null && _handlers.ChangeNotice is { } notice) notice.Changed -= OnSaved;
            }
        }
    }

    // Runs on the writer's call, after its commit: each window's handler on its own, so one that
    // throws neither stops the others nor fails a save that already landed.
    private void OnSaved()
    {
        if (Writing.Value is { IsOver: false } mark && ReferenceEquals(mark.Owner, _identity)) return;
        NotifyHandlers();
    }

    /// <summary>Tells this pane's <see cref="Changed"/> handlers, each on its own.</summary>
    private void NotifyHandlers()
    {
        if (Volatile.Read(ref _savedElsewhere) is not { } heard) return;

        foreach (var handler in heard.GetInvocationList().Cast<Action>())
        {
            try
            {
                handler();
            }
#pragma warning disable CA1031 // A window's handler is not the writer's failure; it is logged and the rest still hear.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                LogHandlerFailed(_log, exception);
            }
        }
    }

    /// <summary>Marks the calling write as this pane's own until the returned mark is disposed.
    /// Called only from async methods, whose end also restores the flow's mark.</summary>
    private WriteMark BeginWrite()
    {
        // The pane's write is the person's change set (local ADR 0086 §7), unless an MCP
        // call already named an agent's. Set here, in a synchronous method, so the caller's
        // flow carries it until the mark is disposed.
        var mark = new WriteMark(_identity, ChangeContext.BeginIfNone(ChangeActor.Person, "Events pane edit"));
        Writing.Value = mark;
        return mark;
    }

    /// <summary>One write's self-write mark: whose it is, and whether the write is over.</summary>
    private sealed class WriteMark(object owner, ChangeContext.Scope change) : IDisposable
    {
        private volatile bool _over;

        public object Owner { get; } = owner;

        public bool IsOver => _over;

        public void Dispose()
        {
            _over = true;
            change.Dispose();
        }
    }

    /// <summary>Every event, by date and whatever its state, in two sections: Upcoming, the
    /// events not over yet (ending, or else starting, today or later on the desktop clock, so one
    /// still running today counts), soonest start first, then the undated ones; then Past, the
    /// rest, most recent first: the latest last day first, then the latest start. An empty section is left out. Each upcoming event with a map point
    /// that is not Skipped carries its map number, 1..n in that order.</summary>
    public async Task<IReadOnlyList<KnowledgeEventSectionDto>> ListAsync(CancellationToken cancellationToken = default) =>
        (await _handlers.ListKnowledgeEvents.Handle(new ListKnowledgeEvents.Query(), cancellationToken).ConfigureAwait(false)).Sections;

    /// <summary>One event as the editor reads it; <c>knowledge_event.not_found</c> when none has
    /// that id.</summary>
    public Task<Result<KnowledgeEventDto>> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        _handlers.GetKnowledgeEvent.Handle(new GetKnowledgeEvent.Query(id), cancellationToken);

    /// <summary>Adds a Spotted event with <paramref name="title"/> and, optionally, its series.
    /// Refused for a blank title (<c>events.knowledge-event.has-a-title</c>) and an unknown series.</summary>
    public async Task<Result<KnowledgeEventDto>> AddAsync(string title, Guid? seriesId = null, CancellationToken cancellationToken = default)
    {
        using var mark = BeginWrite();
        return await _handlers.AddKnowledgeEvent.Handle(new AddKnowledgeEvent.Command(title, seriesId), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Adds a Spotted event with every field <paramref name="request"/> carries, in one save, its dates
    /// with date source Typed. A refusal writes nothing and carries the rule's code; an address is
    /// looked up after the save, as <see cref="SetPlaceAsync"/> does.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/events/requirements.md#requirement-an-assistant-adds-an-event-in-one-write</remarks>
    public async Task<Result<KnowledgeEventDto>> AddAsync(NewKnowledgeEventDto request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var mark = BeginWrite();

        var added = await _handlers.AddDetailedKnowledgeEvent.Handle(new AddDetailedKnowledgeEvent.Command(request), cancellationToken).ConfigureAwait(false);
        if (added is not Ok<KnowledgeEventDto>(var saved)) return added;

        // The write is over once it is saved and announced: the geocoder call after it runs
        // unmarked, as after SetPlaceAsync, so work this save started and that announces a
        // change while the call is out is heard as made elsewhere. The answer's save marks itself.
        // The answer's save files under this write's change set, read before the mark puts the
        // flow's back (local ADR 0086 §7).
        var origin = ChangeContext.Current;
        mark.Dispose();
        if (LookupDue(saved)) _ = QueueLookUp(saved.Id, retry: false, origin, setsPlace: true);

        return added;
    }

    public Task<Result<KnowledgeEventDto>> RenameAsync(Guid id, string title, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, () => _handlers.RenameKnowledgeEvent.Handle(new RenameKnowledgeEvent.Command(id, title), cancellationToken), cancellationToken);

    /// <summary>Moves the event forward, skipping states if need be.</summary>
    public Task<Result<KnowledgeEventDto>> MoveToAsync(Guid id, KnowledgeEventState target, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, () => _handlers.MoveKnowledgeEvent.Handle(new MoveKnowledgeEvent.Command(id, target), cancellationToken), cancellationToken);

    /// <summary>Skips a Spotted, Considering or Going event, for <paramref name="reason"/>: a
    /// Going event that is called off is skipped too.</summary>
    public Task<Result<KnowledgeEventDto>> SkipAsync(Guid id, string reason, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, () => _handlers.SkipKnowledgeEvent.Handle(new SkipKnowledgeEvent.Command(id, reason), cancellationToken), cancellationToken);

    /// <summary>Removes an event added by mistake, from any state; afterwards neither
    /// <see cref="ListAsync"/> nor <see cref="GetAsync"/> answers it. Refused for an event holding
    /// its harvest task (<c>events.knowledge-event.removed-only-without-harvest-task</c>), and for an unknown or removed
    /// one (<c>knowledge_event.not_found</c>). Its tasks and notes stay where they are; the
    /// removal travels to the other devices like any other write.</summary>
    public async Task<Result> RemoveAsync(Guid id, CancellationToken cancellationToken = default)
    {
        using var mark = BeginWrite();
        using var held = await LockAsync(id, cancellationToken).ConfigureAwait(false);
        return await _handlers.RemoveKnowledgeEvent.Handle(new RemoveKnowledgeEvent.Command(id), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Sets the dates the person typed, with date source Typed, or clears them with a
    /// null start and end.</summary>
    public Task<Result<KnowledgeEventDto>> SetDatesAsync(Guid id, EventDateDto? start, EventDateDto? end, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, () => _handlers.SetEventDates.Handle(new SetEventDates.Command(id, start, end), cancellationToken), cancellationToken);

    /// <summary>
    /// Sets where the event happens, or clears it with null, and answers the event as saved, before any
    /// geocoder call; an address still Not looked up yet is then sent once, outside the caller's call
    /// (local ADR 0101 §10). <see cref="IsLookingUp"/> is true meanwhile and <see cref="Changed"/> is
    /// raised once it is over. The cancellation token covers the save only.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/events/requirements.md#requirement-an-address-is-geocoded-once-when-it-is-saved</remarks>
    public async Task<Result<KnowledgeEventDto>> SetPlaceAsync(Guid id, PlaceDto? place, CancellationToken cancellationToken = default)
    {
        // Opened here rather than only around the save, so the lookup the save queues joins the
        // same change set as the place it looks up (local ADR 0086 §7).
        using var change = ChangeContext.BeginIfNone(ChangeActor.Person, "Events pane edit");
        var placed = await ChangeAsync(id, () => _handlers.SetEventPlace.Handle(new SetEventPlace.Command(id, place), cancellationToken), cancellationToken)
            .ConfigureAwait(false);

        // Answered once saved: the address holds whatever the call does, and the person's save is
        // not held for as long as the geocoder takes. The call runs after it (QueueLookUp).
        if (placed is Ok<KnowledgeEventDto>(var saved) && LookupDue(saved)) _ = QueueLookUp(id, retry: false, ChangeContext.Current, setsPlace: true);

        return placed;
    }

    /// <summary>
    /// Look up now: sends the event's address to the geocoder again when it is Not looked up yet
    /// or Address not found, and keeps the answer, after any lookup already running for the
    /// event; this one waits for its answer, as the person asked for it. A Placed address — one a
    /// lookup that was running placed — sends nothing. No answer back
    /// leaves the lookup as it was, and the result's <see cref="AddressLookUpDto.Answer"/> says so
    /// (NotLookedUpYet), apart from a lookup that found nothing (NotFound). Refused for an event
    /// that is online or has no address (<c>address.missing</c>), and for an unknown one
    /// (<c>knowledge_event.not_found</c>).
    /// </summary>
    public async Task<Result<AddressLookUpDto>> LookUpAddressAsync(Guid id, CancellationToken cancellationToken = default)
    {
        // Waits for its answer, as the person asked for it, behind any lookup already running for
        // the event: one a save started may place the address, and then nothing is sent again.
        var got = await GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (got is Failure refused) return refused;
        if (got is not Ok<KnowledgeEventDto>(var found)) return EventsErrors.KnowledgeEventNotFound(id);

        if (found.Place is not { Address: not null } held) return EventsErrors.AddressMissing();
        if (held.Lookup == AddressLookup.Placed && !IsLookingUp(id)) return new AddressLookUpDto(found, Answer: null);

        var answer = await QueueLookUp(id, retry: true, ChangeContext.Current, setsPlace: false).WaitAsync(cancellationToken).ConfigureAwait(false);

        return await GetAsync(id, cancellationToken).ConfigureAwait(false) is Ok<KnowledgeEventDto>(var read)
            ? new AddressLookUpDto(read, answer)
            : EventsErrors.KnowledgeEventNotFound(id);
    }

    /// <summary>
    /// The pass the person's first save of the map key starts
    /// (<c>.devbook/domain/events/domain.md#address-lookup</c>): sends each address Not looked up
    /// yet to the geocoder once, one at a time, and keeps each answer. Placed and not-found
    /// addresses are skipped. Nothing else calls it: there is no background retry.
    /// </summary>
    public async Task<AddressLookupPassDto> LookUpPendingAsync(CancellationToken cancellationToken = default)
    {
        // One call at a time, so a long list never bursts at the provider: each event in turn, through
        // the same per-event queue a save uses, so an address a save is already looking up is not sent
        // twice and each event the pass is on reads as being looked up. An event a running lookup
        // placed meanwhile counts as it then reads.
        var pending = (await _handlers.ListPendingAddressLookups.Handle(new ListPendingAddressLookups.Query(), cancellationToken).ConfigureAwait(false)).EventIds;

        int placed = 0, notFound = 0, notLookedUpYet = 0;
        foreach (var id in pending)
        {
            var answer = await QueueLookUp(id, retry: false, ChangeContext.Current, setsPlace: false).WaitAsync(cancellationToken).ConfigureAwait(false);
            var lookup = answer
                ?? (await GetAsync(id, cancellationToken).ConfigureAwait(false) is Ok<KnowledgeEventDto>(var read) ? read.Place?.Lookup : null)
                ?? AddressLookup.NotLookedUpYet;
            switch (lookup)
            {
                case AddressLookup.Placed: placed++; break;
                case AddressLookup.NotFound: notFound++; break;
                default: notLookedUpYet++; break;
            }
        }

        return new AddressLookupPassDto(placed, notFound, notLookedUpYet);
    }

    /// <summary>Whether this pane is looking up the event's address now: a save or Look up now
    /// sent it and its answer is not kept yet.</summary>
    public bool IsLookingUp(Guid id)
    {
        lock (_gate) return _lookUps.ContainsKey(id);
    }

    /// <summary>Waits for every lookup this pane has queued to be over — its answer kept and
    /// <see cref="Changed"/> told — the ones queued meanwhile too. It waits on the lookups' own
    /// tasks, not on <see cref="_lookUps"/>, which an event leaves just before it is told.</summary>
    internal async Task LookUpsSettledAsync()
    {
        while (true)
        {
            Task[] running;
            lock (_gate)
            {
                _queued.RemoveAll(lookUp => lookUp.IsCompleted);
                running = [.. _queued];
            }

            if (running.Length == 0) return;

            await Task.WhenAll(running).ConfigureAwait(false);
        }
    }

    public Task<Result<KnowledgeEventDto>> SetLinkAsync(Guid id, string? link, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, () => _handlers.SetEventLink.Handle(new SetEventLink.Command(id, link), cancellationToken), cancellationToken);

    public Task<Result<KnowledgeEventDto>> SetWhatToLearnAsync(Guid id, string? whatToLearn, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, () => _handlers.SetEventWhatToLearn.Handle(new SetEventWhatToLearn.Command(id, whatToLearn), cancellationToken), cancellationToken);

    /// <summary>Replaces the key dates, in the order given. Refused whole for a blank label.</summary>
    public Task<Result<KnowledgeEventDto>> SetKeyDatesAsync(Guid id, IReadOnlyList<KeyDateDto> keyDates, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(keyDates);

        return ChangeAsync(id, () => _handlers.SetEventKeyDates.Handle(new SetEventKeyDates.Command(id, keyDates), cancellationToken), cancellationToken);
    }

    public Task<Result<KnowledgeEventDto>> SetTicketAsync(Guid id, TicketState? ticket, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, () => _handlers.SetEventTicket.Handle(new SetEventTicket.Command(id, ticket), cancellationToken), cancellationToken);

    public Task<Result<KnowledgeEventDto>> SetCostAsync(Guid id, CostDto? cost, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, () => _handlers.SetEventCost.Handle(new SetEventCost.Command(id, cost), cancellationToken), cancellationToken);

    /// <summary>Writes the verdict, or clears it; only once the event is Attended or Harvested.</summary>
    public Task<Result<KnowledgeEventDto>> SetVerdictAsync(Guid id, string? verdict, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, () => _handlers.SetEventVerdict.Handle(new SetEventVerdict.Command(id, verdict), cancellationToken), cancellationToken);

    /// <summary>Every series, in name order.</summary>
    public async Task<IReadOnlyList<EventSeriesDto>> ListSeriesAsync(CancellationToken cancellationToken = default) =>
        (await _handlers.ListEventSeries.Handle(new ListEventSeries.Query(), cancellationToken).ConfigureAwait(false)).Series;

    /// <summary>Starts a series. Refused for a blank name (<c>events.event-series.has-a-name</c>).</summary>
    public async Task<Result<EventSeriesDto>> StartSeriesAsync(string name, string? organiser = null, string? link = null, CancellationToken cancellationToken = default)
    {
        using var mark = BeginWrite();
        return await _handlers.StartEventSeries.Handle(new StartEventSeries.Command(name, organiser, link), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Names the event's series, or clears it with null.</summary>
    public Task<Result<KnowledgeEventDto>> SetSeriesAsync(Guid id, Guid? seriesId, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, () => _handlers.SetEventSeries.Handle(new SetEventSeries.Command(id, seriesId), cancellationToken), cancellationToken);

    /// <summary>Links a Brain note by its path from the Brain's root. A note linked already
    /// changes nothing. The title is the note's own when the Brain has it, else
    /// <paramref name="title"/>, else the file name.</summary>
    public Task<Result<KnowledgeEventDto>> LinkBrainNoteAsync(Guid id, string path, string? title = null, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, () => _handlers.LinkBrainNote.Handle(new LinkBrainNote.Command(id, path, title), cancellationToken), cancellationToken);

    /// <summary>Points the link at <paramref name="oldPath"/> to the note at
    /// <paramref name="newPath"/>, in one save: how a missing note is linked again.</summary>
    public Task<Result<KnowledgeEventDto>> RelinkBrainNoteAsync(Guid id, string oldPath, string newPath, string? title = null, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, () => _handlers.RelinkBrainNote.Handle(new RelinkBrainNote.Command(id, oldPath, newPath, title), cancellationToken), cancellationToken);

    /// <summary>Removes a note link; one the event does not hold changes nothing.</summary>
    public Task<Result<KnowledgeEventDto>> UnlinkNoteAsync(Guid id, NoteLinkKind kind, string reference, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, () => _handlers.UnlinkEventNote.Handle(new UnlinkEventNote.Command(id, kind, reference), cancellationToken), cancellationToken);

    /// <summary>Files a task with <paramref name="title"/> alone, under the Brain scope, and links
    /// it as a prep task. A blank title is refused before anything is filed; a refused filing
    /// links nothing.</summary>
    public Task<Result<KnowledgeEventDto>> AddPrepTaskAsync(Guid id, string title, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, () => _handlers.AddPrepTask.Handle(new AddPrepTask.Command(id, title), cancellationToken), cancellationToken);

    /// <summary>Links a task this backlog holds, by id, as purpose Linked. Writes nothing to the
    /// task. Refused for an id the backlog does not hold (<c>event_task.not_in_backlog</c>).</summary>
    public Task<Result<KnowledgeEventDto>> LinkExistingTaskAsync(Guid id, string taskId, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, () => _handlers.LinkExistingTask.Handle(new LinkExistingTask.Command(id, taskId), cancellationToken), cancellationToken);

    /// <summary>The Brain notes the note picker offers.</summary>
    public async Task<IReadOnlyList<EventBrainNoteDto>> BrainNoteCandidatesAsync(CancellationToken cancellationToken = default) =>
        (await _handlers.ListBrainNoteCandidates.Handle(new ListBrainNoteCandidates.Query(), cancellationToken).ConfigureAwait(false)).Notes;

    /// <summary>Sends one change of one event under the event's lock, as this pane's own write.</summary>
    private async Task<Result<KnowledgeEventDto>> ChangeAsync(Guid id, Func<Task<Result<KnowledgeEventDto>>> send, CancellationToken cancellationToken)
    {
        using var held = await LockAsync(id, cancellationToken).ConfigureAwait(false);
        using var mark = BeginWrite();
        return await send().ConfigureAwait(false);
    }

    /// <summary>Whether a save of the event's place sends its address: one Not looked up yet — new,
    /// changed, or still waiting on an answer. A Placed or not-found address that did not change
    /// sends nothing (local ADR 0101 §10).</summary>
    private static bool LookupDue(KnowledgeEventDto e) =>
        e.Place is { Lookup: AddressLookup.NotLookedUpYet, Address: not null };

    /// <summary>
    /// Queues a lookup of the event's address behind any already running for it, and answers what the
    /// geocoder said, or null when nothing was sent. It sends the address the event holds when its turn
    /// comes: one Not looked up yet, or with <paramref name="retry"/> (Look up now) one not found too.
    /// The answer's save files under <paramref name="origin"/>, or under the latest write's change set
    /// when <paramref name="setsPlace"/>; null is the system's own pass (local ADR 0086 §7 and §9).
    /// </summary>
    /// <remarks>Runs on the thread pool without the flow's context: no self-write mark or caller's token reaches it.</remarks>
    private Task<AddressLookup?> QueueLookUp(Guid id, bool retry, ChangeSet? origin, bool setsPlace)
    {
        lock (_gate)
        {
            if (!_lookUps.TryGetValue(id, out var queue)) _lookUps[id] = queue = new LookUpQueue();

            // One queued behind the running lookup and not started yet reads the event when its
            // turn comes, so it serves this ask too; a retry asked of it makes it a retry.
            if (queue.Waiting is { } waiting)
            {
                waiting.Retry |= retry;
                if (setsPlace) waiting.Origin = origin;
                return waiting.Answer;
            }

            queue.Count++;
            var prior = queue.Tail;
            var entry = new QueuedLookUp { Retry = retry, Origin = origin };
            entry.Answer = RunUnflowed(() => LookUpAfterAsync(prior, id, entry));
            _queued.Add(entry.Answer);
            queue.Waiting = entry;
            queue.Tail = entry.Answer;
            return entry.Answer;
        }
    }

    private static Task<T> RunUnflowed<T>(Func<Task<T>> work)
    {
        if (ExecutionContext.IsFlowSuppressed()) return Task.Run(work);

        using (ExecutionContext.SuppressFlow()) return Task.Run(work);
    }

    private async Task<AddressLookup?> LookUpAfterAsync(Task prior, Guid id, QueuedLookUp entry)
    {
        try
        {
            await prior.ConfigureAwait(false);

            bool retry;
            ChangeSet? origin;
            lock (_gate)
            {
                if (_lookUps.TryGetValue(id, out var started) && ReferenceEquals(started.Waiting, entry)) started.Waiting = null;
                retry = entry.Retry;
                origin = entry.Origin;
            }

            // The address the event holds now goes out; nothing does for one placed meanwhile, or gone.
            var answer = await _handlers.GeocodeEventAddress.Handle(new GeocodeEventAddress.Query(id, retry), CancellationToken.None).ConfigureAwait(false);
            if (answer.Sent is not { } sent) return null;

            // The save's own mark joins whichever is current here (BeginWrite).
            using (origin is { } queuedBy
                ? ChangeContext.Enter(queuedBy)
                : ChangeContext.Begin(ChangeActor.System, "looking up an address"))
            {
                await RecordAsync(id, sent, answer, CancellationToken.None).ConfigureAwait(false);
            }

            return answer.Lookup;
        }
#pragma warning disable CA1031 // Nobody awaits a save's lookup: a store that fails here is logged, the address stays Not looked up yet.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogAddressLookUpFailed(_log, exception.GetType().Name, null);
            return AddressLookup.NotLookedUpYet;
        }
        finally
        {
            lock (_gate)
            {
                if (_lookUps.TryGetValue(id, out var queue) && --queue.Count == 0) _lookUps.Remove(id);
            }

            NotifyHandlers();
        }
    }

    /// <summary>Keeps <paramref name="answer"/> on the event, loaded again under its lock: the call waits
    /// on the network, and a change saved elsewhere meanwhile is kept. The event decides whether the
    /// answer still applies, and a save is made only when it did.</summary>
    private async Task RecordAsync(Guid id, AddressDto sent, GeocodeEventAddress.Response answer, CancellationToken cancellationToken)
    {
        using var held = await LockAsync(id, cancellationToken).ConfigureAwait(false);

        Result recorded;
        using (BeginWrite())
        {
            recorded = await _handlers.RecordAddressLookup.Handle(
                new RecordAddressLookup.Command(id, sent, answer.Lookup, answer.Point), cancellationToken).ConfigureAwait(false);
        }

        if (recorded is Failure { Error: var firstError })
            throw new InvalidOperationException($"A geocode answer carries a point exactly when it placed the address ({firstError.Code}).");
    }

    /// <summary>One event's lookups: the last one queued, the one waiting for its turn if any,
    /// and how many are not over.</summary>
    private sealed class LookUpQueue
    {
        public Task Tail { get; set; } = Task.CompletedTask;

        public QueuedLookUp? Waiting { get; set; }

        public int Count { get; set; }
    }

    /// <summary>A lookup queued for its turn: what it answers, and whether it retries an address
    /// not found (Look up now). Guarded by <see cref="_gate"/> until it starts.</summary>
    private sealed class QueuedLookUp
    {
        public Task<AddressLookup?> Answer { get; set; } = Task.FromResult<AddressLookup?>(null);

        public bool Retry { get; set; }

        /// <summary>The change set of the last write it serves, or null for the system's own
        /// pass. Moved to a later write's set while it waits; read once, as it starts.</summary>
        public ChangeSet? Origin { get; set; }
    }

    /// <summary>Takes the event's lock for one load-change-save; disposing the answer lets it go.</summary>
    private async Task<EventLock> LockAsync(Guid id, CancellationToken cancellationToken)
    {
        SemaphoreSlim held;
        lock (_gate)
        {
            if (!_eventLocks.TryGetValue(id, out held!)) _eventLocks[id] = held = new SemaphoreSlim(1, 1);
        }

        await held.WaitAsync(cancellationToken).ConfigureAwait(false);
        return new EventLock(held);
    }

    private readonly struct EventLock(SemaphoreSlim held) : IDisposable
    {
        public void Dispose() => held.Release();
    }
}
