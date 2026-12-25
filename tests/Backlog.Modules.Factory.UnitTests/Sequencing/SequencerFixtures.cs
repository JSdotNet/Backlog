using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Sequencing;

namespace Backlog.Modules.Factory.UnitTests.Sequencing;

/// <summary>
/// The configurations the sequencer suites walk: devbook's own conformance vectors, so a lane
/// is never one this suite made up. <c>valid-default-lanes</c> is the seed's Feature, Bug and
/// Spec lanes; <c>valid-every-field</c> carries a conditional approval, a <c>when</c>, Review
/// <c>sliced</c> with Implement, a fact gate, a conditional Personal Validation, and an inform.
/// </summary>
internal static class SequencerFixtures
{
    private static readonly string Folder =
        Path.Combine(RepositoryRoot.Root.FullName, "tests", "Fixtures", "factory-conformance");

    /// <summary>The seed's lanes.</summary>
    public static string DefaultLanes { get; } = Read("valid-default-lanes.json");

    /// <summary>Every field the contract defines.</summary>
    public static string EveryField { get; } = Read("valid-every-field.json");

    /// <summary>Scope continuing Update Base, Verify continuing Build &amp; Test, and Report Back
    /// and Summary continuing Create Pull Request.</summary>
    public static string Continue { get; } = Read("valid-continue.json");

    /// <summary><paramref name="configuration"/> committing <paramref name="autonomy"/>, the
    /// policy a run pinned on it follows.</summary>
    public static string WithAutonomy(string configuration, string autonomy)
    {
        var parsed = JsonNode.Parse(configuration)!.AsObject();
        parsed["autonomy"] = JsonNode.Parse(autonomy);
        return parsed.ToJsonString();
    }

    /// <summary>A run of <paramref name="configuration"/>, at its shared start.</summary>
    public static SequencerRun Run(string configuration, string? target = "plan/factory", string? defaultBranch = "main", string level = "assisted") => new()
    {
        RunId = "run-1",
        Worktree = @"D:\Repos\Example",
        Repository = "JSdotNet/Example",
        RepositoryAlias = "example",
        Version = "c1",
        Configuration = configuration,
        Level = level,
        Ceiling = level,
        TargetBranch = target,
        DefaultBranch = defaultBranch,
    };

    private static string Read(string file) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Folder, file)))!["configuration"]!.ToJsonString();
}
