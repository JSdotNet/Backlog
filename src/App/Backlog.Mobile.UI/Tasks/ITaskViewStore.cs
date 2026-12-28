namespace Backlog.Mobile.UI.Tasks;

/// <summary>
/// The phone's <c>task_view</c>: the fold of the task feed, and the cursor the
/// next pull resumes from. A projection, not a repository — it keeps what the
/// replica said and one kind of row of the phone's own, a task added here and
/// not yet pulled back.
/// </summary>
public interface ITaskViewStore
{
    /// <summary>Every row, tombstones included. Synchronous for the reason the
    /// cached inbox is: the list is drawn before the service is asked anything,
    /// and a first render cannot await.</summary>
    IReadOnlyList<TaskViewRow> ReadRows();

    /// <summary>Where the next pull starts, or null for the beginning.</summary>
    string? ReadCursor();

    /// <summary>Writes <paramref name="rows"/> over whatever is kept for their ids
    /// and, when <paramref name="cursor"/> is given, moves the cursor — in one
    /// transaction, so a page is never half kept.</summary>
    Task SaveAsync(IReadOnlyList<TaskViewRow> rows, string? cursor = null, CancellationToken cancellationToken = default);

    /// <summary>As <see cref="SaveAsync(IReadOnlyList{TaskViewRow}, string?, CancellationToken)"/>,
    /// and, when <paramref name="preferences"/> is given, writes it over the one kept —
    /// in the same transaction as the page's rows and cursor, so a pull cut short never
    /// keeps a cursor past a preferences document it did not keep
    /// (.devbook/architecture/adr/0088 §9).</summary>
    Task SaveAsync(IReadOnlyList<TaskViewRow> rows, string? cursor, MyDayPreferencesDocument? preferences, CancellationToken cancellationToken = default);

    /// <summary>As <see cref="SaveAsync(IReadOnlyList{TaskViewRow}, string?, MyDayPreferencesDocument?, CancellationToken)"/>,
    /// and, when <paramref name="roadmapPlan"/> is given, writes it over the plan document
    /// kept — in the same transaction, for the same reason (local ADR 0097 §15).</summary>
    Task SaveAsync(
        IReadOnlyList<TaskViewRow> rows,
        string? cursor,
        MyDayPreferencesDocument? preferences,
        RoadmapPlanCopy? roadmapPlan,
        CancellationToken cancellationToken = default);

    /// <summary>The My Day preferences last pulled, or null when no desktop has sent
    /// any. Synchronous for the reason <see cref="ReadRows"/> is.</summary>
    MyDayPreferencesDocument? ReadMyDayPreferences();

    /// <summary>The roadmap plan document last pulled, or null when no desktop has sent
    /// one. Synchronous for the reason <see cref="ReadRows"/> is.</summary>
    RoadmapPlanCopy? ReadRoadmapPlan();

    /// <summary>Forgets the cursor, so the next pull starts from the beginning.
    /// The rows stay: a full pull folds over them to the same result.</summary>
    Task ResetCursorAsync(CancellationToken cancellationToken = default);
}
