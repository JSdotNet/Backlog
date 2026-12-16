using System.Collections;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// A read-only list materialised on first use and kept, so a panel built from
/// <c>_meta/index.json</c> parses Markdown only for the context or chapter opened, and
/// not again on every re-render.
/// </summary>
internal sealed class LazyDevbookList<T>(Func<IReadOnlyList<T>> materialize) : IReadOnlyList<T>
{
    private readonly Lazy<IReadOnlyList<T>> _items = new(materialize, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Whether the list has been asked for yet. Exists so a test can prove nothing was read.</summary>
    internal bool IsMaterialized => _items.IsValueCreated;

    public T this[int index] => _items.Value[index];

    public int Count => _items.Value.Count;

    public IEnumerator<T> GetEnumerator() => _items.Value.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
