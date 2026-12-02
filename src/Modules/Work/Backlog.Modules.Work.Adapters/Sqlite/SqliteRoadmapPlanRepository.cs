using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

using Backlog.Infrastructure.Sqlite.Changes;
using Backlog.Modules.Work.Plans;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.Modules.Work.Plans.DomainModels;

using Microsoft.Data.Sqlite;

using Backlog.Infrastructure.Sqlite;

namespace Backlog.Modules.Work.Adapters.Sqlite;

/// <summary>
/// Local-first <see cref="IRoadmapPlanRepository"/> that keeps the whole plan in one
/// row of the same SQLite database the tasks live in. Fully offline; no cloud
/// dependency.
/// <para>
/// The plan used to be <c>_roadmap/plan.json</c> under the storage root. It moved
/// here for the reason local ADR 0005 gives for the tasks: a single file under a
/// root somebody may have pointed at a synced folder is a file a sync product will
/// happily conflict, and one database is one thing to back up and one protocol to
/// keep correct rather than two.
/// </para>
/// <para>
/// One table, one row. The plan is one consistency boundary — a dependency edge is
/// only valid with respect to every other node — so there is no half of it worth
/// storing on its own, and a row per item would buy indexing for a shape nothing
/// ever queries into. That is the same argument <c>TaskPayloads</c> makes for the
/// task's owned collections, one level up.
/// </para>
/// <para>
/// The write no longer has to be made atomic by hand. The file version serialized to
/// a temporary file and moved it over the previous one, because a torn write would
/// have cost the whole plan rather than one entry; a single UPSERT is atomic
/// already, and is strictly stronger than the move ever was.
/// </para>
/// <para>
/// What the move costs, stated plainly: the plan is no longer a file anybody can open
/// in an editor. The byte-order-mark rule and the hand-editability the JSON file was
/// shaped around went with it. The stored document keeps its shape, so a plan pulled
/// out with <c>sqlite3</c> still reads as the same JSON — but editing it is now a job
/// for the app.
/// </para>
/// <para>
/// <b>The row is also the document that travels.</b> Local ADR 0018 replicates the
/// plan between a person's devices as one whole document, and this row already is
/// that document: <see cref="ReadAsync"/> hands out the stored text and its stamp,
/// and <see cref="TryWriteAsync"/> takes another device's copy verbatim at the stamp
/// it arrived with. Verbatim rather than through the aggregate, so a field a newer
/// build wrote survives on disk here even though this build cannot read it.
/// </para>
/// </summary>
public sealed class SqliteRoadmapPlanRepository : IRoadmapPlanRepository, IRoadmapReplicaStore
{
    /// <summary>The row's identity. One workspace plans one roadmap, so the id is a
    /// constant rather than something to look up — it exists to give the UPSERT below
    /// a conflict target, the same way a task's id does.</summary>
    public const string PlanRowId = "plan";

    private readonly string _databasePath;
    private readonly TimeProvider _clock;

    /// <summary>Creates a repository over the database in the given folder, or in the
    /// default per-user app-data folder (<c>%LOCALAPPDATA%\Backlog</c>) when null. The
    /// same root the tasks use, and the same file inside it.</summary>
    /// <param name="clock">The clock a write is stamped from (app-defaults ADR 0005); the
    /// system's when not given.</param>
    public SqliteRoadmapPlanRepository(string? rootDir = null, TimeProvider? clock = null)
    {
        var root = rootDir ?? SqliteDatabaseFile.DefaultRoot;

        _databasePath = SqliteDatabaseFile.PathFor(root);
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>The database file this repository reads and writes — the same one
    /// <see cref="SqliteTaskRepository"/> uses.</summary>
    public string DatabasePath => _databasePath;

    public async Task<RoadmapPlan> LoadAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT document FROM work_plan WHERE id = $id;";
        command.Parameters.AddWithValue("$id", PlanRowId);

        var document = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
        if (string.IsNullOrWhiteSpace(document)) return RoadmapPlan.Empty();

        try
        {
            return JsonSerializer.Deserialize<RoadmapPlanDocument>(document, RoadmapPlanDocument.JsonOptions)
                ?.ToPlan()
                ?? RoadmapPlan.Empty();
        }
        catch (JsonException)
        {
            // A stored document that will not parse must never stop the app from
            // opening, and it is deliberately not rewritten or deleted either: an
            // empty plan is shown and the row stays exactly as it is. Overwriting here
            // would turn a bad write into data loss — the same trade the file version
            // made, and the reason it survives the move.
            return RoadmapPlan.Empty();
        }
    }

