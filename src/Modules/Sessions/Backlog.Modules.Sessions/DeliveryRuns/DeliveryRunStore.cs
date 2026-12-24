using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Backlog.Modules.Sessions.Contracts;

namespace Backlog.Modules.Sessions.DeliveryRuns;

/// <summary>
/// The run files this product writes, in the layout
/// <see cref="DeliveryRunReader"/> reads: <c>&lt;home&gt;/&lt;dashboard&gt;/&lt;worktree
/// key&gt;/runs/&lt;id&gt;.json</c>.
/// <para>
/// Writes only into <see cref="DeliveryRunReader.BacklogDashboard"/>, never another tool's
/// folder. Documents stay <see cref="JsonObject"/> so a read-modify-write keeps the fields
/// this product never sets.
/// </para>
/// </summary>
// Not on JsonFileStore<T>: one run file per worktree and run, read as a document and written through a temporary file.
internal sealed class DeliveryRunStore : IDeliveryRunFiles
{
    private static readonly JsonSerializerOptions Layout = new() { WriteIndented = true };

    /// <summary>One gate per run file, shared by every store in the process — see
    /// <see cref="LockAsync"/>.</summary>
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.OrdinalIgnoreCase);

    private readonly string _home;
    private readonly TimeSpan _replaceWindow;

    internal DeliveryRunStore(string home, TimeSpan? replaceWindow = null)
    {
        _home = home;
        _replaceWindow = replaceWindow ?? TimeSpan.FromSeconds(2);
    }

    /// <summary>The folder one worktree's runs are filed in, whether or not it exists
    /// yet.</summary>
    internal string FolderFor(string worktree)
    {
        var key = DeliveryRunWorktrees.KeyOf(worktree)
            ?? throw new ArgumentException("A run has to be about a folder.", nameof(worktree));

        return Path.Combine(_home, DeliveryRunReader.BacklogDashboard, key, "runs");
    }

    /// <summary>
    /// Holds one run file for a read-modify-write, until the returned handle is
    /// disposed.
    /// <para>
    /// The lifecycle operations and the hook telemetry write the same run, often in the
    /// same second; without the gate the later whole-document write drops the earlier
    /// change. Static and keyed by path, because each writer owns its own store.
    /// </para>
    /// </summary>
    internal async Task<IDisposable> LockAsync(string worktree, string runId, CancellationToken cancellationToken)
    {
        var gate = Gates.GetOrAdd(PathFor(worktree, runId), _ => new SemaphoreSlim(1, 1));

        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        return new Release(gate);
    }

    private sealed class Release(SemaphoreSlim gate) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0) gate.Release();
        }
    }

    /// <summary>One run's file, whether or not it exists.</summary>
    internal string PathFor(string worktree, string runId) =>
        Path.Combine(FolderFor(worktree), $"{runId}.json");

    /// <summary>One run as it stands, or null where there is no such file or it is not
    /// a JSON object. Null rather than a throw for the reason the reader gives: the
    /// file may be being written by another process as this one reads it.</summary>
    internal async Task<JsonObject?> ReadAsync(string worktree, string runId, CancellationToken cancellationToken)
    {
        var path = PathFor(worktree, runId);

        if (!File.Exists(path)) return null;

        try
        {
            var json = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);

            return JsonNode.Parse(json) as JsonObject;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Every run filed under one worktree, each with the id its file is named
    /// for. Unreadable files are left out on the reader's terms — one lost run rather
    /// than a failed listing.</summary>
    internal async Task<IReadOnlyList<JsonObject>> ReadAllAsync(string worktree, CancellationToken cancellationToken)
    {
        var folder = new DirectoryInfo(FolderFor(worktree));

        if (!folder.Exists) return [];

        FileInfo[] files;

        try
        {
            files = folder.GetFiles("*.json");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }

        var read = new List<JsonObject>();

        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var id = Path.GetFileNameWithoutExtension(file.Name);

            if (await ReadAsync(worktree, id, cancellationToken).ConfigureAwait(false) is { } run) read.Add(run);
        }

        return read;
    }

    /// <summary>
    /// Write one run, so that nothing ever reads half of it.
    /// <para>
    /// Through a temp file and a move: the pane re-reads while a live run writes, and a
    /// half-written file would make its row flicker out of the list and back.
    /// </para>
    /// </summary>
    internal async Task WriteAsync(string worktree, string runId, JsonObject run, CancellationToken cancellationToken)
    {
        var path = PathFor(worktree, runId);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        var temp = $"{path}.{Guid.NewGuid():n}.tmp";
        var written = false;

        try
        {
            await File.WriteAllTextAsync(temp, run.ToJsonString(Layout), cancellationToken).ConfigureAwait(false);

            await ReplaceAsync(temp, path, cancellationToken).ConfigureAwait(false);
            written = true;
        }
        finally
        {
            if (!written)
            {
                try
                {
                    File.Delete(temp);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    // A leftover temp file is litter, not a failure: it is named for a
                    // Guid, so it collides with nothing, and the reader only looks at
                    // *.json.
                }
            }
        }
    }

    /// <summary>The module's port: the same write.</summary>
    Task IDeliveryRunFiles.WriteAsync(string worktree, string runId, JsonObject run, CancellationToken cancellationToken) =>
        WriteAsync(worktree, runId, run, cancellationToken);

    /// <summary>
    /// Move the temp file over the run file, waiting out a reader that holds it open.
    /// <para>
    /// Readers do not take the <see cref="LockAsync"/> gate, and Windows refuses a replace
    /// while any handle is open, so a refusal is retried until the replace window runs out.
    /// </para>
    /// </summary>
    private async Task ReplaceAsync(string temp, string path, CancellationToken cancellationToken)
    {
        var giveUpAt = Environment.TickCount64 + (long)_replaceWindow.TotalMilliseconds;

        while (true)
        {
            try
            {
                File.Move(temp, path, overwrite: true);
                return;
            }
            catch (Exception error) when (
                error is UnauthorizedAccessException or IOException
                && error is not (FileNotFoundException or DirectoryNotFoundException)
                && Environment.TickCount64 < giveUpAt)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(15), cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
