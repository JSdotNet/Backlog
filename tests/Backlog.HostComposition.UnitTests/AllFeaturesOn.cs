using Backlog.SharedKernel;

namespace Backlog.HostComposition.UnitTests;

/// <summary>Feature settings with every key on, so a harness test composes every module
/// whatever this machine's own settings say.</summary>
internal sealed class AllFeaturesOn : IAppFeatureSettings
{
    public event Action? Changed;

    public AppFeatureSettings Current { get; } = new();

    public string SettingsPath => "(replaced for this test)";

    public bool IsEnabled(string key) => true;

    public string? SetEnabled(string key, bool enabled)
    {
        Changed?.Invoke();
        return null;
    }
}
