using System.Data;
using System.Globalization;

using Backlog.Infrastructure.Sqlite;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks.Domain;

using Microsoft.Data.Sqlite;

using static Backlog.Modules.Work.Tasks.Storage.TaskColumnValues;

namespace Backlog.Modules.Work.Tasks.Storage;

/// <summary>
/// <see cref="ITaskReads"/> over the <c>tasks</c> table of <c>backlog.db</c>: each read selects the
/// columns its query answers and projects them into that query's response, and never builds a
/// <see cref="TaskItem"/>. It follows a workspace root somebody can move while the app runs, as
/// <see cref="RootedSqliteTaskRepository"/> does, by reading the root on each call.
/// </summary>
/// <remarks>
/// It writes no task, begins no transaction of its own and tracks nothing. It opens the file the way
/// the repository's reads open it — bringing an old file's schema up to date on first open, as they
/// do — so a command that reads after its own write, inside its unit of work, reads that write.
/// Where the aggregate works a value out as it loads a row, the projection writes the same working
/// out, and <c>SqliteTaskReadsTests</c> compares the two on the same rows.
/// Decision: local ADR 0085 §6; app-defaults ADR 0005 (read side).
/// </remarks>
public sealed class SqliteTaskReads(Func<string> currentRootDirectory) : ITaskReads
{
    // The columns TaskView holds, and with them the ordinals ReadView reads. Not
    // recurrence_source_id, usage_events, updated_at or deleted_at: no TaskView field
    // carries them.
    private const string ViewColumns =
        "id, title, content_md, type, status, priority, sort_order, area, created_at, source_inbox_id, " +
        "due_on, remind_at, recurrence, in_my_day_on, view, tags, repo_ids, depends_on, sub_items, projections, " +
        "effort, import_plan_id, import_item_id, attachment_path, completed_on, started_on, devbook_refs, " +
        "blocked_since, source_ref, agenda_at, agenda_minutes, planned_hours, source_notification_id, " +
        "waiting_for, follow_up_on";

    // The rank order ITaskRepository.ListAsync answers in: hand-ranked first, then newest first.
    private const string RankOrder = "ORDER BY sort_order, created_at DESC";

    private readonly Func<string> _currentRootDirectory =
        currentRootDirectory ?? throw new ArgumentNullException(nameof(currentRootDirectory));

    /// <summary>The database the reads are pointed at right now.</summary>
    public string DatabasePath => SqliteDatabaseFile.PathFor(_currentRootDirectory());

    public async Task<IReadOnlyList<TaskView>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {ViewColumns} FROM tasks WHERE deleted_at IS NULL {RankOrder};";

