using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Backlog.Modules.Work.Plans;
using Backlog.Modules.Work.Abstractions.Plans;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Storage;
using Backlog.Infrastructure.FileSystem;

namespace Backlog.Modules.Work.Adapters.FileSystem;

/// <summary>
/// How many story points the reader gets through in a week, as a small JSON file
/// beside the working week — <see cref="WorkingHoursSettingsStore"/>'s shape, for
/// the same reason: it is the person's own pace, not the workspace's, and the
/// roadmap has to be able to read it before anything has asked for it.
/// <para>
/// Its own file rather than a section of <c>settings.json</c>, because that file
/// is the pointer to the workspace and a pointer rewritten every time somebody
/// nudges their reading pace is a pointer rewritten far more often than it moves.
/// A file that is not there reads as <see cref="Default"/>, so the setting is
/// additive in the sense ADR 0006 means it: an install that predates it needs no
/// migration, and one that has never opened the field has nothing written.
/// </para>
/// <para>
/// This is a <em>reading preference</em> (ADR 0013, ruling 4). It decides how long
/// an imported plan's bar is drawn when the plan states no due date — the gathered
/// effort's share of a working week, counted through the working week in hours
/// (local ADR 0019) — and it registers no estimate
/// against anything. A change is re-drawn by the roadmap, which reads every window
/// the importer still owns at the pace in use and writes nothing to the plan (ADR
/// 0013, ruling 5 as amended; local ADR 0018).
/// </para>
/// <para>
/// A file from before the pace was a week holds <c>storyPointsPerDay</c> and no
/// <c>storyPointsPerWeek</c>. It reads as seven times that, which draws every bar
/// exactly as long as it was, and is written in the week's spelling at the next
/// change.
/// </para>
/// <para>
/// It also keeps which pace the roadmap places by (<see cref="Source"/>): the typed
/// one, or one the roadmap measures from finished work. A file written before that
/// choice existed has no <c>source</c> and reads as <see cref="PaceSource.Manual"/>,
/// which is what it meant.
/// </para>
/// <para>
/// Both are kept per repository too, under <c>repositories</c>, keyed by the alias
/// Settings gives the repository, because productivity differs from one project to
/// the next (ADR 0013, ruling 4 as amended on 2026-09-26). A repository with no entry
/// reads the global pace and choice, so a file written before there were entries —
/// which has no <c>repositories</c> at all — reads exactly as it did, and nobody
/// sees a bar move until they set a pace for one repository. The first change made
/// for a repository writes its entry, and copies the half not being changed from
/// what the repository read at that moment: choosing a source for it keeps the
/// typed pace the reader was looking at. Aliases are compared without regard to
/// case and written lower-cased, the way Settings keeps them.
/// </para>
/// <para>
/// <b>The file is also the pace document that travels</b> between a person's
/// devices (local ADR 0018, Decision §2), so bars are the same length on every one
/// of them. It carries an <c>updatedAt</c>, written on every change, and that is the
/// document's stamp. A file written before it has none and is stamped from its
/// last-write time, because that is when the reader last set it. A copy from
/// another device replaces the file whole, at the stamp it arrived with, keeping
/// any key this build does not know.
/// </para>
/// <para>
/// <b>The working week travels in it too</b>, under <c>workingWeek</c>, in the shape
/// <c>working-hours.json</c> has (local ADR 0019, §3), because a week of the pace is
/// the hours of that week and two devices counting different weeks would draw the
/// same plan to different dates. <c>working-hours.json</c> stays the device's copy,
/// always equal to the last week this device held: a change to it writes the key here
/// and stamps the document, and a copy from another device that carries the key
/// replaces it. A copy without the key leaves the device's week alone, and the
/// device's next change writes the key back.
/// </para>
/// <para>
/// The blocked and unblocked dates travel inside the week, as its <c>overrides</c>, under
/// the same stamp: a toggle on the roadmap's axis is a change to the week, stamped like
/// one, and the newer week wins together with its overrides. A week without the array
/// has none.
/// </para>
/// <para>
/// <b>A relabelled repository takes its pace along</b> (local ADR 0060 §3): its entry
/// under <c>repositories</c> moves to the new alias as one change, stamped and
/// announced like any other, so the moved document travels the way a slider change
/// does. Where the new alias already keeps a pace, that pace wins.
/// </para>
/// </summary>
// Not on JsonFileStore<T>: a stamped replica document, written whole as it arrived with keys this build does not read.
public sealed class PlanningVelocitySettingsStore : IRoadmapReplicaStore, IRepositoryAliasKeyedStore
{
    /// <summary>Seven story points a working week — the figure kept from when the pace
    /// meant one point a calendar day. Since local ADR 0019 a week is the hours of the
    /// person's working week, so on the default week it is about 1.4 points a worked day
    /// and a bar placed at it is longer than it was. It is deliberately not zero: a velocity of
    /// zero has no length to give, and a default nobody chose should place a plan
    /// rather than refuse to.</summary>
    public const decimal Default = 7m;

