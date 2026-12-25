namespace Backlog.SharedKernel;

/// <summary>
/// An id a surface was once offered under, and what it opens now. The module that moved the
/// surface registers one; <see cref="ISurfaceCatalog.Resolve"/> reads it, and nothing writes it.
/// </summary>
/// <remarks>Decision: local ADR 0098 §4</remarks>
/// <param name="Id">The older id. No registered surface may have it.</param>
/// <param name="SurfaceId">The surface it opens now.</param>
/// <param name="Query">The query it opens that surface with, over the one it was asked with.</param>
/// <param name="FeatureKey">The feature it reads behind; null for none. While that is off, it is
/// an id no surface offers.</param>
public sealed record OlderSurfaceId(
    string Id,
    string SurfaceId,
    IReadOnlyDictionary<string, string> Query,
    string? FeatureKey = null);
