namespace Backlog.Modules.Events.Abstractions;

/// <summary>
/// Where the Events map draws its tiles from: the tile URL template and the attribution the provider
/// requires, or none while no map key is set (local ADR 0101 §8 and §11). The template carries the key, so
/// it stays inside the WebView and is never logged (local ADR 0101 §9).
/// </summary>
public interface IEventMapTiles
{
    /// <summary>The tile source now, or null while no map key is set.</summary>
    Task<EventMapTilesDto?> GetAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// A raster tile source as Leaflet reads it. <paramref name="UrlTemplate"/> holds Leaflet's
/// <c>{z}</c>, <c>{x}</c> and <c>{y}</c>; <paramref name="Attribution"/> is the text the map
/// shows at its bottom right, always visible; <paramref name="TileSize"/> is in pixels.
/// </summary>
public sealed record EventMapTilesDto(string UrlTemplate, string Attribution, int TileSize = 256, int MinZoom = 1, int MaxZoom = 19);
