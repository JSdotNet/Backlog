using System.Diagnostics.CodeAnalysis;

namespace Backlog.SharedKernel;

/// <summary>
/// Every <see cref="ShellSurface"/> registered in the container, as the shell offers
/// them (local ADR 0098 §2): ordered by group, then by <see cref="ShellSurface.Order"/>,
/// and, for a surface whose feature is switched off, <see cref="ShellSurface.WhileOff"/> or nothing.
/// </summary>
public interface ISurfaceCatalog
{
    /// <summary>The surfaces on offer now, views first, each group lowest
    /// <see cref="ShellSurface.Order"/> first. Read again after
    /// <see cref="IAppFeatureSettings.Changed"/>: a switched flag changes it.</summary>
    IReadOnlyList<ShellSurface> Surfaces { get; }

    /// <summary>
    /// The surface with this id, when it is registered and its feature is on, or what it is
    /// while that is off (<see cref="ShellSurface.WhileOff"/>).
    /// Answers false — not available — for an id nothing registered, for a surface
    /// whose feature is off and that is nothing then, and for <see cref="ShellSurface.ProposalsId"/> until the
    /// pane it is reserved for registers.
    /// </summary>
    bool TryGet(string surfaceId, [NotNullWhen(true)] out ShellSurface? surface);

    /// <summary>
    /// The request <paramref name="surfaceId"/> and <paramref name="query"/> make now: the one
    /// an <see cref="OlderSurfaceId"/> stands for while its surface is on offer, else the
    /// request as given. Asked wherever an id is read from outside the app or from a file,
    /// before <see cref="TryGet"/>, which says whether its surface is on offer.
    /// </summary>
    /// <remarks>Decision: local ADR 0098 §4</remarks>
    SurfaceRequest Read(string surfaceId, IReadOnlyDictionary<string, string>? query)
    {
        ArgumentNullException.ThrowIfNull(surfaceId);

        return new SurfaceRequest(surfaceId, query ?? new Dictionary<string, string>(StringComparer.Ordinal));
    }
}

/// <summary>
/// The catalog over what the container holds. Refuses at construction a second
/// surface with an id already registered, so two modules cannot both claim one, and an older
/// id that a surface has, or that is registered twice.
/// </summary>
public sealed class SurfaceCatalog : ISurfaceCatalog
{
    private readonly IReadOnlyList<ShellSurface> _registered;
    private readonly IAppFeatureSettings _features;
    private readonly List<OlderSurfaceId> _older = [];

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
            var taken = id.Asked.Count == 0 && registered.Exists(surface => string.Equals(surface.Id, id.Id, StringComparison.OrdinalIgnoreCase));
            if (taken || _older.Exists(id.IsAskedAs))
            {
                throw new InvalidOperationException(
                    $"The older surface id '{id.Id}' is already taken. It opens another surface, so no surface and no "
                    + "other older id may have it.");
            }

            _older.Add(id);
        }

        _registered = [.. registered
            .OrderBy(surface => surface.Group)
            .ThenBy(surface => surface.Order)];
        _features = features;
    }

    public IReadOnlyList<ShellSurface> Surfaces => [.. _registered.Select(Offered).OfType<ShellSurface>()];

    public bool TryGet(string surfaceId, [NotNullWhen(true)] out ShellSurface? surface)
    {
        surface = _registered.FirstOrDefault(candidate => string.Equals(candidate.Id, surfaceId, StringComparison.Ordinal)) is { } registered
            ? Offered(registered)
            : null;
        return surface is not null;
    }

    /// <inheritdoc />
    public SurfaceRequest Read(string surfaceId, IReadOnlyDictionary<string, string>? query)
    {
        ArgumentNullException.ThrowIfNull(surfaceId);

        var request = new SurfaceRequest(surfaceId, query ?? new Dictionary<string, string>(StringComparer.Ordinal));

        // What one older id stands for may be another's: the Factory asked for on the Brain is
        // the Devbook on it, which is the Brain. Each is read once, so two never go round.
        for (var read = 0; read < _older.Count; read++)
        {
            if (_older.Find(id => id.Names(request) && IsOn(id.FeatureKey) && TryGet(id.SurfaceId, out _)) is not { } older) break;

            request = older.Now(request);
        }

        return request;
    }

    private ShellSurface? Offered(ShellSurface surface) => IsOn(surface.FeatureKey) ? surface : surface.WhileOff;

    private bool IsOn(string? featureKey) => featureKey is null || _features.IsEnabled(featureKey);
}