    /// <summary>The finest pace the file and the field can hold, and therefore the
    /// smallest one the store will accept. <see cref="Format"/> keeps four decimals,
    /// so anything under this would be written as <c>0</c> — a value this same store
    /// then refuses on the next read, silently putting the reader back on the
    /// default. It is refused on the way in instead, where there is somebody to tell.
    /// </summary>
    public const decimal Smallest = 0.0001m;

    /// <summary>
    /// What a pace may be spelled as: a sign, a dot, and surrounding space.
    /// <para>
    /// Deliberately <em>not</em> <see cref="NumberStyles.Number"/>, which allows
    /// group separators: under it the invariant parser reads <c>2,5</c> as
    /// <c>25</c>, so a reader whose habits put a comma where the dot goes would get
    /// a pace ten times the one they meant, silently — every imported plan a tenth
    /// the length, and nothing on screen looking wrong. A comma is refused instead,
    /// and the message says what to type.
    /// </para>
    /// <para>
    /// A leading sign is allowed so that <c>-2</c> reaches the range check and is
    /// refused for being negative, rather than being refused for not being a
    /// number — which is true but is not the reader's mistake.
    /// </para>
    /// </summary>
    private const NumberStyles PaceStyles =
        NumberStyles.AllowLeadingWhite
        | NumberStyles.AllowTrailingWhite
        | NumberStyles.AllowLeadingSign
        | NumberStyles.AllowDecimalPoint;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _path;

    /// <summary>What stamps a change. The system clock outside a test.</summary>
    private readonly TimeProvider _time;

    /// <summary>
    /// The published figure, held behind a reference so that replacing it is a
    /// single atomic store — the guarantee both sibling stores get for free by
    /// publishing an immutable object. A bare <see cref="decimal"/> field would not
    /// have it: it is sixteen bytes, .NET promises no atomicity for it, and this
    /// value is read through a singleton port from whatever thread a placement runs
    /// on. A torn read of a divisor is a wrong bar length with nothing on screen to
    /// say so, which is the one failure this setting exists to avoid.
    /// </summary>
    private Pace _pace;

    /// <summary>The device's copy of the working week, kept equal to the one this
    /// document carries; <c>null</c> for a store given none, which then reads the week
    /// the file holds.</summary>
    private readonly WorkingHoursSettingsStore? _workingHours;

    /// <summary>The thread replacing the device's week from a pulled copy, so the
    /// change it causes is not taken for the person's own and stamped as a newer
    /// document — which would send the copy straight back. Zero otherwise.</summary>
    private int _pullingOn;

    /// <summary>Serializes the alias move's read-modify-save against a pulled copy's
    /// write: the move runs on the follower's thread, not the UI's.</summary>
    private readonly Lock _gate = new();

    public PlanningVelocitySettingsStore()
        : this(DefaultPath)
    {
    }

    /// <summary>The per-user file, carrying the device's working week with the pace
    /// (local ADR 0019, §3) — what a desktop host composes.</summary>
    public PlanningVelocitySettingsStore(WorkingHoursSettingsStore workingHours)
        : this(DefaultPath, time: null, workingHours ?? throw new ArgumentNullException(nameof(workingHours)))
    {
    }

    private static string DefaultPath =>
        AppDataPaths.Shared("planning-velocity.json");

    /// <summary>Names the settings file separately from the per-user location.
    /// Public rather than internal because it is the only way to give a test — or
    /// the web harness, which scopes its settings to its content root — a store
    /// that does not fight over the real per-user file.</summary>
    /// <param name="time">What stamps a change; the system clock when null.</param>
    /// <param name="workingHours">The device's copy of the working week, which this
    /// document carries between devices and keeps equal (local ADR 0019, §3).</param>
    public PlanningVelocitySettingsStore(
        string path,
        TimeProvider? time = null,
        WorkingHoursSettingsStore? workingHours = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        _path = path;
        _time = time ?? TimeProvider.System;
        _workingHours = workingHours;

        var directory = Path.GetDirectoryName(path);

        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        _pace = Read();

        // A singleton beside a singleton, for the life of the host: never unhooked.
        if (_workingHours is not null) _workingHours.Changed += OnWorkingWeekChanged;
    }

    public event Action? Changed;