    public Task SaveAsync(RoadmapPlan plan, CancellationToken cancellationToken = default) =>
        WriteAsync(plan, keepStamp: false, cancellationToken);

    /// <summary>Writes the plan at the stamp the row already carries, or as a new one
    /// when there is no row: a repository-alias backstop move (local ADR 0060 §3), which
    /// must not read as a newer version of the replicated document.</summary>
    public Task SaveKeepingStampAsync(RoadmapPlan plan, CancellationToken cancellationToken = default) =>
        WriteAsync(plan, keepStamp: true, cancellationToken);

    private async Task WriteAsync(RoadmapPlan plan, bool keepStamp, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var document = JsonSerializer.Serialize(
            RoadmapPlanDocument.From(plan), RoadmapPlanDocument.JsonOptions);

        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);

        // Round-trippable, and the same format a task's timestamps use, because it has
        // to mean the same thing: an instant that survives a read on another machine
        // unchanged. It was written from the table's first day so that replicating the
        // plan (local ADR 0018) found no generation of rows to back-seed, the way the
        // tasks table had to back-seed its own from created_at.
        //
        // Never at or before the stamp the row already has. A copy taken from a PC
        // whose clock runs ahead carries a stamp this clock has not reached, and an
        // edit stamped with plain "now" would then read as older than the plan it was
        // made on — refused by the replica, and overwritten by that plan on the next
        // pull. One tick past it keeps the edit the later version.
        var stamp = _clock.GetUtcNow();
        if (await StampAsync(connection, cancellationToken).ConfigureAwait(false) is { } held)
        {
            if (keepStamp) stamp = held;
            else if (stamp <= held) stamp = held.AddTicks(1);
        }

        await using var journal = await ChangeSetTransaction.BeginAsync(connection, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Transaction = journal.Transaction;

        // One statement for the first save and every later one alike: the plan is
        // written whole either way, so there is nothing for two code paths to
        // disagree about.
        command.CommandText =
            """
            INSERT INTO work_plan (id, document, updated_at)
            VALUES ($id, $document, $updated_at)
            ON CONFLICT(id) DO UPDATE SET
                document = excluded.document,
                updated_at = excluded.updated_at;
            """;

        command.Parameters.AddWithValue("$id", PlanRowId);
        command.Parameters.AddWithValue("$document", document);
        command.Parameters.AddWithValue("$updated_at", Format(stamp));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        await journal.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    // --- The replicated document (local ADR 0018) ---------------------------

    public RoadmapReplicaDocument Document => RoadmapReplicaDocument.Plan;

    /// <summary>The row's document and stamp exactly as stored, or <c>null</c> when
    /// no plan was ever saved here — a device that never planned has nothing to
    /// send.</summary>
    public async Task<RoadmapReplicaCopyDto?> ReadAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT document, updated_at FROM work_plan WHERE id = $id;";
        command.Parameters.AddWithValue("$id", PlanRowId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) return null;

        var document = reader.GetString(0);
        if (string.IsNullOrWhiteSpace(document)) return null;

        return new RoadmapReplicaCopyDto(document, Parse(reader.GetString(1)));
    }

