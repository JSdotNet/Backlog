namespace Backlog.Modules.DevPc.Adapters.UnitTests;

/// <summary>
/// The machine a test's tools adapter manages. Every host supplies Dev PCs' Machine
/// (local ADR 0073 §7), so the per-PC folder a test writes or asserts is this
/// machine's id, never the name of the box the suite runs on.
/// </summary>
internal static class TestMachine
{
    public static readonly Machine DevPc = new(new MachineId(new Guid("0f3c2b1a-8d4e-4c6f-9a7b-2e5d1c0b9f84")), "dev-pc");

    /// <summary>The per-PC folder's name under <c>.tools</c>.</summary>
    public static string Folder => DevPc.Id.ToString();
}
