using System.Collections.Concurrent;

namespace Backlog.Modules.Devbook.Adapters.FileSystem;

/// <summary>
/// A parse remembered for as long as the file it came from keeps the same size and
/// modification time, so a tab switch costs no parse and a save costs one file's.
/// <para>
/// <see cref="Clear"/> is wired to the folder source's <c>Changed</c>: a replaced folder is
/// different files under the same names. Values must be immutable: the same instance is
/// handed to every caller until the file moves.
/// </para>
/// </summary>
public sealed class DevbookFileCache<T> where T : class
{
    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The value for <paramref name="key"/>, produced by <paramref name="produce"/>
    /// when nothing is remembered or when <paramref name="stampedFile"/> has
    /// changed since it was. The stamp is taken before producing, so a racing write costs
    /// a re-parse, never a stale answer. A file that cannot be stamped is produced and not
    /// remembered.
    /// </summary>
    public T GetOrAdd(string key, string stampedFile, Func<T> produce)
    {
        ArgumentNullException.ThrowIfNull(produce);

        var stamp = Stamp(stampedFile);
        if (stamp is null) return produce();

        if (_entries.TryGetValue(key, out var hit) && hit.Stamp == stamp.Value) return hit.Value;

        var value = produce();
        _entries[key] = new Entry(stamp.Value, value);
        return value;
    }

    /// <summary>The value for a file, keyed and stamped by that file.</summary>
    public T GetOrAdd(string fullPath, Func<T> produce) => GetOrAdd(fullPath, fullPath, produce);

    /// <summary>Whether a current value is remembered for <paramref name="key"/>.
    /// Exists so a test can prove a load served from memory.</summary>
    internal bool Holds(string key, string stampedFile) =>
        _entries.TryGetValue(key, out var hit) && Stamp(stampedFile) is { } stamp && hit.Stamp == stamp;

    public void Clear() => _entries.Clear();

    private static (long Length, long WriteTicks)? Stamp(string path)
    {
        try
        {
            var file = new FileInfo(path);
            return file.Exists ? (file.Length, file.LastWriteTimeUtc.Ticks) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    private sealed record Entry((long Length, long WriteTicks) Stamp, T Value);
}
