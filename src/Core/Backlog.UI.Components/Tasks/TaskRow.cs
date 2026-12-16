namespace Backlog.UI.Components.Tasks;

/// <summary>
/// One row in a task list, as <see cref="TaskListView"/> needs to know it: a task, not
/// an entry, so the shape fits a backlog entry, a checklist item, or a step under either.
/// </summary>
/// <param name="Id">Unique within the list, and what every callback reports.</param>
/// <param name="Title">The line the reader is here for.</param>
/// <param name="Done">Whether it is finished.</param>
/// <param name="Important">The star, an axis apart from done.</param>
/// <param name="InMyDay">Picked for today; not a due date.</param>
/// <param name="Group">The quiet line under the title — which list it came from,
/// a folder, a source.</param>
/// <param name="Due">When it is due, already formatted by the host.</param>
/// <param name="Reminder">A set reminder, already formatted.</param>
/// <param name="Repeats">Whether it recurs.</param>
/// <param name="StepsDone">How many steps are finished, when it has steps.</param>
/// <param name="StepCount">How many steps there are; zero means none, and the counter
/// is left off.</param>
/// <param name="Note">Whether a note hangs off it; the note itself is the host's to show.</param>
/// <param name="Tags">What it is filed under, drawn as chips.</param>
/// <param name="Body">The rest of the task in markdown, read by the product's own
/// parser; null, the ordinary case, draws no body.</param>
/// <param name="DependsOn">The ids this task waits on, in no particular order; what
/// they work out to is <see cref="TaskChain"/>'s, since a row cannot see its siblings.</param>
/// <param name="Status">Where the task has got to, as the word to show, formatted by the
/// host and drawn as a badge beside the title, as <see cref="TaskPanel"/> does; null
/// leaves the badge off.</param>
/// <param name="Kind">What kind of thing this is, as the host's glyph and word, drawn
/// as the glyph alone first on the metadata line (see <see cref="Details"/>); null
/// leaves it off.</param>
/// <param name="MarkedBlocked">Whether a person marked the task blocked by hand — not the
/// <see cref="TaskReadiness.Blocked"/> <see cref="TaskChain"/> derives. The circle stays a
/// control and the chain still counts it ready, but the copy button is refused.
/// Feature: .devbook/domain/work/features.task.md#marking-a-task-blocked</param>
/// <param name="Source">Where a linked task came from, or null for local work. The
/// row draws its <see cref="SourceBadge"/> beside the title's controls and its
/// flags on the metadata line, after a hand-set block and ahead of where the task
/// is filed — see <see cref="Details"/>.</param>
public sealed record TaskRow(
    string Id,
    string Title,
    bool Done = false,
    bool Important = false,
    bool InMyDay = false,
    string? Group = null,
    string? Due = null,
    string? Reminder = null,
    bool Repeats = false,
    int StepsDone = 0,
    int StepCount = 0,
    bool Note = false,
    IReadOnlyList<string>? Tags = null,
    string? Body = null,
    IReadOnlyList<string>? DependsOn = null,
    string? Status = null,
    TaskKind? Kind = null,
    bool MarkedBlocked = false,
    TaskSource? Source = null)
{
    public bool HasSteps => StepCount > 0;

    /// <summary>Whether there is more to this task than its title.</summary>
    public bool HasBody => !string.IsNullOrWhiteSpace(Body);

    public IReadOnlyList<string> TagList => Tags ?? [];

    /// <summary>The ids it waits on, or none. Never null, so a caller deriving a
    /// chain does not have to ask twice whether a row declared anything.</summary>
    public IReadOnlyList<string> DependsOnList => DependsOn ?? [];

    /// <summary>
    /// The metadata line, in the order a reader asks for it. Without a kind:
    /// where it came from, how far through it is, then when it has to happen.
    /// With one: the mark, then the step count and note as words alone — one
    /// statement — then where it came from and when it has to happen.
    /// A hand-set block follows the mark and precedes the source and the dates. A row
    /// with a <see cref="Body"/> carries the note. Absent facts are left out.
    /// </summary>
    /// <remarks>Rules: .devbook/design/interaction-guidelines.md#task-rows,
    /// .devbook/design/typography-and-layout.md#metadata-lines</remarks>
    public IReadOnlyList<TaskDetail> Details
    {
        get
        {
            var steps = HasSteps ? new TaskDetail(TaskDetailKind.Steps, $"{StepsDone} of {StepCount}") { LedByKind = Kind is not null } : null;
            var note = Note || HasBody ? new TaskDetail(TaskDetailKind.Note, "Note") { LedByKind = Kind is not null } : null;
            var marked = MarkedBlocked ? new TaskDetail(TaskDetailKind.MarkedBlocked, "Blocked") : null;
            IReadOnlyList<TaskDetail?> source = Source?.Flags ?? [];

            // With a kind, the mark and the facts about what is under the title
            // are one statement and open the line together; without one, the
            // content facts keep the places they always had.
            TaskDetail?[] details = Kind is not null
                ?
                [
                    new TaskDetail(TaskDetailKind.Kind, Kind.Name) { KindGlyph = Kind.Glyph },
                    steps,
                    note,
                    marked,
                    .. source,
                    Group is null ? null : new TaskDetail(TaskDetailKind.Group, Group),
                    InMyDay ? new TaskDetail(TaskDetailKind.MyDay, "My Day") : null,
                    Agenda is null ? null : new TaskDetail(TaskDetailKind.Agenda, Agenda),
                    Due is null ? null : new TaskDetail(TaskDetailKind.Due, Due),
                    Reminder is null ? null : new TaskDetail(TaskDetailKind.Reminder, Reminder),
                    Repeats ? new TaskDetail(TaskDetailKind.Repeat, RepeatLabel ?? "Repeats") : null
                ]
                :
                [
                    marked,
                    .. source,
                    Group is null ? null : new TaskDetail(TaskDetailKind.Group, Group),
                    InMyDay ? new TaskDetail(TaskDetailKind.MyDay, "My Day") : null,
                    Agenda is null ? null : new TaskDetail(TaskDetailKind.Agenda, Agenda),
                    steps,
                    Due is null ? null : new TaskDetail(TaskDetailKind.Due, Due),
                    Reminder is null ? null : new TaskDetail(TaskDetailKind.Reminder, Reminder),
                    Repeats ? new TaskDetail(TaskDetailKind.Repeat, RepeatLabel ?? "Repeats") : null,
                    note
                ];

            return
            [
                .. details
                    .Where(detail => detail is not null && !string.IsNullOrWhiteSpace(detail.Text))
                    .Select(detail => detail!)
            ];
        }
    }

    /// <summary>Where it sits in today's plan, already formatted — "10:45–11:30".
    /// Beside My Day on the line, because it is the time within that day and
    /// means nothing without it. Null leaves it off, which is every task without
    /// a slot and every task outside My Day.</summary>
    public string? Agenda { get; init; }

    /// <summary>How often it recurs, already said — "Weekly", "Every weekday".
    /// Null falls back to saying only that it does.</summary>
    public string? RepeatLabel { get; init; }
}

