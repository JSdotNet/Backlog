using Microsoft.Extensions.Logging;

namespace Backlog.Infrastructure.Sqlite;

/// <summary>
/// One owner's setup of its tables in <c>backlog.db</c>, registered by the adapter that
/// owns them (local ADR 0074 §6): the schema definitions it opens with, in the order it
/// sets them up. This project knows no owner; the adapters register theirs, and
/// <see cref="SqliteBootstrapRunner"/> runs them all.
/// </summary>
/// <param name="Name">Who registered it, for a log line and a test.</param>
/// <param name="Order">Where it runs among the others: lower first. Each owner's place is
/// its own constant, set to keep the order the stores were registered in before they left
/// this project.</param>
/// <param name="Schemas">Its setup, a table before the triggers that journal it.</param>
public sealed record SqliteBootstrap(string Name, int Order, IReadOnlyList<SqliteSchemaDefinition> Schemas)
{
    /// <summary>The shared change journal's own tables (local ADR 0071 §2), set up before
    /// any owner's: every journalled owner's triggers write into them.</summary>
    public const int JournalOrder = 0;
}

/// <summary>
/// Runs every registered <see cref="SqliteBootstrap"/> against a database, in order (local
/// ADR 0006, ADR 0074 §6). Each setup is stamp-gated, so a run over a file already set up
/// is one indexed read per owner, and a second run changes nothing.
/// <para>
/// It does not replace an owner's own setup on open: a store still brings its tables up to
/// date the first time it opens a file, which keeps a store used alone — a test, a tool —
/// and a file swapped in under a running app right. The runner sets the whole file up in
/// one known order rather than in whichever order the stores happen to be first used.
/// </para>
/// </summary>
public sealed class SqliteBootstrapRunner
{
    /// <summary>The runner over <paramref name="bootstraps"/>, run by <see cref="SqliteBootstrap.Order"/>
    /// and, within one order, in the order they were registered.</summary>
    public SqliteBootstrapRunner(IEnumerable<SqliteBootstrap> bootstraps)
    {
        ArgumentNullException.ThrowIfNull(bootstraps);
        Bootstraps = [.. bootstraps.Select((bootstrap, index) => (bootstrap, index))
            .OrderBy(entry => entry.bootstrap.Order)
            .ThenBy(entry => entry.index)
            .Select(entry => entry.bootstrap)];
    }

    /// <summary>The bootstraps in the order they run.</summary>
    public IReadOnlyList<SqliteBootstrap> Bootstraps { get; }

    /// <summary>Every schema owner, in the order the runner sets them up.</summary>
    public IReadOnlyList<string> Owners => [.. Bootstraps.SelectMany(bootstrap => bootstrap.Schemas).Select(schema => schema.Owner)];

    /// <summary>Sets every owner's tables up in <paramref name="databasePath"/>, creating
    /// the file when it is not there yet. Idempotent.</summary>
    public async Task RunAsync(string databasePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        var schemas = Bootstraps.SelectMany(bootstrap => bootstrap.Schemas).ToList();
        if (schemas.Count == 0) return;

        await using var connection = await SqliteSchema.OpenAsync(databasePath, schemas[0], cancellationToken).ConfigureAwait(false);
        foreach (var schema in schemas.Skip(1))
        {
            await SqliteSchema.EnsureSetUpAsync(connection, schema, cancellationToken).ConfigureAwait(false);
        }
    }
}

/// <summary>
/// Runs the <see cref="SqliteBootstrapRunner"/> once over the database in the workspace
/// root when a host starts, in the background, the way the hosts start their other
/// workers: by resolving it. A failure is logged and left to each store's own setup on
/// open, which it does not replace.
/// <para>
/// Disposed with the host's container, and that stops it: the run is cancelled between
/// statements and the disposal waits for it, so nothing opens the file once the host is
/// gone. A run that went on opened its connection after a host had let go of its
/// databases, and the pooled handle it left kept the file open until the process ended.
/// </para>
/// </summary>
public sealed partial class SqliteBootstrapWorker : IAsyncDisposable, IDisposable
{
    private readonly CancellationTokenSource _stop = new();

    /// <summary>Starts the run over the database in <paramref name="rootDirectory"/>.</summary>
    public SqliteBootstrapWorker(SqliteBootstrapRunner runner, Func<string> rootDirectory, ILogger<SqliteBootstrapWorker>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(rootDirectory);

        var stopping = _stop.Token;
        Completion = Task.Run(async () =>
        {
            try
            {
                var database = SqliteDatabaseFile.PathFor(rootDirectory());
                stopping.ThrowIfCancellationRequested();
                await runner.RunAsync(database, stopping).ConfigureAwait(false);
            }
            catch (Exception) when (stopping.IsCancellationRequested)
            {
                // The host went first — a cancelled statement, or a root asked of a container
                // already being disposed. Each store sets its own tables up on its next open.
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // Anything at all — the file, the root's settings — is logged and left to
                // each store's own setup on open, so the run never faults unobserved.
                if (logger is not null) LogSetUpFailed(logger, exception);
            }
        });
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Setting up the local database failed; each store sets its own tables up on open.")]
    private static partial void LogSetUpFailed(ILogger logger, Exception exception);

    /// <summary>The background run, for a test to wait on. It never faults.</summary>
    public Task Completion { get; }

    /// <summary>Stops the run and waits for it to let go of the file.</summary>
    public async ValueTask DisposeAsync()
    {
        Stop();
        await Completion.ConfigureAwait(false);
    }

    /// <summary>Stops the run without waiting for it: a container disposed synchronously
    /// cannot wait, and the run ends at its next statement.</summary>
    public void Dispose() => Stop();

    // Never disposed: a source with no timer holds nothing, and a second stop is a no-op.
    private void Stop() => _stop.Cancel();
}
