namespace Backlog.Modules.Events.Contracts;

/// <summary>
/// The map key the Events settings page reads and writes (local ADR 0101 §8 and §9, local ADR 0085
/// §5): whether one is set, where it is kept, and setting or clearing it. The key itself never comes
/// back out: the page shows only that one is kept. Events answers it over its own Azure Maps store.
/// </summary>
public interface IEventMapKey
{
    /// <summary>Whether a key is set, so the map and the address lookups can run.</summary>
    bool IsConfigured { get; }

    /// <summary>The file the key is kept in, as the page names it.</summary>
    string SettingsPath { get; }

    /// <summary>Raised after every save, the key's included.</summary>
    event Action? Changed;

    /// <summary>Sets the key; blank clears it. Null when it was saved, else the message to show.</summary>
    string? SetApiKey(string? apiKey);

    /// <summary>Clears the key. Null when it was saved, else the message to show.</summary>
    string? ClearApiKey();
}
