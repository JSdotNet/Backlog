using Backlog.Mobile.UI.Services;

namespace Backlog.Mobile.Services;

/// <summary>
/// <see cref="ISpeechSettingsStore"/> in the app's preferences, so the Dictation language
/// a person chose is still the one dictation uses after the app is closed.
/// </summary>
/// <remarks>
/// Kept by name rather than by number, so a later build that reorders or adds languages
/// reads an old choice as the same language; a name it no longer knows reads as the
/// default. A <c>dictation.engine</c> value an earlier build wrote is never read: the device's
/// recogniser is the only engine (local ADR 0083).
/// </remarks>
public sealed class PreferencesSpeechSettingsStore(IPreferences preferences) : ISpeechSettingsStore
{
    private const string LanguageKey = "dictation.language";

    public DictationLanguage Language
    {
        get => Read<DictationLanguage>(LanguageKey);
        set => preferences.Set(LanguageKey, value.ToString());
    }

    private TEnum Read<TEnum>(string key) where TEnum : struct, Enum =>
        Enum.TryParse<TEnum>(preferences.Get(key, string.Empty), ignoreCase: false, out var value)
        && Enum.IsDefined(value)
            ? value
            : default;
}