    /// <summary>
    /// The person's working week, which a week of the pace means (local ADR 0019): the
    /// device's copy when this store keeps one, otherwise the week the file carries, and
    /// the default week when it carries none. Not yet made effective — a week with no
    /// working hours is the roadmap's to read as the default.
    /// </summary>
    public WorkingHours WorkingWeek => _workingHours?.Current ?? _pace.WorkingWeek ?? WorkingHours.Default;

    /// <summary>
    /// Blocks or unblocks <paramref name="date"/> in the device's week
    /// (<see cref="IWorkingHoursSettings.ToggleDate"/>; local ADR 0019, §5). The week
    /// announces the change and this store stamps the document from it
    /// (<see cref="OnWorkingWeekChanged"/>), as it does for a change on the settings
    /// screen, so the override travels with the week. A store that keeps no device week
    /// has none to change: the week its file carries is another device's, replaced
    /// whole on the next pull.
    /// </summary>
    public string? ToggleWorkedDay(DateOnly date) =>
        _workingHours is null
            ? NoWeekToChange
            : _workingHours.ToggleDate(date);

    /// <summary>Makes a range of dates days off in the device's week
    /// (<see cref="IWorkingHoursSettings.BlockDays"/>), which announces it once and is
    /// stamped once (<see cref="OnWorkingWeekChanged"/>), as a head press is.</summary>
    public string? BlockDays(DateOnly from, DateOnly through) =>
        _workingHours is null ? NoWeekToChange : _workingHours.BlockDays(from, through);

    /// <summary>Unblocks a date the pattern leaves off in the device's week
    /// (<see cref="IWorkingHoursSettings.AddWorkedDay"/>).</summary>
    public string? AddWorkedDay(DateOnly date) =>
        _workingHours is null ? NoWeekToChange : _workingHours.AddWorkedDay(date);

    /// <summary>Returns a date to its pattern in the device's week
    /// (<see cref="IWorkingHoursSettings.RemoveDayOverride"/>).</summary>
    public string? RemoveDayOverride(DateOnly date) =>
        _workingHours is null ? NoWeekToChange : _workingHours.RemoveDayOverride(date);

    /// <summary>Why a store that keeps no device week changes no date in it.</summary>
    private const string NoWeekToChange = "This device keeps no working week to block or unblock a day in.";

    /// <summary>
    /// The person changed the device's week: the document carries the new one, stamped,
    /// so it travels at the next push. A change this store made itself, from a pulled
    /// copy, is that copy's and is not stamped again.
    /// <para>
    /// A device that never set a pace has no document, and the week does not make one
    /// (local ADR 0019, §3; ADR 0018, §3): a document created here would carry the default
    /// pace under a fresh stamp and win over the pace another device set. Only
    /// <c>working-hours.json</c> is written; the key follows at this device's first pace
    /// change or first pull. The roadmap still hears of it, because it counts the week.
    /// </para>
    /// </summary>
    private void OnWorkingWeekChanged()
    {
        if (_pullingOn == Environment.CurrentManagedThreadId) return;

        if (!File.Exists(_path))
        {
            Changed?.Invoke();
            return;
        }

        Save(_pace);
    }

    /// <summary>The global pace. Always a positive number, and always one
    /// <see cref="Format"/> can write without losing it: anything else was refused on
    /// the way in, and a file holding anything else reads as <see cref="Default"/>.</summary>
    public decimal StoryPointsPerWeek => _pace.StoryPointsPerWeek;

    /// <summary>Which pace the roadmap places by, globally. Only ever a defined
    /// member: an unknown name in the file reads as <see cref="PaceSource.Manual"/>.</summary>
    public PaceSource Source => _pace.Source;

    /// <summary>The typed pace for <paramref name="repository"/>, or the global one
    /// for <c>null</c> and for a repository that has none of its own.</summary>
    public decimal StoryPointsPerWeekFor(string? repository) => Effective(_pace, repository).StoryPointsPerWeek;

    /// <summary>The chosen pace for <paramref name="repository"/>, or the global one
    /// for <c>null</c> and for a repository that has none of its own.</summary>
    public PaceSource SourceFor(string? repository) => Effective(_pace, repository).Source;

    /// <summary>Whether <paramref name="repository"/> keeps a pace of its own, rather
    /// than reading the global one.</summary>
    public bool KeepsOwnPace(string? repository) =>
        Key(repository) is { } key && _pace.Repositories.ContainsKey(key);

    public string SettingsPath => _path;

