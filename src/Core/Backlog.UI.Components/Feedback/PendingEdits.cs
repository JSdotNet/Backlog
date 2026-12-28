namespace Backlog.UI.Components.Feedback;

/// <summary>
/// The editors open in any window that may hold an edit still waiting on its delay
/// (.devbook/design/interaction-guidelines.md#save-timing-and-debounce), so an app that is
/// about to end can have them all written first. One per app, not per window.
/// </summary>
/// <param name="timeProvider">What the bound is measured on; the system clock unless a test
/// moves time by hand.</param>
public sealed class PendingEdits(TimeProvider? timeProvider = null)
{
    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;
    private readonly Lock _gate = new();
    private readonly HashSet<Registration> _open = [];
    private readonly HashSet<Save> _saves = [];

    /// <summary>Adds an editor until the answer is disposed. An editor disposes it only once its
    /// own last save has finished, so one that closes just before a quit is still waited for.</summary>
    /// <param name="unsaved">Whether an edit waits or a save is running. Asked on a pool thread,
    /// so it goes through no renderer.</param>
    /// <param name="write">Writes what waits and answers once that, and any save already running,
    /// is done. Called on a pool thread, and only while <paramref name="unsaved"/> holds: an
    /// editor bound to a renderer goes through its dispatcher.</param>
    public IDisposable Register(Func<bool> unsaved, Func<Task> write)
    {
        ArgumentNullException.ThrowIfNull(unsaved);
        ArgumentNullException.ThrowIfNull(write);

        var registration = new Registration(this, unsaved, write);
        lock (_gate)
        {
            _open.Add(registration);
        }

        return registration;
    }

    /// <summary>Counts a save of <paramref name="file"/> as out until the answer is disposed. An
    /// editor asks before the save waits its turn, and disposes once the file is written or the
    /// save has failed, before it tells anybody who would read the file again.</summary>
    public IDisposable Saving(string file)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(file);

        var save = new Save(this, Path.GetFullPath(file));
        lock (_gate)
        {
            _saves.Add(save);
        }

        return save;
    }

    /// <summary>Completes once the saves now out under any of <paramref name="folders"/> have
    /// ended, however they ended. An edit still waiting on its delay is left waiting.</summary>
    public Task SavedAsync(params IEnumerable<string> folders)
    {
        ArgumentNullException.ThrowIfNull(folders);

        var roots = folders.Select(folder => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar).ToArray();
        lock (_gate)
        {
            return Task.WhenAll(_saves
                .Where(save => roots.Any(root => save.File.StartsWith(root, StringComparison.OrdinalIgnoreCase)))
                .Select(save => save.Ended));
        }
    }

    /// <summary>Has every editor write at once, again while text typed meanwhile is unsaved, and
    /// answers when nothing is or <paramref name="bound"/> has passed. Never throws: an editor
    /// reports its own failed save.</summary>
    /// <remarks>Nothing here runs on the calling thread, so a caller may also block on the answer,
    /// as Windows' question about a sign-out makes it.</remarks>
    public async Task FlushAllAsync(TimeSpan bound)
    {
        using var stop = new CancellationTokenSource(bound, _time);
        var ended = stop.Token;
        await Task.Run(() => WriteUntilSavedAsync(ended), CancellationToken.None)
            .WaitAsync(ended)
            .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    private async Task WriteUntilSavedAsync(CancellationToken ended)
    {
        // Asked once: an editor that throws would throw again, and never read as saved.
        var failed = new HashSet<Registration>();
        while (!ended.IsCancellationRequested)
        {
            Registration[] open;
            lock (_gate)
            {
                open = [.. _open];
            }

            var unsaved = open.Where(editor => !failed.Contains(editor) && editor.Unsaved()).ToArray();
            if (unsaved.Length == 0) return;

            var writes = unsaved.Select(editor => Task.Run(editor.Write, CancellationToken.None)).ToArray();
            await Task.WhenAll(writes).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            failed.UnionWith(unsaved.Where((_, index) => !writes[index].IsCompletedSuccessfully));
        }
    }

    private sealed class Save(PendingEdits owner, string file) : IDisposable
    {
        private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string File { get; } = file;

        public Task Ended => _ended.Task;

        public void Dispose()
        {
            lock (owner._gate)
            {
                owner._saves.Remove(this);
            }

            _ended.TrySetResult();
        }
    }

    private sealed class Registration(PendingEdits owner, Func<bool> unsaved, Func<Task> write) : IDisposable
    {
        public Func<bool> Unsaved { get; } = unsaved;

        public Func<Task> Write { get; } = write;

        public void Dispose()
        {
            lock (owner._gate)
            {
                owner._open.Remove(this);
            }
        }
    }
}
