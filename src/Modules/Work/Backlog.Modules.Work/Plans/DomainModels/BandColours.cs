namespace Backlog.Modules.Work.Plans.DomainModels;

/// <summary>
/// Which colour each repository's band was given, as a stored plan file records it;
/// read only, so such a file parses and its choices can be carried over. A repository
/// absent from here means nobody had chosen. Nothing writes it: the identity hue is the
/// repository's (<c>.devbook/design/color-scheme.md#band-identity-tokens</c>).
/// </summary>
public sealed class BandColours
{
    /// <summary>How many hues the design system sanctions. Kept here because it is
    /// what validates a stored choice while one is being read; the live definition is
    /// <c>RepositoryColours.Available</c>, and the values themselves belong to the
    /// stylesheet — this module never sees one.</summary>
    public const int Available = 5;

    private readonly Dictionary<string, int> _chosen;

    private BandColours(Dictionary<string, int> chosen) => _chosen = chosen;

    public static BandColours None() => new([]);

    /// <summary>
    /// The choices as stored, keeping only the ones that name a colour in the
    /// sanctioned range.
    /// <para>
    /// A file naming colour 9 for a repository is dropped rather than clamped: clamping
    /// would silently give somebody a hue they did not ask for and make it look like a
    /// choice they had made.
    /// </para>
    /// </summary>
    public static BandColours Of(IEnumerable<KeyValuePair<string, int>>? chosen)
    {
        var map = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var (alias, colour) in chosen ?? [])
        {
            var normalized = RepositoryScope.Normalize(alias);
            if (normalized.Length == 0 || colour is < 1 or > Available) continue;

            map[normalized] = colour;
        }

        return new BandColours(map);
    }

    public IReadOnlyDictionary<string, int> Chosen => _chosen;

    public int Count => _chosen.Count;

    /// <summary>
    /// The choices with each repository the registry relabelled under its new alias
    /// (local ADR 0102 §4), or this instance when <paramref name="oldToNew"/> names no
    /// repository chosen for. The whole mapping applies at once; a new alias that has a
    /// colour keeps it, and where two aliases move onto one that has none, the
    /// ordinal-first of them gives it its colour.
    /// </summary>
    /// <param name="oldToNew">Normalized aliases, no pair mapping an alias to itself.</param>
    internal BandColours WithAliasesMoved(IReadOnlyDictionary<string, string> oldToNew)
    {
        if (!_chosen.Keys.Any(oldToNew.ContainsKey)) return this;

        // What stays first, so a target that keeps its colour is in place before a moved
        // one could take its key.
        var moved = _chosen
            .Where(choice => !oldToNew.ContainsKey(choice.Key))
            .ToDictionary(choice => choice.Key, choice => choice.Value, StringComparer.Ordinal);

        // In ordinal order of the moving alias, so where two move onto one uncoloured alias
        // the first of them gives it its colour, whatever order the document listed them.
        foreach (var (alias, colour) in _chosen.OrderBy(choice => choice.Key, StringComparer.Ordinal))
        {
            if (oldToNew.TryGetValue(alias, out var target)) moved.TryAdd(target, colour);
        }

        return new BandColours(moved);
    }

    /// <summary>The colour chosen for a repository, or null when nobody has chosen
    /// one.</summary>
    public int? For(string? alias)
    {
        var normalized = RepositoryScope.Normalize(alias);
        return normalized.Length > 0 && _chosen.TryGetValue(normalized, out var colour) ? colour : null;
    }
}