    /// <summary>
    /// Sets the pace — for <paramref name="repository"/>, or globally for <c>null</c>.
    /// Returns <c>null</c> when it took and was saved, and a message to put beside the
    /// field otherwise — a refusal when the number is not one the setting can hold, in
    /// which case nothing changes, or a warning when it took but could not be written
    /// for next time.
    /// </summary>
    public string? Set(decimal storyPointsPerWeek, string? repository = null)
    {
        if (Refusal(storyPointsPerWeek, out var storable) is { } refused) return refused;

        // Unchanged is nothing to write — and, for a repository still reading the
        // global pace, no reason to give it one of its own.
        var current = Effective(_pace, repository);
        if (current.StoryPointsPerWeek == storable) return null;

        return Save(With(_pace, repository, current with { StoryPointsPerWeek = storable }));
    }

    /// <summary>
    /// Sets the pace and chooses <see cref="PaceSource.Set"/> — for
    /// <paramref name="repository"/>, or globally for <c>null</c> — as one change:
    /// what a band's slider does when it is let go. One write and one
    /// <see cref="Changed"/>, where <see cref="Set(decimal, string?)"/> then
    /// <see cref="Choose"/> would be two of each, and every pace on screen would read
    /// the backlog again for both. A refused figure chooses nothing.
    /// </summary>
    public string? SetOwn(decimal storyPointsPerWeek, string? repository = null)
    {
        if (Refusal(storyPointsPerWeek, out var storable) is { } refused) return refused;

        var own = new Setting(storable, PaceSource.Set);
        if (Effective(_pace, repository) == own) return null;

        return Save(With(_pace, repository, own));
    }

    /// <summary><see cref="SetOwn(decimal, string?)"/> over what a text field hands
    /// back, through the one parsing rule <see cref="Set(string?, string?)"/> uses.</summary>
    public string? SetOwn(string? typed, string? repository = null) =>
        TryParse(typed, out var storyPointsPerWeek)
            ? SetOwn(storyPointsPerWeek, repository)
            : NotANumber;

    /// <summary>Why <paramref name="storyPointsPerWeek"/> cannot be kept, or
    /// <c>null</c> with <paramref name="storable"/> set to the figure the file will
    /// hold.
    /// <para>
    /// Rounded to what is actually storable before the value is published, so the
    /// figure the roadmap divides by is the same one the file will hold. Rounding
    /// at the write instead would let the store keep a pace its own file cannot
    /// express, and lose it at the next start.
    /// </para></summary>
    private static string? Refusal(decimal storyPointsPerWeek, out decimal storable)
    {
        storable = 0m;

        if (storyPointsPerWeek <= 0)
        {
            return "Give a pace above zero — a week that gets through no points has no length to draw.";
        }

        storable = Normalize(storyPointsPerWeek);

        return storable < Smallest
            ? FormattableString.Invariant(
                $"Give a pace of at least {Smallest} - anything finer than that rounds away to nothing.")
            : null;
    }

    /// <summary>Chooses the pace the roadmap places by — for
    /// <paramref name="repository"/>, or globally for <c>null</c>. Returns
    /// <c>null</c> when it took and was saved, a refusal for a value that is not a
    /// pace source, and a warning when it took but could not be written for next
    /// time.</summary>
    public string? Choose(PaceSource source, string? repository = null)
    {
        if (!Enum.IsDefined(source)) return "That is not a pace the roadmap offers.";

        var current = Effective(_pace, repository);
        if (current.Source == source) return null;

        return Save(With(_pace, repository, current with { Source = source }));
    }

    /// <summary>The same setter over what a text field hands back, so the screen
    /// does not carry a second copy of the parsing rule. Invariant on purpose: the
    /// <c>number</c> input reports its value with a dot whatever the machine's
    /// locale is.</summary>
    public string? Set(string? typed, string? repository = null) =>
        TryParse(typed, out var storyPointsPerWeek)
            ? Set(storyPointsPerWeek, repository)
            : NotANumber;

    private const string NotANumber = "Give a pace as a number, like 5 or 7.5.";

    private static bool TryParse(string? typed, out decimal storyPointsPerWeek) =>
        decimal.TryParse(typed, PaceStyles, CultureInfo.InvariantCulture, out storyPointsPerWeek);

