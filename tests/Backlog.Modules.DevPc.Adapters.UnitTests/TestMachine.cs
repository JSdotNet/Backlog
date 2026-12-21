namespace Backlog.Modules.DevPc.Adapters.UnitTests;

/// <summary>
/// The PC a test's tools adapter manages. Every host hands Dev PC this PC's key
/// (local ADR 0073 §7, local ADR 0103), so the per-PC folder a test writes or asserts is
/// that key, never the name of the box the suite runs on.
/// </summary>
internal static class TestMachine
{
    public static readonly PcFolder DevPc = new("0f3c2b1a-8d4e-4c6f-9a7b-2e5d1c0b9f84", "dev-pc");

    /// <summary>The per-PC folder's name under <c>.tools</c>.</summary>
    public static string Folder => DevPc.Key;
}
