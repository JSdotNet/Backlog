namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>Answers the one guide it was given, as the guide file beside the list would; null for a list without one.</summary>
internal sealed class FixedGuide(SetupGuide? guide) : ISetupGuideSource
{
    public Task<SetupGuide?> ReadAsync(CancellationToken ct = default) => Task.FromResult(guide);
}