    /// <param name="restamp">False only for a backstop alias move, which carries data
    /// this device already held rather than making a new version of it.</param>
    private string? Save(Pace pace, bool restamp = true)
    {
        // Every change is a new version of the pace document, stamped past the one
        // held — see Next for why "now" alone is not enough.
        if (restamp) pace = pace with { UpdatedAt = Next(pace.UpdatedAt) };
        _pace = pace;

        string? error = null;

        try
        {
            File.WriteAllText(_path, JsonSerializer.Serialize(new PlanningVelocityDto
            {
                UpdatedAt = pace.UpdatedAt is { } stamp ? FormatStamp(stamp) : null,
                StoryPointsPerWeek = pace.StoryPointsPerWeek,
                // Written on every change, so a document that arrived without it —
                // from a build that predates it — carries it again from here. A store
                // that keeps no device week and was handed none has no week to say,
                // and never sends the default over somebody's own.
                WorkingWeek = _workingHours is not null || pace.WorkingWeek is not null
                    ? WorkingHoursSettingsStore.ToJson(WorkingWeek)
                    : null,
                Source = pace.Source.ToString(),
                // Left out while no repository has a pace of its own, so a reader who
                // never set one keeps the file's old shape.
                Repositories = pace.Repositories.Count == 0
                    ? null
                    : pace.Repositories.ToDictionary(
                        entry => entry.Key,
                        entry => (RepositoryPaceDto?)new RepositoryPaceDto
                        {
                            StoryPointsPerWeek = entry.Value.StoryPointsPerWeek,
                            Source = entry.Value.Source?.ToString()
                        },
                        StringComparer.Ordinal)
            }, JsonOptions));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = "Changed, but the pace couldn't be saved for next time.";
        }

        Changed?.Invoke();

        return error;
    }

    /// <summary>
    /// The stamp for a change: now, or one tick past the stamp held when that is not
    /// already later. A copy taken from a PC whose clock runs ahead carries a stamp
    /// this clock has not reached, and a change stamped with plain "now" would read as
    /// older than the pace it was made on — refused by the replica and overwritten by
    /// that pace on the next pull.
    /// </summary>
    private DateTimeOffset Next(DateTimeOffset? held)
    {
        var now = _time.GetUtcNow();
        return held is { } previous && now <= previous ? previous.AddTicks(1) : now;
    }

    // --- The replicated document (local ADR 0018) ---------------------------

    RoadmapReplicaDocument IRoadmapReplicaStore.Document => RoadmapReplicaDocument.Pace;

    /// <summary>The file as stored and its stamp, or <c>null</c> when there is no
    /// file — a reader who never set a pace has nothing to send, and never replaces
    /// another device's pace with the default of seven. Read from disk rather than
    /// from the published figure, because the document is the file's text, keys this
    /// build does not read included. A file that is not a JSON object is no document
    /// either: it reads as the default here, and sending it would ask the other
    /// devices to read it too.</summary>
    Task<RoadmapReplicaCopyDto?> IRoadmapReplicaStore.ReadAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (!File.Exists(_path)) return Task.FromResult<RoadmapReplicaCopyDto?>(null);

            var content = File.ReadAllText(_path);
            if (JsonNode.Parse(content) is not JsonObject document) return Task.FromResult<RoadmapReplicaCopyDto?>(null);

            // A file from before the stamp: when it was last written is when the
            // reader last set it.
            var stamp = StampOf(document)
                ?? new DateTimeOffset(File.GetLastWriteTimeUtc(_path), TimeSpan.Zero);

