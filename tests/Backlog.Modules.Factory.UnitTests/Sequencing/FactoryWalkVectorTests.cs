using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Autonomy;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Checking;
using Backlog.Modules.Factory.Sequencing;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.UnitTests.Sequencing;

/// <summary>
/// The sequencer held to devbook's walk vectors
/// (<c>JSdotNet/devbook:plugins/delivery/resources/factory/walks/*.json</c>), copied to
/// <c>tests/Fixtures/factory-walks/</c> at the release <see cref="FactoryContractPinTests"/> pins. Each vector is driven through
/// <see cref="FactorySequencing"/> as the runner drives it: <c>start_run</c>, then per step
/// <c>complete_step</c> — a gate answered through <c>decide_gate</c> first — and
/// <c>next_step</c>, which must repeat the answer and change nothing. Backlog adds envelope keys
/// of its own (<c>runId</c>, <c>stageIndex</c>, <c>version</c>, <c>lane</c>, <c>level</c> and the
/// like); every key the vector expects must deep-equal, <c>skipped</c> included.
/// </summary>
public sealed class FactoryWalkVectorTests
{
    private const string Alias = "example";
    private const string Repository = "JSdotNet/Example";
    private const string Worktree = @"D:\Repos\Example";
    private const string RunId = "walk";

    private static readonly string Walks = Path.Combine(RepositoryRoot.Root.FullName, "tests", "Fixtures", "factory-walks");
    private static readonly string Conformance = Path.Combine(RepositoryRoot.Root.FullName, "tests", "Fixtures", "factory-conformance");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public static TheoryData<string> Vectors()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.EnumerateFiles(Walks, "*.json").Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetFileName(file));
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Vectors))]
    public async Task Every_walk_vector_agrees_with_the_sequencer(string file)
    {
        var walk = JsonNode.Parse(File.ReadAllText(Path.Combine(Walks, file)))!.AsObject();
        Assert.False(string.IsNullOrWhiteSpace(walk["description"]?.GetValue<string>()));

        var start = walk["start"]!.AsObject();
        var configurations = new FakeConfigurations();
        configurations.Hold(Alias, ConfigurationOf(walk));
        var workspace = new FakeWorkspace
        {
            Branches = new RunBranches(Text(start["target"]), Text(start["defaultBranch"])),
            Changed = null,
        };
        var autonomy = new FakeAutonomy();
        if (Text(start["level"]) is { } level) autonomy.Record = autonomy.Record with { Level = AutonomyLevels.Parse(level)!.Value };
        var sequencing = new FactorySequencing(
            configurations, autonomy, new InMemoryRunStore(), workspace, new FakeRunRecords(), new FakeEntries(), new FakeReviewer(),
            new FakeTimeProvider(new DateTimeOffset(2026, 12, 16, 9, 0, 0, TimeSpan.Zero)),
            new SequencerWaitOptions(TimeSpan.Zero, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1)));

        var steps = walk["steps"]!.AsArray();
        var started = await sequencing.StartAsync(Worktree, RunId, Repository, Alias, Text(start["flow"]), FactoryConfigurationFile.Path, null, null, null, Cancellation);
        AssertAgrees(steps[0]!["expect"]!.AsObject(), started, $"{file}: the first answer");

        for (var i = 1; i < steps.Count; i++)
        {
            var complete = steps[i]!["complete"]!.AsObject();
            var expect = steps[i]!["expect"]!.AsObject();
            var step = complete["step"]!.GetValue<string>();
            var outcome = complete["outcome"]!.GetValue<string>();
            var at = $"{file}: answer {i}, after {step}: {outcome}";

            workspace.Changed = complete["changed"] is JsonArray changed ? Paths(changed) : null;
            workspace.Size = complete["size"] is JsonObject size ? new ChangeSize(Paths(size["paths"]!.AsArray()), size["lines"]!.GetValue<int>()) : null;

            var standing = await sequencing.NextStepAsync(RunId, Cancellation);
            if (standing["gate"] is JsonObject gate && gate["id"]?.GetValue<string>() == step)
            {
                await sequencing.DecideGateAsync(RunId, step, outcome, note: null, Cancellation);
            }

            var answer = await sequencing.CompleteStepAsync(RunId, step, outcome, output: null, kind: Text(complete["kind"]), Cancellation);
            AssertAgrees(expect, answer, at);

            var again = await sequencing.NextStepAsync(RunId, Cancellation);
            var repeated = (JsonObject)expect.DeepClone();
            repeated.Remove("skipped");
            AssertAgrees(repeated, again, $"{at}: next_step repeats the answer");
            Assert.Equal(expect.ContainsKey("continues"), answer.ContainsKey("continues"));
        }
    }

    [Fact]
    public void The_vectors_cover_every_answer_the_sequencer_gives()
    {
        var answers = Directory.EnumerateFiles(Walks, "*.json")
            .SelectMany(path => JsonNode.Parse(File.ReadAllText(path))!["steps"]!.AsArray())
            .Select(step => step!["expect"]!.AsObject())
            .ToList();

        Assert.Contains(answers, a => a.ContainsKey("step"));
        Assert.Contains(answers, a => a.ContainsKey("together") && Text(a["mode"]) == "sliced");
        Assert.Contains(answers, a => a.ContainsKey("together") && Text(a["mode"]) == "together");
        Assert.Contains(answers, a => a.ContainsKey("continues"));
        Assert.Contains(answers, a => a.ContainsKey("gate"));
        Assert.Contains(answers, a => a.ContainsKey("done"));
        Assert.Contains(answers, a => a["skipped"] is JsonArray s && s.Any(entry => entry!.AsObject().ContainsKey("gate")));
        Assert.Contains(answers, a => a["skipped"] is JsonArray s && s.Any(entry => entry!.AsObject().ContainsKey("when")));
    }

    /// <summary>The configuration a vector walks: its own, or the file its <c>from</c> names —
    /// <c>lanes.json</c> being the embedded default lanes.</summary>
    private static string ConfigurationOf(JsonObject walk)
    {
        if (walk["configuration"] is JsonObject inline) return inline.ToJsonString();

        var from = walk["from"]!.GetValue<string>();
        var file = from == "lanes.json"
            ? JsonNode.Parse(FactoryContractResources.DefaultLanes)!.AsObject()
            : JsonNode.Parse(File.ReadAllText(Path.Combine(Conformance, Path.GetFileName(from))))!.AsObject();

        return (file["configuration"] ?? file).ToJsonString();
    }

    private static void AssertAgrees(JsonObject expected, JsonObject actual, string at)
    {
        foreach (var (key, value) in expected)
        {
            Assert.True(
                JsonNode.DeepEquals(value, actual[key]),
                $"{at}: '{key}' was {actual[key]?.ToJsonString() ?? "absent"}, the vector expects {value?.ToJsonString() ?? "null"}.");
        }
    }

    private static List<string> Paths(JsonArray paths) => [.. paths.Select(path => path!.GetValue<string>())];

    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