/// <summary>What kind of fact a metadata part is. The glyph follows from it, so
/// a caller cannot hand the row a date wearing an alarm clock.</summary>
public enum TaskDetailKind
{
    Group,

    /// <summary>What kind of thing the task is, in the host's glyph and word. The
    /// one detail drawn as its glyph alone, and the one whose glyph the host
    /// supplies — see <see cref="TaskKind"/>.</summary>
    Kind,

    MyDay,

    /// <summary>The block of today the task is planned into, start to end. A kind
    /// of its own rather than a reminder: a reminder is an alarm at one moment,
    /// this is a stretch of the day.</summary>
    Agenda,

    Steps,
    Due,
    Reminder,
    Repeat,
    Note,

    /// <summary>What the row is waiting on, named. Derived from the list rather
    /// than set on the row, because no row can see the others.</summary>
    Blocked,

    /// <summary>The row is in a dependency cycle, so nothing will ever unblock
    /// it. Said out loud rather than left to be worked out from a chain that
    /// never advances.</summary>
    Cycle,

    /// <summary>A person marked the task blocked by hand. A second kind beside
    /// <see cref="Blocked"/> rather than a reuse of it, because the two are
    /// different facts: that one is derived from the list and names what the row
    /// waits for, this one is set on the row by the host and names nothing —
    /// nothing derives it, and nothing about the chain reads it. See
    /// <see cref="TaskRow.MarkedBlocked"/>.</summary>
    MarkedBlocked,

    /// <summary>The source says the item cannot be worked on now, with its reason
    /// as the text. A third blocked beside <see cref="Blocked"/> and
    /// <see cref="MarkedBlocked"/>, because it is the source's word rather than the
    /// list's or the person's — see <see cref="TaskSource"/>.</summary>
    SourceBlocked,

    /// <summary>The item is gone from the source, so the task was archived.</summary>
    SourceRemoved,

    /// <summary>Done here while the source still holds the item open.</summary>
    SourceOpen,

    /// <summary>The task was finished here and the source would not finish its item,
    /// with the source's reason as the text.</summary>
    SourceWriteBackRefused,

    /// <summary>The item carried several plan labels; the first was kept.</summary>
    SourcePlanLabels
}

