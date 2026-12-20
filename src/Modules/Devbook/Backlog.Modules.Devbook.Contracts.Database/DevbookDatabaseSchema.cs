namespace Backlog.Modules.Devbook.Contracts.Database;

/// <summary>
/// The devbook database's contract as this side states it: the version it understands,
/// the DDL it builds with — <c>tools/devbook/devbook-schema.sql</c>, embedded, one text for
/// both writers (local ADR 0089 §7) — and the tables it reads. A reader that does not
/// recognise <see cref="Version"/> reads Markdown; no migrations, the database is rebuilt.
/// </summary>
public static class DevbookDatabaseSchema
{
    /// <summary>The one <c>schemaVersion</c> this reader understands and this
    /// builder writes — the <c>schema-version</c> line of <c>devbook-schema.sql</c>.</summary>
    public const int Version = 9;

    /// <summary>The embedded resource holding <c>devbook-schema.sql</c>.</summary>
    internal const string DdlResourceName = "Backlog.Infrastructure.Devbook.devbook-schema.sql";

    private static readonly Lazy<string> DdlText = new(() =>
    {
        using var stream = typeof(DevbookDatabaseSchema).Assembly.GetManifestResourceStream(DdlResourceName)
            ?? throw new InvalidOperationException($"The embedded schema {DdlResourceName} is missing from the assembly.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    });

    /// <summary>Every table, virtual table and index of the database, exactly as
    /// <c>tools/devbook/devbook-schema.sql</c> holds them.</summary>
    public static string Ddl => DdlText.Value;

    /// <summary>The generator's <c>meta</c> key for the version.</summary>
    public const string SchemaVersionKey = "schemaVersion";

    /// <summary>The generator's <c>meta</c> key for when the file was written.
    /// The JSON artifacts carry no timestamp so CI can diff them; the database is
    /// never diffed, so a timestamp is free and it is what a reader with no
    /// per-file hash falls back to.</summary>
    public const string GeneratedAtKey = "generatedAt";

    /// <summary>The generator's <c>meta</c> key naming what wrote the file.</summary>
    public const string GeneratedByKey = "generatedBy";

    /// <summary>The generator's <c>meta</c> key for the scopes the file covers.</summary>
    public const string ScopesKey = "scopes";

    /// <summary>The repository-wide scope, as <c>outline_entry.scope</c> spells
    /// it — <c>REPO_SCOPE</c> on the writing side.</summary>
    public const string RepositoryScope = ".";

    /// <summary>
    /// Every table this reader reads from, named so a contract test can assert
    /// the writer still creates each one and that a row put in each comes back
    /// out. <c>chapter_fts</c> is absent on purpose: <c>DevbookSchemaContractTests</c> pins
    /// it, and FTS5 in the shipped SQLite, separately.
    /// </summary>
    public static IReadOnlyList<string> ReadTables { get; } =
    [
        "meta",
        "node",
        "node_attribute",
        "edge",
        "outline_entry",
        "chapter",
        "demo",
        "demo_link",
        "problem"
    ];
}
