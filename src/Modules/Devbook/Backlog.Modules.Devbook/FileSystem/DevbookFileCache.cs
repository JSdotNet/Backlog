using System.Collections.Concurrent;

namespace Backlog.Modules.Devbook.FileSystem;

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
    public T GetOrAdd(string key, string stampedFile, Func<T> produce) => GetOrAdd(key, stampedFile, [], produce);

    /// <summary>The value for a file, keyed and stamped by that file.</summary>
    public T GetOrAdd(string fullPath, Func<T> produce) => GetOrAdd(fullPath, fullPath, produce);

    /// <summary>The value for a file that is also read from <paramref name="companions"/>,
    /// which need not exist: one appearing, changing or going produces it again.</summary>
    public T GetOrAdd(string fullPath, IReadOnlyList<string> companions, Func<T> produce) => GetOrAdd(fullPath, fullPath, companions, produce);

    /// <summary>Whether a current value is remembered for <paramref name="key"/>.
    /// Exists so a test can prove a load served from memory.</summary>
    internal bool Holds(string key, string stampedFile) =>
        _entries.TryGetValue(key, out var hit) && Stamp(stampedFile) is { } stamp && hit.Stamp == stamp;

    public void Clear() => _entries.Clear();

    private T GetOrAdd(string key, string stampedFile, IReadOnlyList<string> companions, Func<T> produce)
    {
        ArgumentNullException.ThrowIfNull(companions);
        ArgumentNullException.ThrowIfNull(produce);

        var stamp = Stamp(stampedFile);
        if (stamp is null) return produce();

        var companionStamp = DevbookFileStamp.Of(companions);
        if (_entries.TryGetValue(key, out var hit) && hit.Stamp == stamp.Value && hit.Companions == companionStamp) return hit.Value;

        var value = produce();
        _entries[key] = new Entry(stamp.Value, companionStamp, value);
        return value;
    }

    private static (long Length, long WriteTicks)? Stamp(string path) => DevbookFileStamp.Of(path);

    private sealed record Entry((long Length, long WriteTicks) Stamp, string Companions, T Value);
}
