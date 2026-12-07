using Backlog.SharedKernel;

namespace Backlog.Tests;

/// <summary>
/// One switch, so a test can turn sync on and off. The real store reads a
/// catalog and a file, and neither is what anything here is about — nothing in
/// the suites that link it asks which key it was handed, because each subject asks
/// about exactly one.
/// </summary>
internal sealed class StubFeatureSettings(bool enabled) : IAppFeatureSettings
{
    private bool _enabled = enabled;

    public event Action? Changed;

    public AppFeatureSettings Current { get; } = new();

    public string SettingsPath => "in memory";

    public bool IsEnabled(string key) => _enabled;

    public string? SetEnabled(string key, bool enabled)
    {
        _enabled = enabled;
        Changed?.Invoke();
        return null;
    }
}
