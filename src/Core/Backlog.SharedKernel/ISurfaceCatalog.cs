using System.Diagnostics.CodeAnalysis;

namespace Backlog.SharedKernel;

/// <summary>
/// Every <see cref="ShellSurface"/> registered in the container, as the shell offers
/// them (local ADR 0098 §2): ordered by group, then by <see cref="ShellSurface.Order"/>,
/// and without a surface whose feature is switched off.
/// </summary>
public interface ISurfaceCatalog
{
    /// <summary>The surfaces on offer now, views first, each group lowest
    /// <see cref="ShellSurface.Order"/> first. Read again after
    /// <see cref="IAppFeatureSettings.Changed"/>: a switched flag changes it.</summary>
    IReadOnlyList<ShellSurface> Surfaces { get; }

    /// <summary>
    /// The surface with this id, when it is registered and its feature is on.
    /// Answers false — not available — for an id nothing registered, for a surface
    /// whose feature is off, and for <see cref="ShellSurface.ProposalsId"/> until the
    /// pane it is reserved for registers.
    /// </summary>
    bool TryGet(string surfaceId, [NotNullWhen(true)] out ShellSurface? surface);

    /// <summary>
    /// What <paramref name="surfaceId"/> asked with <paramref name="query"/> opens now: the
    /// surface and query an <see cref="OlderSurfaceId"/> stands for, or both as given for any
    /// other id. Asked wherever an id is read from outside the app or from a file, before
    /// <see cref="TryGet"/>.
    /// </summary>
    SurfaceWindowLink Resolve(string surfaceId, IReadOnlyDictionary<string, string> query) => new(surfaceId, query);
}

/// <summary>
/// The catalog over what the container holds. Refuses at construction a second
/// surface with an id already registered, so two modules cannot both claim one, and an older
/// id a surface or another older id has.
/// </summary>
public sealed class SurfaceCatalog : ISurfaceCatalog
{
    private readonly IReadOnlyList<ShellSurface> _registered;
    private readonly IAppFeatureSettings _features;
    private readonly Dictionary<string, OlderSurfaceId> _older = new(StringComparer.Ordinal);

    /// <param name="surfaces">The registered surfaces.</param>
    /// <param name="features">The feature switches.</param>
    /// <param name="older">The older ids that still open one of them; null for none.</param>
    public SurfaceCatalog(IEnumerable<ShellSurface> surfaces, IAppFeatureSettings features, IEnumerable<OlderSurfaceId>? older = null)
    {
        ArgumentNullException.ThrowIfNull(surfaces);
        ArgumentNullException.ThrowIfNull(features);

        var registered = surfaces.ToList();
        var duplicate = registered
            .GroupBy(surface => surface.Id, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
        {
            throw new InvalidOperationException(
                $"The shell surface '{duplicate.Key}' is registered more than once. A surface id names "
                + "one surface; register it from one module only.");
        }

        foreach (var id in older ?? [])
        {
            if (registered.Exists(surface => string.Equals(surface.Id, id.Id, StringComparison.OrdinalIgnoreCase)) || !_older.TryAdd(id.Id, id))
            {
                throw new InvalidOperationException(
                    $"The older surface id '{id.Id}' is already taken. It opens another surface, so no surface and no "
                    + "other older id may have it.");
            }
        }

        _registered = [.. registered
            .OrderBy(surface => surface.Group)
            .ThenBy(surface => surface.Order)];
        _features = features;
    }

    public IReadOnlyList<ShellSurface> Surfaces => [.. _registered.Where(IsOffered)];

    public bool TryGet(string surfaceId, [NotNullWhen(true)] out ShellSurface? surface)
    {
        surface = _registered.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, surfaceId, StringComparison.Ordinal) && IsOffered(candidate));
        return surface is not null;
    }

    public SurfaceWindowLink Resolve(string surfaceId, IReadOnlyDictionary<string, string> query)
    {
        ArgumentNullException.ThrowIfNull(surfaceId);
        ArgumentNullException.ThrowIfNull(query);

        if (!_older.TryGetValue(surfaceId, out var older) || !IsOn(older.FeatureKey)) return new(surfaceId, query);

        var now = new Dictionary<string, string>(query, StringComparer.Ordinal);
        foreach (var (key, value) in older.Query) now[key] = value;
        return new(older.SurfaceId, now);
    }

    private bool IsOffered(ShellSurface surface) => IsOn(surface.FeatureKey);

    private bool IsOn(string? featureKey) => featureKey is null || _features.IsEnabled(featureKey);
}
