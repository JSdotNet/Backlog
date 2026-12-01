namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The machine a test's tools adapter manages. Every host supplies Dev PCs' Machine
/// (local ADR 0073 §7), so the per-PC folder a test reads is this machine's id,
/// never the name of the box the suite runs on.
/// </summary>
internal static class TestMachine
{
    public static readonly Machine DevPc = new(new MachineId(new Guid("e750b2e8-18ef-4c3f-b10c-767bad1152df")), "dev-pc");
}
