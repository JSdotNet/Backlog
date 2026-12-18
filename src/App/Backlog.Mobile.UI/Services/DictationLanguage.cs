namespace Backlog.Mobile.UI.Services;

/// <summary>
/// Which language dictation listens for: the phone's Dictation setting.
/// </summary>
/// <remarks>
/// Stored by name (<see cref="ISpeechSettingsStore"/>), so the order here can change; the
/// default is the first member, because a phone that has never been asked is a phone
/// whose owner speaks Dutch and English.
/// </remarks>
public enum DictationLanguage
{
    /// <summary>Detects whether Dutch or English is spoken where the recogniser can
    /// (Android 14 and later), and listens for Dutch where it cannot.</summary>
    DutchAndEnglish = 0,

    /// <summary>Dutch only.</summary>
    Dutch,

    /// <summary>English only.</summary>
    English,

    /// <summary>The phone's own language — what dictation did before the setting existed.</summary>
    PhoneLanguage
}

/// <summary>
/// What one listening turn asks a recogniser for, worked out from the Dictation setting;
/// each transcriber turns it into its own platform's request.
/// </summary>
/// <param name="Language">The BCP 47 tag to listen for, or <c>null</c> for the recogniser's default.</param>
/// <param name="DetectionLanguages">The languages to detect among; empty when not detecting.</param>
/// <param name="SwitchesLanguage">Whether the recogniser may change language part-way
/// through a turn, among <paramref name="DetectionLanguages"/>.</param>
public sealed record DictationRequest(string? Language, IReadOnlyList<string> DetectionLanguages, bool SwitchesLanguage)
{
    /// <summary>Dutch as the Netherlands speaks it.</summary>
    public const string Dutch = "nl-NL";

    /// <summary>English as the recognisers know it best.</summary>
    public const string English = "en-US";

    private static readonly IReadOnlyList<string> DutchAndEnglish = [Dutch, English];

    /// <summary>Whether the recogniser is asked to work out which language is spoken.</summary>
    public bool DetectsLanguage => DetectionLanguages.Count > 0;

    /// <summary>The request for <paramref name="choice"/>.</summary>
    /// <param name="choice">The Dictation setting; an unknown value reads as the default.</param>
    /// <param name="deviceLanguage">The device's language tag, for <see cref="DictationLanguage.PhoneLanguage"/>.</param>
    /// <param name="supportsDetection">Whether the recogniser takes detection extras (API 34+).
    /// Without them Dutch and English asks for Dutch, which the recogniser gets most wrong
    /// when left to guess.</param>
    public static DictationRequest For(DictationLanguage choice, string? deviceLanguage, bool supportsDetection) =>
        choice switch
        {
            DictationLanguage.Dutch => Single(Dutch),
            DictationLanguage.English => Single(English),
            DictationLanguage.PhoneLanguage => Single(string.IsNullOrWhiteSpace(deviceLanguage) ? null : deviceLanguage),
            _ => supportsDetection
                ? new DictationRequest(Dutch, DutchAndEnglish, SwitchesLanguage: true)
                : Single(Dutch)
        };

    private static DictationRequest Single(string? language) => new(language, [], SwitchesLanguage: false);
}