        var views = new List<TaskView>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            views.Add(ReadView(reader));
        }

        return views;
    }

    public async Task<TaskView?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {ViewColumns} FROM tasks WHERE id = $id AND deleted_at IS NULL;";
        command.Parameters.AddWithValue("$id", id.ToString());

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? ReadView(reader) : null;
    }

    public async Task<DateTimeOffset?> GetVersionAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT updated_at, created_at FROM tasks WHERE id = $id AND deleted_at IS NULL;";
        command.Parameters.AddWithValue("$id", id.ToString());

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) return null;

        var updatedAt = Text(reader, 0);
        var createdAt = reader.GetString(1);

        // The stamp the repository hands a loaded task as its version: updated_at, or
        // created_at on a row from before that column, and only when it writes back as the
        // same text — a save is compared as text, so a stamp that would not is no version.
        var stored = updatedAt ?? createdAt;
        var stamp = ParseInstant(updatedAt) ?? ParseCreatedAt(createdAt);

        return string.Equals(stamp.ToString("O", CultureInfo.InvariantCulture), stored, StringComparison.Ordinal)
            ? stamp
            : null;
    }

    public async Task<int> CountAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM tasks WHERE deleted_at IS NULL;";

        return Convert.ToInt32(
            await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false),
            CultureInfo.InvariantCulture);
    }

    public async Task<IReadOnlyList<ListDisconnectedSources.Row>> ListLinkedAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        // Every live task, not only the linked ones: a task waiting on a linked one counts too.
        command.CommandText =
            $"SELECT id, status, source_ref, updated_at, created_at, depends_on FROM tasks WHERE deleted_at IS NULL {RankOrder};";

        var rows = new List<ListDisconnectedSources.Row>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            rows.Add(new ListDisconnectedSources.Row(
                Guid.Parse(reader.GetString(0)),
                EnumMap.ParseStatus(reader.GetString(1)),
                TaskPayloads.ReadSourceRef(Text(reader, 2)),
                ParseInstant(Text(reader, 3)) ?? ParseCreatedAt(reader.GetString(4)),
                DependsOn(Text(reader, 5))));
        }

        return rows;
    }

    public async Task<IReadOnlyList<ListDeletedLinkedSources.Row>> ListDeletedLinkedAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT source_ref, updated_at, created_at FROM tasks " +
            "WHERE deleted_at IS NOT NULL AND source_ref IS NOT NULL ORDER BY deleted_at;";

        var rows = new List<ListDeletedLinkedSources.Row>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            // A reference that does not read is no reference, as the repository reads it.
            if (TaskPayloads.ReadSourceRef(Text(reader, 0)) is not { } source) continue;

            rows.Add(new ListDeletedLinkedSources.Row(
                source,
                ParseInstant(Text(reader, 1)) ?? ParseCreatedAt(reader.GetString(2))));
        }

        return rows;
    }

    private Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken) =>
        SqliteTaskRepository.OpenForReadsAsync(DatabasePath, cancellationToken);

    // --- The TaskView projection -------------------------------------------

    /// <summary>Ordinals into <see cref="ViewColumns"/>.</summary>
    private static class V
    {
        public const int Id = 0, Title = 1, ContentMd = 2, Type = 3, Status = 4, Priority = 5;
        public const int SortOrder = 6, Area = 7, CreatedAt = 8, SourceInboxId = 9;
        public const int DueOn = 10, RemindAt = 11, Recurrence = 12, InMyDayOn = 13, View = 14;
        public const int Tags = 15, RepoIds = 16, DependsOn = 17, SubItems = 18, Projections = 19;
        public const int Effort = 20, ImportPlanId = 21, ImportItemId = 22, AttachmentPath = 23;
        public const int CompletedOn = 24, StartedOn = 25, DevbookReferences = 26, BlockedSince = 27;
        public const int SourceRef = 28, AgendaAt = 29, AgendaMinutes = 30, PlannedHours = 31;
        public const int SourceNotificationId = 32, WaitingFor = 33, FollowUpOn = 34;
    }

    /// <summary>
    /// One row as <see cref="TaskView"/>, holding what the aggregate would hold had it loaded the
    /// row: each value below that is not read straight off its column is what a
    /// <see cref="TaskItem"/> setter makes of it on the way in, so a query answers what it
    /// answered when it read through the aggregate.
    /// </summary>
    private static TaskView ReadView(IDataRecord row)
    {
        var id = Guid.Parse(row.GetString(V.Id));
        var title = row.GetString(V.Title);
        if (string.IsNullOrWhiteSpace(title))
        {
            // As the repository refuses it: a task has a title, so a row without one fails the read.
            throw new InvalidDataException($"Task {id} is stored without a title.");
        }

        var inMyDayOn = ParseDate(Text(row, V.InMyDayOn));

        // Counted the way TaskItem counts: every sub-item, and the ones whose status reads Done.
        // A sub-item the aggregate would refuse to load fails the read as the repository fails it.
        var subItems = TaskPayloads.Read<SubItemPayload>(Text(row, V.SubItems));
        if (subItems.FirstOrDefault(subItem => !Guid.TryParse(subItem.Id, out _) || string.IsNullOrWhiteSpace(subItem.Title)) is { } refused)
        {
            throw new InvalidDataException($"Task {id} is stored with a sub-item the task refuses: '{refused.Id}'.");
        }

        var completed = subItems.Count(subItem => EnumMap.ParseSubItemStatus(subItem.Status) == SubItemStatus.Done);

        var effort = Int(row, V.Effort);
        if (effort < 0)
        {
            // As the repository refuses it (TaskRules.EffortIsNeverNegative): the row is wrong, not the read.
            throw new InvalidDataException($"Task {id} is stored with an effort the task refuses: {effort}");
        }

        return new TaskView(
            id,
            title,
            row.GetString(V.ContentMd),
            EnumMap.ParseType(row.GetString(V.Type)),
            EnumMap.ParsePriority(row.GetString(V.Priority)),
            EnumMap.ParseStatus(row.GetString(V.Status)),
            // TaskRules.BlankAreaIsUnfiled: trimmed, a blank is none.
            Blank(Text(row, V.Area)),
            TaskPayloads.Read<string>(Text(row, V.Tags)),
            row.GetInt32(V.SortOrder),
            subItems.Count,
            completed,
            [.. TaskPayloads.Read<ProjectionPayload>(Text(row, V.Projections))
                .Select(projection => new EntryProjectionDto(projection.RepoId, projection.ExternalId, projection.TargetType))],
            ParseDate(Text(row, V.DueOn)),
            // TaskItem.SetReminder: wall-clock intent, whatever kind the text read as.
            ParseWallClock(Text(row, V.RemindAt)) is { } remindAt ? DateTime.SpecifyKind(remindAt, DateTimeKind.Unspecified) : null,
            EntryTextParser.ParseRepeat(Text(row, V.Recurrence)),
            inMyDayOn,
            ParseDate(Text(row, V.CompletedOn)),
            DependsOn(Text(row, V.DependsOn)),
            EntryTextParser.ParseView(Text(row, V.View)),
            Attachment.From(Text(row, V.AttachmentPath)),
            effort,
            TaskPayloads.Read<string>(Text(row, V.RepoIds)),
            // TaskRules.PlanIdKeepsItsSigil: trimmed, a blank is none, the sigil kept.
            Blank(Text(row, V.ImportPlanId)),
            Blank(Text(row, V.ImportItemId)),
            ParseCreatedAt(row.GetString(V.CreatedAt)),
            ParseDate(Text(row, V.StartedOn)),
            Text(row, V.SourceInboxId),
            DevbookReferences(Text(row, V.DevbookReferences)),
            ParseDate(Text(row, V.BlockedSince)),
            TaskPayloads.ReadSourceRef(Text(row, V.SourceRef)),
            // TaskRules.AgendaTimeNeedsMyDay: no My Day, no time in it.
            inMyDayOn is null ? null : AgendaTime.FromWire(Text(row, V.AgendaAt), Int(row, V.AgendaMinutes)),
            PlannedHours(Text(row, V.PlannedHours)),
            ParseGuid(Text(row, V.SourceNotificationId)),
            WaitingFor.From(Text(row, V.WaitingFor), ParseDate(Text(row, V.FollowUpOn))));
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>As <see cref="TaskItem.SetDependsOn"/> keeps them: trimmed, no blanks, each id once.</summary>
    private static List<string> DependsOn(string? json) =>
    [
        .. TaskPayloads.Read<string>(json)
            .Select(dependency => (dependency ?? string.Empty).Trim())
            .Where(dependency => dependency.Length > 0)
            .Distinct(StringComparer.Ordinal)
    ];

    /// <summary>As the repository loads them: a value that names no page is dropped, then each is
    /// normalised and kept once (<see cref="TaskItem.SetDevbookReferences"/>).</summary>
    private static List<string> DevbookReferences(string? json) =>
    [
        .. TaskPayloads.Read<string>(json)
            .Where(reference => TaskDevbookReference.TryParse(reference, out _))
            .Select(reference => TaskDevbookReference.Parse(reference).Value)
            .Distinct(StringComparer.Ordinal)
    ];

    /// <summary>As the repository loads them: a block out of range is dropped, a later block on a
    /// day wins (TaskRules.OnePlannedHoursFigureADay), in date order.</summary>
    private static List<PlannedHoursDto> PlannedHours(string? json)
    {
        var byDay = new SortedDictionary<DateOnly, PlannedHoursBlock>();
        foreach (var payload in TaskPayloads.ReadPlannedHours(json))
        {
            if (PlannedHoursBlock.TryCreate(payload.On, payload.Hours) is { } block) byDay[block.On] = block;
        }

        return [.. byDay.Values.Select(block => new PlannedHoursDto(block.On, block.Hours))];
    }
}