            return Task.FromResult<RoadmapReplicaCopyDto?>(new RoadmapReplicaCopyDto(content, stamp));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return Task.FromResult<RoadmapReplicaCopyDto?>(null);
        }
    }

    /// <summary>
    /// Replaces the file with another device's pace, keeping every key it carries and
    /// setting <c>updatedAt</c> to the stamp it arrived with, then publishes it as if
    /// the app had just started on it. Refused, with nothing written, for text that is
    /// not a JSON object or not one this store can read — a pace that cannot be read
    /// is never written over one that can.
    /// </summary>
    Task<bool> IRoadmapReplicaStore.TryWriteAsync(RoadmapReplicaCopyDto copy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(copy);

        JsonObject document;

        try
        {
            if (string.IsNullOrWhiteSpace(copy.Content)
                || JsonNode.Parse(copy.Content) is not JsonObject parsed
                || JsonSerializer.Deserialize<PlanningVelocityDto>(copy.Content, JsonOptions) is null)
            {
                return Task.FromResult(false);
            }

            document = parsed;
        }
        catch (JsonException)
        {
            return Task.FromResult(false);
        }

        // The one key this store owns the value of. Everything else is written as it
        // arrived, so a key a newer build added survives on this device.
        document["updatedAt"] = FormatStamp(copy.UpdatedAt);

        lock (_gate)
        {
            File.WriteAllText(_path, document.ToJsonString(JsonOptions));

            _pace = Read();

            // A copy carrying the week replaces the device's, at the inbound stamp. One
            // without it — an older build's — leaves the device's week alone, and that is
            // what placement reads until the next change writes the key back.
            if (_workingHours is not null && _pace.WorkingWeek is { } week)
            {
                _pullingOn = Environment.CurrentManagedThreadId;
                try
                {
                    _workingHours.Replace(week);
                }
                finally
                {
                    _pullingOn = 0;
                }
            }
        }

        Changed?.Invoke();

        return Task.FromResult(true);
    }

    // --- A relabelled repository (local ADR 0060 §3) --------------------------

    AliasKeyedStoreKind IRepositoryAliasKeyedStore.Kind => AliasKeyedStoreKind.Replicated;

    IReadOnlyCollection<string> IRepositoryAliasKeyedStore.HeldAliases() => [.. _pace.Repositories.Keys];

    /// <summary>
    /// Moves each named repository's own pace to its new alias, the whole mapping at
    /// once: the entries that stay are placed first, so a new alias that already keeps
    /// a pace keeps it, and a swap never runs one move into the other. Saved through
    /// <see cref="Save"/> only when an entry moved, so the stamp and
    /// <see cref="Changed"/> — which pushes the document — follow a real change only.
    /// </summary>
    Task<bool> IRepositoryAliasKeyedStore.MoveAliasesAsync(
        IReadOnlyDictionary<string, string> oldToNew,
        CancellationToken cancellationToken) =>
        ((IRepositoryAliasKeyedStore)this).MoveAliasesAsync(oldToNew, AliasMoveOrigin.Edit, cancellationToken);

    /// <summary>
    /// The move, saying why. An <see cref="AliasMoveOrigin.Edit"/> is a new version of
    /// the document, stamped now. A <see cref="AliasMoveOrigin.Backstop"/> keeps the
    /// document's stamp: a pace this device pulled loses to the editing device's newer
    /// document, rather than being sent back over it as the latest.
    /// <para>
    /// Under <see cref="_gate"/> with <see cref="IRoadmapReplicaStore.TryWriteAsync"/>,
    /// because it runs on the follower's thread: a pulled pace written between the read
    /// and the save would otherwise be overwritten.
    /// </para>
    /// </summary>
    Task<bool> IRepositoryAliasKeyedStore.MoveAliasesAsync(
        IReadOnlyDictionary<string, string> oldToNew,
        AliasMoveOrigin origin,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(oldToNew);
        cancellationToken.ThrowIfCancellationRequested();

        var mapping = Mapping(oldToNew);

        lock (_gate)
        {
            var pace = _pace;

            if (!pace.Repositories.Keys.Any(mapping.ContainsKey)) return Task.FromResult(false);

            var repositories = new Dictionary<string, RepositoryPace>(StringComparer.OrdinalIgnoreCase);

            foreach (var (alias, own) in pace.Repositories)
            {
                if (!mapping.ContainsKey(alias)) repositories[alias] = own;
            }

            foreach (var (alias, own) in pace.Repositories)
            {
                if (mapping.TryGetValue(alias, out var target)) repositories.TryAdd(target, own);
            }

            // A failed write keeps the move in memory and on screen; the follower has
            // nothing more it could do with the message.
            Save(pace with { Repositories = repositories }, restamp: origin == AliasMoveOrigin.Edit);
        }

        return Task.FromResult(true);
    }

    /// <summary>The mapping as this file keys it, with an alias mapped onto itself
    /// left out: that is no move.</summary>
    private static Dictionary<string, string> Mapping(IReadOnlyDictionary<string, string> oldToNew)
    {
        var mapping = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (from, to) in oldToNew)
        {
            if (Key(from) is { } old && Key(to) is { } target && !string.Equals(old, target, StringComparison.Ordinal))
            {
                mapping[old] = target;
            }
        }

        return mapping;
    }

    private static DateTimeOffset? StampOf(JsonObject document) =>
        document.TryGetPropertyValue("updatedAt", out var value)
        && value is JsonValue stamp
        && stamp.TryGetValue<string>(out var spelled)
            ? ParseStamp(spelled)
            : null;

    /// <summary>Round-trippable, invariant — the format a task's and the plan's
    /// stamps are written in, because it has to mean the same instant on another
    /// machine.</summary>
    private static string FormatStamp(DateTimeOffset stamp) => stamp.ToString("O", CultureInfo.InvariantCulture);

    /// <summary>A stamp as the file spells it, or <c>null</c> for one that is missing
    /// or unreadable — which then reads as the file's last-write time rather than
    /// costing the reader their pace.</summary>
    private static DateTimeOffset? ParseStamp(string? spelled) =>
        DateTimeOffset.TryParse(spelled, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var stamp)
            ? stamp
            : null;

    /// <summary>What the field shows — four decimals, no trailing zeroes, invariant,
    /// so a value committed and re-read is spelled the way it was stored.</summary>
    public static string Format(decimal storyPointsPerWeek) =>
        storyPointsPerWeek.ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary>Puts a pace through <see cref="Format"/> and back, which both caps it
    /// at four decimals and drops the trailing zeroes a decimal carries in its scale,
    /// so <c>2.50</c> and <c>2.5</c> become one value rather than two.</summary>
    private static decimal Normalize(decimal storyPointsPerWeek) =>
        decimal.Parse(Format(storyPointsPerWeek), PaceStyles, CultureInfo.InvariantCulture);

    /// <summary>The key a repository is kept under — trimmed and lower-cased, the way
    /// Settings keeps an alias — or <c>null</c> for the global pace.</summary>
    private static string? Key(string? repository) =>
        string.IsNullOrWhiteSpace(repository) ? null : repository.Trim().ToLowerInvariant();

    /// <summary>What <paramref name="repository"/> reads: its own entry, each half of
    /// it falling back to the global one where it holds none.
    /// <para>
    /// Except that <see cref="PaceSource.Set"/> is never inherited: it means "this
    /// scope's own typed pace, set by hand", and the global one is the heading's figure
    /// the default band's slider wrote. A repository that chose nothing reads
    /// <see cref="PaceSource.Manual"/> — its own last two weeks — rather than being
    /// drawn at a figure typed for another scope.
    /// </para></summary>
    private static Setting Effective(Pace pace, string? repository)
    {
        if (Key(repository) is not { } key) return new Setting(pace.StoryPointsPerWeek, pace.Source);

        var inherited = pace.Source == PaceSource.Set ? PaceSource.Manual : pace.Source;

        return pace.Repositories.TryGetValue(key, out var own)
            ? new Setting(own.StoryPointsPerWeek ?? pace.StoryPointsPerWeek, own.Source ?? inherited)
            : new Setting(pace.StoryPointsPerWeek, inherited);
    }

    /// <summary>The published figure with <paramref name="setting"/> as the global pace
    /// or as <paramref name="repository"/>'s — a new object, never an edit, so a reader
    /// holding the old one still sees the whole of it.</summary>
    private static Pace With(Pace pace, string? repository, Setting setting)
    {
        if (Key(repository) is not { } key)
        {
            return pace with { StoryPointsPerWeek = setting.StoryPointsPerWeek, Source = setting.Source };
        }

        var repositories = new Dictionary<string, RepositoryPace>(pace.Repositories, StringComparer.OrdinalIgnoreCase)
        {
            [key] = new RepositoryPace(setting.StoryPointsPerWeek, setting.Source)
        };

        return pace with { Repositories = repositories };
    }

    /// <summary>A pace as the file spells it, or <c>null</c> for one the setting
    /// cannot hold.</summary>
    private static decimal? PaceOf(decimal? perWeek) =>
        perWeek is { } typed && typed >= Smallest ? Normalize(typed) : null;

    /// <summary>A source as the file spells it, or <c>null</c> for one it does not
    /// name. Parsed by name and checked against the members, so a number spelled in
    /// the file or a name from a later version is not taken for a choice.</summary>
    private static PaceSource? SourceOf(string? spelled) =>
        Enum.TryParse<PaceSource>(spelled, ignoreCase: true, out var chosen)
        && Enum.IsDefined(chosen)
        && !int.TryParse(spelled, out _)
            ? chosen
            : null;

    /// <summary>
    /// A missing file, an unreadable one, a value that is not a number, and a number
    /// that is not positive all read as <see cref="Default"/>. A corrupt or
    /// unreachable preference must never stop the app from opening, and a velocity
    /// the roadmap cannot divide by is worse than one nobody chose. The pace and the
    /// source are read independently: a bad one does not cost the reader the other.
    /// </summary>
    private Pace Read()
    {
        try
        {
            if (!File.Exists(_path)) return Untouched();

            var dto = JsonSerializer.Deserialize<PlanningVelocityDto>(File.ReadAllText(_path), JsonOptions);

            // The week's spelling wins; a file only ever written in the day's is that
            // figure over seven days.
            var storyPointsPerWeek = PaceOf(dto?.StoryPointsPerWeek ?? dto?.StoryPointsPerDay * 7) ?? Default;

            // A number spelled in the file or a name from a later version reads as the
            // typed pace.
            var source = SourceOf(dto?.Source) ?? PaceSource.Manual;

            // A file from before the pace travelled has no stamp; when it was last
            // written is when the reader last set it (local ADR 0018).
            var updatedAt = ParseStamp(dto?.UpdatedAt)
                ?? new DateTimeOffset(File.GetLastWriteTimeUtc(_path), TimeSpan.Zero);

            return new Pace(storyPointsPerWeek, source, RepositoriesOf(dto?.Repositories), updatedAt)
            {
                WorkingWeek = WorkingHoursSettingsStore.FromJson(dto?.WorkingWeek)
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return Untouched();
        }
    }

    /// <summary>
    /// The repositories' own paces, as the file holds them. A half that is missing or
    /// cannot be read is left empty, so it reads the global one; an entry left with
    /// nothing of its own, or under a blank alias, is dropped, since it would read
    /// exactly as no entry does. Two keys differing only in case are one repository,
    /// and the first wins.
    /// </summary>
    private static Dictionary<string, RepositoryPace> RepositoriesOf(Dictionary<string, RepositoryPaceDto?>? written)
    {
        var repositories = new Dictionary<string, RepositoryPace>(StringComparer.OrdinalIgnoreCase);

        foreach (var (alias, entry) in written ?? [])
        {
            if (Key(alias) is not { } key || entry is null) continue;

            var own = new RepositoryPace(PaceOf(entry.StoryPointsPerWeek), SourceOf(entry.Source));
            if (own.StoryPointsPerWeek is null && own.Source is null) continue;

            repositories.TryAdd(key, own);
        }

        return repositories;
    }

    private static Pace Untouched() =>
        new(Default, PaceSource.Manual, new Dictionary<string, RepositoryPace>(StringComparer.OrdinalIgnoreCase));

    /// <summary>The published figure, as one object so that swapping it is atomic.
    /// See <see cref="_pace"/>. <see cref="Pace.Repositories"/> is never edited once
    /// published: a change builds a new dictionary. <see cref="Pace.UpdatedAt"/> is
    /// the document's stamp, <c>null</c> only while there is no file.</summary>
    private sealed record Pace(
        decimal StoryPointsPerWeek,
        PaceSource Source,
        IReadOnlyDictionary<string, RepositoryPace> Repositories,
        DateTimeOffset? UpdatedAt = null)
    {
        /// <summary>The working week the file carries, or <c>null</c> for a file
        /// without the key, or with one this build cannot read.</summary>
        public WorkingHours? WorkingWeek { get; init; }
    }

    /// <summary>A repository's own pace. A half that is <c>null</c> reads the global
    /// one — only ever the case for a hand-edited file, since a change writes both.</summary>
    private sealed record RepositoryPace(decimal? StoryPointsPerWeek, PaceSource? Source);

    /// <summary>A pace and a choice with nothing left to inherit: what a scope
    /// reads.</summary>
    private sealed record Setting(decimal StoryPointsPerWeek, PaceSource Source);

    /// <summary>
    /// Written as a JSON number, which is culture-free by the format's own rules —
    /// a dot, on every machine. Read as one too, and <see cref="JsonNumberHandling.AllowReadingFromString"/>
    /// also accepts it quoted, because this file is meant to be hand-editable and
    /// <c>"2.5"</c> is as reasonable a thing to type as <c>2.5</c>. A quoted
    /// <c>"2,5"</c> is still refused — it is not a JSON number in either spelling —
    /// and lands on the default rather than being read as <c>25</c>.
    /// </summary>
    private sealed class PlanningVelocityDto
    {
        /// <summary>When the pace was last set, round-trippable — the pace document's
        /// stamp (local ADR 0018). A string rather than an instant, so a stamp that
        /// will not parse costs the stamp and not the pace. Absent from a file written
        /// before the pace travelled.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? UpdatedAt { get; init; }

        [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
        public decimal? StoryPointsPerWeek { get; init; }

        /// <summary>The pace as it was kept before it was a week. Read, never
        /// written: nothing sets it, and a null is left out of the file.</summary>
        [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public decimal? StoryPointsPerDay { get; init; }

        /// <summary>A <see cref="PaceSource"/> name. A string rather than the enum,
        /// so a name this build does not know reads as the typed pace instead of
        /// failing the whole file and losing the pace with it.</summary>
        public string? Source { get; init; }

        /// <summary>Per repository alias, its own pace. Absent from a file written
        /// before repositories had one, and from any file where none has.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, RepositoryPaceDto?>? Repositories { get; init; }

        /// <summary>The person's working week, in the shape working-hours.json holds
        /// (local ADR 0019, §3). A node rather than a typed shape, so a week this build
        /// cannot read costs the week and not the pace. Absent from a file written
        /// before the week travelled.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public JsonNode? WorkingWeek { get; init; }
    }

    /// <summary>One repository's entry, spelled as the global pace is and read as
    /// forgivingly.</summary>
    private sealed class RepositoryPaceDto
    {
        [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public decimal? StoryPointsPerWeek { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Source { get; init; }
    }
}