    /// <summary>
    /// Stores another device's plan verbatim, at the stamp it arrived with — not this
    /// machine's clock, which would make the copy look newer than it is.
    /// <para>
    /// Refused, with nothing written, when the text is not a plan document: not JSON,
    /// not an object, no numeric <c>version</c> — every document this repository has
    /// ever written carries one — or a shape <see cref="LoadAsync"/> could not read.
    /// The trade <see cref="LoadAsync"/> makes, one step earlier: a plan is never
    /// overwritten with something unreadable.
    /// </para>
    /// </summary>
    public async Task<bool> TryWriteAsync(RoadmapReplicaCopyDto copy, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(copy);

        if (!IsPlanDocument(copy.Content)) return false;

        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var journal = await ChangeSetTransaction.BeginAsync(connection, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Transaction = journal.Transaction;

        command.CommandText =
            """
            INSERT INTO work_plan (id, document, updated_at)
            VALUES ($id, $document, $updated_at)
            ON CONFLICT(id) DO UPDATE SET
                document = excluded.document,
                updated_at = excluded.updated_at;
            """;

        command.Parameters.AddWithValue("$id", PlanRowId);
        command.Parameters.AddWithValue("$document", copy.Content);
        command.Parameters.AddWithValue("$updated_at", Format(copy.UpdatedAt));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        await journal.CommitAsync(cancellationToken).ConfigureAwait(false);

        return true;
    }

    private static bool IsPlanDocument(string content)
    {
        if (string.IsNullOrWhiteSpace(content)) return false;

        try
        {
            if (JsonNode.Parse(content) is not JsonObject root
                || !root.TryGetPropertyValue("version", out var version)
                || version is not JsonValue number
                || !number.TryGetValue<int>(out _))
            {
                return false;
            }

            return JsonSerializer.Deserialize<RoadmapPlanDocument>(content, RoadmapPlanDocument.JsonOptions) is not null;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static async Task<DateTimeOffset?> StampAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT updated_at FROM work_plan WHERE id = $id;";
        command.Parameters.AddWithValue("$id", PlanRowId);

        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is string stored
            ? Parse(stored)
            : null;
    }

    private static string Format(DateTimeOffset stamp) => stamp.ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset Parse(string stored) =>
        DateTimeOffset.Parse(stored, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    // --- Schema -------------------------------------------------------------

    /// <summary>Creates the database and this table if they are not there yet. Called
    /// on the way into every operation; the setup itself runs only on a file not yet
    /// stamped with this <see cref="Schema"/>, for the reasons
    /// <see cref="SqliteSchema.OpenAsync"/> gives.
    /// <para>
    /// This repository creates <em>only</em> its own table, and the task repository
    /// only creates its own. Inherited ADR 0014 puts persistence in the hands of the
    /// module that owns the data, and one adapter running another module's DDL would
    /// be the first crack in that — the two tables share a file, not an owner.
    /// </para>
    /// <para>
    /// Note which record covers this. Local ADR 0006 names three permitted shapes and
    /// all three are column-level — add a nullable column, seed it, rewrite a retired
    /// value — so creating a table is not one of them. It is covered by local ADR 0003
    /// instead, which put the schema statements behind idempotent <c>IF NOT EXISTS</c>
    /// DDL run on any open the file is not yet stamped for. An existing <c>backlog.db</c> full of tasks gains this
    /// table and loses nothing.
    /// </para></summary>
    private static Task<SqliteConnection> OpenAsync(string databasePath, CancellationToken cancellationToken) =>
        SqliteJournal.OpenJournalledAsync(databasePath, Schema, JournalSchema, cancellationToken);

    /// <summary>The kind the change journal records a plan revision under. It was
    /// <see cref="LegacyJournalKind"/> before Tasks and Roadmap Planning merged into Work
    /// (local ADR 0073 §10); revisions written then keep that kind, and
    /// <see cref="Changes.SqliteChangeRestore"/> still restores them.</summary>
    internal const string JournalKind = "work-plan";

    /// <summary>The kind plan revisions carried before the rename.</summary>
    internal const string LegacyJournalKind = "roadmap-plan";

    /// <summary>The triggers that write a <c>work-plan</c> revision for every write
    /// of the plan row (local ADR 0071 §2), its before-image the whole stored
    /// document.</summary>
    internal static readonly SqliteSchemaDefinition JournalSchema = new(
        owner: "journal:work_plan",
        ddl: SqliteJournal.Triggers("work_plan", JournalKind, ["id", "document", "updated_at"]));

    // No index. The table holds one row and every read is by primary key, so
    // there is nothing an index could accelerate.
    //
    // The table was roadmap_plan, stamped under the owner roadmap, before Tasks and
    // Roadmap Planning merged into Work (local ADR 0073 §10). A file that still has it
    // has its row copied over on the first open, and the old table stays behind unread:
    // ADR 0006 adds and never drops.
    internal static readonly SqliteSchemaDefinition Schema = new(
        owner: "work_plan",
        ddl: """
            CREATE TABLE IF NOT EXISTS work_plan (
                id         TEXT PRIMARY KEY NOT NULL,
                document   TEXT NOT NULL,
                -- NOT NULL, unlike the tasks table's updated_at. That one had to
                -- tolerate null because ALTER TABLE added it to a table that
                -- already had rows; this column ships with its table, so there has
                -- never been a row without one. ADR 0006's nullable-always rule is
                -- about columns added to a populated table, and this is not one.
                updated_at TEXT NOT NULL
            );
            """,
        renamedTables: [new SqliteRenamedTable("roadmap_plan", "work_plan", ["id", "document", "updated_at"])]);
}