/// <summary>One part of a row's metadata line.</summary>
public sealed record TaskDetail(TaskDetailKind Kind, string Text)
{
    /// <summary>The glyph. Text rather than an icon set, because this library
    /// ships no icon font and one component needing one would need it
    /// everywhere.
    /// <para>
    /// Decided by the kind of fact, so a caller cannot hand the row a date
    /// wearing an alarm clock. The one exception is <see cref="TaskDetailKind.Kind"/>,
    /// whose values are the host's and so whose glyphs must be too: it reads
    /// <see cref="KindGlyph"/>, and that property means nothing on any other
    /// kind.
    /// </para></summary>
    public string Glyph => Kind switch
    {
        TaskDetailKind.Kind => KindGlyph ?? string.Empty,
        TaskDetailKind.MyDay => "☀",
        TaskDetailKind.Agenda => "🕒",
        TaskDetailKind.Steps => "≡",
        TaskDetailKind.Due => "🗓",
        TaskDetailKind.Reminder => "⏰",
        TaskDetailKind.Repeat => "🔁",
        TaskDetailKind.Note => "📝",
        TaskDetailKind.Blocked => "⏳",
        // Deliberately not the repeat glyph. A chain that loops and a task that
        // recurs are opposite facts, and one mark for both would say a broken
        // chain is a schedule.
        TaskDetailKind.Cycle => "↻",
        // A no-entry sign rather than the hourglass the wait wears. Waiting is
        // the chain saying another row is not finished; this is a person saying
        // something outside the list is in the way — two reasons a task is not
        // moving, and one mark for both would make the reader open the row to
        // learn which.
        TaskDetailKind.MarkedBlocked => "⛔",
        // The source's flags each say what disagrees with the source, so none of
        // them borrows a mark the list already spends on its own facts.
        TaskDetailKind.SourceBlocked => "🚧",
        TaskDetailKind.SourceRemoved => "⊘",
        TaskDetailKind.SourceOpen => "↗",
        // A warning sign: something the person asked for did not happen, which no
        // other flag says — the others record what the sync noticed.
        TaskDetailKind.SourceWriteBackRefused => "⚠",
        TaskDetailKind.SourcePlanLabels => "🏷",
        _ => string.Empty
    };

    /// <summary>What the glyph means, for anything that cannot see it. The glyph
    /// itself is aria-hidden — a screen reader announcing "alarm clock emoji"
    /// says less than "Reminder".</summary>
    public string Name => Kind switch
    {
        TaskDetailKind.Group => "List",
        TaskDetailKind.Kind => "Type",
        TaskDetailKind.MyDay => "In My Day",
        TaskDetailKind.Agenda => "Agenda time",
        TaskDetailKind.Steps => "Steps",
        TaskDetailKind.Due => "Due",
        TaskDetailKind.Reminder => "Reminder",
        TaskDetailKind.Repeat => "Repeats",
        TaskDetailKind.Blocked => "Waiting for",
        TaskDetailKind.Cycle => "Cycle",
        // Not "Blocked" again: the word drawn beside the glyph already says that,
        // and a screen reader would hear it twice. What the hidden prefix adds is
        // the one thing the word does not say — that a person set it, which is
        // what tells it apart from the chain's "Waiting for".
        TaskDetailKind.MarkedBlocked => "Marked by hand",
        TaskDetailKind.SourceBlocked => "Blocked at the source",
        TaskDetailKind.SourceRemoved => "Linked item",
        TaskDetailKind.SourceOpen => "Done here",
        TaskDetailKind.SourceWriteBackRefused => "Linked item",
        TaskDetailKind.SourcePlanLabels => "Linked item",
        _ => "Note"
    };

    /// <summary>The glyph a <see cref="TaskDetailKind.Kind"/> detail draws, handed
    /// in with the row's <see cref="TaskKind"/>. Ignored by every other kind.</summary>
    public string? KindGlyph { get; init; }

    /// <summary>Whether the words are for the tooltip and the screen reader only.
    /// True for the kind alone: its glyph is the fact, and the word would repeat
    /// it on every row. Every other detail shows its words because the glyph only
    /// says what kind of fact they are.</summary>
    public bool GlyphOnly => Kind is TaskDetailKind.Kind;

    /// <summary>Whether this detail's glyph is spoken for by the kind mark ahead
    /// of it. Set by <see cref="TaskRow.Details"/> on the facts about what is
    /// under the title — steps, a note — when the row has a kind: they then read
    /// as words alone after the mark, and the name is still said for a screen
    /// reader. Never set on a fact about time or a wait, whose glyph is what tells
    /// "Friday" from "09:00".</summary>
    public bool LedByKind { get; init; }

    /// <summary>Whether the row draws this detail's glyph: it has one, and nothing
    /// ahead of it on the line has taken its place.</summary>
    public bool DrawsGlyph => Glyph.Length > 0 && !LedByKind;

    /// <summary>What hovering says. The name of the fact, as for every detail — and
    /// for one drawn as a glyph alone, the value too, because a tooltip reading
    /// "Type" over a mark the reader could not place would be the question
    /// asked back.</summary>
    public string Title => GlyphOnly ? $"{Name}: {Text}" : Name;

    public string CssClass => $"task-item__detail task-item__detail--{Kind.ToString().ToLowerInvariant()}";
}

/// <summary>
/// What kind of thing a task is, as the host draws and names it — the mark on
/// the row and the word behind it.
/// </summary>
/// <param name="Glyph">The mark. A text glyph, on the same terms as every other
/// glyph on the metadata line: this library ships no icon font.</param>
/// <param name="Name">The word — "prompt", "task", "idea", "test" — already in the host's
/// own casing and language. Said in the tooltip and to a screen reader, never
/// drawn beside the glyph.</param>
public sealed record TaskKind(string Glyph, string Name);
