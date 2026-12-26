namespace Backlog.SharedKernel;

/// <summary>
/// An id something was once offered under, and what it opens now. Whoever moved the surface
/// registers one; <see cref="ISurfaceCatalog.Read"/> reads it, and nothing writes it.
/// </summary>
/// <remarks>Decision: local ADR 0098 §4</remarks>
/// <param name="Id">The older id. No registered surface may have it, unless
/// <see cref="Asked"/> tells the two apart.</param>
/// <param name="SurfaceId">The surface it opens now. While that is not on offer, the id is read
/// as given.</param>
/// <param name="Query">The query it opens that surface with, over the one it was asked with.</param>
/// <param name="FeatureKey">The feature it reads behind; null for none. While that is off, it is
/// read as given.</param>
public sealed record OlderSurfaceId(
    string Id,
    string SurfaceId,
    IReadOnlyDictionary<string, string> Query,
    string? FeatureKey = null)
{
    /// <summary>The query a request must carry to be this older one, for an id a surface still
    /// has; empty for every request under the id. These keys are not handed on.</summary>
    public IReadOnlyDictionary<string, string> Asked { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Whether <paramref name="request"/> is made under this older id.</summary>
    internal bool Names(SurfaceRequest request) =>
        string.Equals(request.SurfaceId, Id, StringComparison.Ordinal)
        && Asked.All(pair => string.Equals(request.Value(pair.Key), pair.Value, StringComparison.Ordinal));

    /// <summary>Whether <paramref name="other"/> is asked for in the same words.</summary>
    internal bool IsAskedAs(OlderSurfaceId other) =>
        string.Equals(Id, other.Id, StringComparison.Ordinal)
        && Asked.Count == other.Asked.Count
        && Asked.All(pair => other.Asked.TryGetValue(pair.Key, out var value) && string.Equals(value, pair.Value, StringComparison.Ordinal));

    /// <summary>What <paramref name="request"/>, made under this older id, opens now.</summary>
    internal SurfaceRequest Now(SurfaceRequest request)
    {
        var query = request.Query
            .Where(pair => !Asked.ContainsKey(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        foreach (var (key, value) in Query) query[key] = value;

        return new SurfaceRequest(SurfaceId, query);
    }
}
