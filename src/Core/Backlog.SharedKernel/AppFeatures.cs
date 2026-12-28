namespace Backlog.SharedKernel;

/// <summary>
/// How far along a feature is, which is a different question from whether it is
/// switched on: a half-built feature can be enabled by whoever wants to try it.
/// </summary>
/// <remarks>Rule: .devbook/architecture/08-crosscutting-concepts.md#feature-enablement</remarks>
public enum AppFeatureStatus
{
    /// <summary>Finished, and carries no flag. First so that it is the default:
    /// a feature nobody has classified is an ordinary feature, and the scale
    /// only ever has to be mentioned by the features that are not.</summary>
    Released,

    /// <summary>Built and reachable, but not yet proven — worth trying, not yet
    /// worth trusting. Drawn as <c>BETA</c>.</summary>
    Beta,

    /// <summary>Under construction and not usable yet. Drawn as <c>DEV</c>, and
    /// the strongest thing the scale says.</summary>
    Dev
}

/// <summary>
/// Which half of the settings screen a feature is listed under: a key that belongs to
/// a bounded context is a <see cref="Domain"/> feature; one that belongs to no single
/// context — <see cref="AppFeatureKeys"/>, the app chrome, the integrations — is
/// <see cref="CrossCutting"/>.
/// </summary>
public enum AppFeatureGroup
{
    /// <summary>An area of the product: a context's own capability. First
    /// because it is what somebody opening the screen is usually looking
    /// for.</summary>
    Domain,

    /// <summary>Something the whole product uses rather than one area of it —
    /// app chrome, an integration, an assistant.</summary>
    CrossCutting
}

/// <summary>
/// A switchable part of the app. Most features ship on and are opt-out; a
/// feature that is not proven yet sets <paramref name="EnabledByDefault"/> to
/// false so nobody meets it without asking for it. <paramref name="Status"/> is whether
/// it is finished, independent of whether it is on; <paramref name="Group"/> is the
/// heading it is listed under and nothing else.
/// </summary>
/// <remarks>Rule: .devbook/architecture/08-crosscutting-concepts.md#feature-enablement</remarks>
public sealed record AppFeatureDefinition(
    string Key,
    string Name,
    string Description,
    bool EnabledByDefault = true,
    AppFeatureStatus Status = AppFeatureStatus.Released,
    AppFeatureGroup Group = AppFeatureGroup.Domain);

/// <summary>
/// Which features have been switched away from their default. Two sets rather
/// than one, because "not mentioned" has to keep meaning "default" — otherwise
/// a default-off feature added after a settings file was written would silently
/// come on.
/// </summary>
public sealed class AppFeatureSettings
{
    public HashSet<string> DisabledFeatures { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    public HashSet<string> EnabledFeatures { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Whether a switchable part of the app is on, and how to switch it. In the kernel
/// because every context asks and none owns the answer; what a feature <em>is</em>
/// lives with the screen that renders it, and its storage in an adapter.
/// </summary>
public interface IAppFeatureSettings
{
    /// <summary>Raised after any feature is switched, so open views can reload.</summary>
    event Action? Changed;

    /// <summary>The choices that have been made, as persisted.</summary>
    AppFeatureSettings Current { get; }

    /// <summary>Where those choices are written — shown on the settings page so
    /// the file can be found in a file manager.</summary>
    string SettingsPath { get; }

    /// <summary>Throws for a key no catalog defines: an unknown feature is a
    /// typo in code, not a choice somebody made.</summary>
    bool IsEnabled(string key);

    /// <summary>Switches a feature. Returns an error message rather than
    /// throwing when the switch could not be honoured or could not be saved —
    /// a settings toggle is an ordinary thing to click.</summary>
    string? SetEnabled(string key, bool enabled);
}

/// <summary>
/// The feature keys more than one context gates on; every other key lives with the
/// context that owns its feature. Here because a key in either context's abstractions
/// would make the other context reference it.
/// </summary>
public static class AppFeatureKeys
{
    /// <summary>Tasks starts the CLI from an entry and Devbook
    /// starts it from a devbook chapter. Two contexts, one key.</summary>
    public const string CopilotCli = "copilot-cli";
}
