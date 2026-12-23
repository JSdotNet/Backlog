namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The PC a test's tools adapter manages. Every host hands Dev PC this PC's key
/// (local ADR 0073 §7, local ADR 0103), so the per-PC folder a test reads is that key,
/// never the name of the box the suite runs on.
/// </summary>
internal static class TestMachine
{
    public static readonly PcFolder DevPc = new("e750b2e8-18ef-4c3f-b10c-767bad1152df", "dev-pc");
}
