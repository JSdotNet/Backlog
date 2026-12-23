using System.Text.Json;

namespace Backlog.Tests;

/// <summary>
/// The recorded wire payloads under a test project's <c>Wire/Fixtures/</c> (local ADR 0085 §11; ADR
/// 0085 §4): what each exchange put on the wire before its types moved, captured from the
/// serializer of the day. A payload is written as the sync client posts it — the web defaults —
/// indented only so a reader can compare it with the contract; property names, their order and
/// every value are the wire's. Linked by each project that keeps fixtures, which copies its
/// <c>Wire/Fixtures/*.json</c> to its output.
/// </summary>
internal static class WireFixture
{
    private static readonly JsonSerializerOptions Indented = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>The envelope as the client posts it, indented.</summary>
    public static string Write<T>(T envelope) => Normalise(JsonSerializer.Serialize(envelope, Indented));

    /// <summary>The envelope a recorded payload holds, read as the service and the phone read it.</summary>
    public static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, Web)!;

    /// <summary>The recorded payload <paramref name="name"/>, line endings as the writer's.</summary>
    public static string Recorded(string name) =>
        Normalise(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Wire", "Fixtures", name + ".json")));

    /// <summary>
    /// Asserts <paramref name="actual"/> is the recorded payload <paramref name="name"/>. On a
    /// difference it leaves what it saw beside the test output as <c>&lt;name&gt;.received.json</c>,
    /// so a reader can diff the two.
    /// </summary>
    public static void AssertRecorded(string name, string actual)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Wire", "Fixtures", name + ".json");
        var recorded = File.Exists(path) ? Recorded(name) : null;
        if (string.Equals(recorded, actual, StringComparison.Ordinal)) return;

        var received = Path.ChangeExtension(path, ".received.json");
        Directory.CreateDirectory(Path.GetDirectoryName(received)!);
        File.WriteAllText(received, actual);
        Assert.Equal(recorded, actual);
    }

    private static string Normalise(string json) => json.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n');
}
