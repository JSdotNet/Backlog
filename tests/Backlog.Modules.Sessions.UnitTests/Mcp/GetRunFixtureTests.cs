using System.Text.Json;
using System.Text.Json.Nodes;

using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.DeliveryRuns;

using Microsoft.Extensions.Time.Testing;

using ModelContextProtocol;

namespace Backlog.Modules.Sessions.UnitTests.Mcp;

/// <summary>
/// Holds <c>plugins/backlog-herdr/tests/fixtures/get-run.json</c>, the answer the project
/// manager's tests read, to what <c>get_run</c> answers for the same run.
/// </summary>
public sealed class GetRunFixtureTests : IDisposable
{
    private const string Worktree = @"D:\Repos\Backlog\.claude\worktrees\example";

    private readonly TemporaryDirectory _temp = new("backlog-get-run-fixture-tests");

    [Fact]
    public async Task The_run_the_project_manager_s_tests_read_is_what_get_run_answers()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 20, 3, 15, 0, TimeSpan.Zero));
        var surface = new LocalDeliverySurfaceLifecycle(_temp.Path, "6b8e6f0c-1a4f-4a2e-9f4b-6a2c0f5d3a71", "DEV-TOWER", clock: clock);

        var started = await surface.StartRunAsync(
            Worktree,
            "flow-code",
            "Add an entry in two steps",
            ["Scope", "Implement", "Review", "Build & Test", "Verify", "Spec Check", "Personal Validation"],
            "feature",
            cancellationToken: TestContext.Current.CancellationToken).OkAsync();

        await ReportAsync(0, "Outcome: scoped. Kind: feature.\nUnchaptered criteria: none.\n\nAssumptions: none");
        await ReportAsync(1, null);
        await ReportAsync(2, "No open blocker.");
        await ReportAsync(3, "12 tests, 12 passed.");
        await ReportAsync(4, "1 scenario passed.");
        await ReportAsync(5, "1 marked row, aligned.\n\nTrace: `.evidence/publish/abc1234/trace.json`");

        var answer = await new SurfaceToolsUnderTest(surface).GetRun.GetRunAsync(Worktree, started.RunId, TestContext.Current.CancellationToken);

        // The options the server writes a tool's answer with.
        var wire = JsonSerializer.SerializeToNode(answer, McpJsonUtilities.DefaultOptions)!;
        wire["id"] = "run-example";

        var fixture = JsonNode.Parse(await File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "backlog-herdr", "get-run.json"),
            TestContext.Current.CancellationToken));

        Assert.True(JsonNode.DeepEquals(fixture, wire), $"get_run answers otherwise than the fixture:\n{wire}");

        async Task ReportAsync(int stage, string? output)
        {
            await surface.UpdateStageAsync(Worktree, started.RunId, stage, "in_progress", cancellationToken: TestContext.Current.CancellationToken).OkAsync();
            clock.Advance(TimeSpan.FromMinutes(1));
            await surface.UpdateStageAsync(Worktree, started.RunId, stage, "done", output, cancellationToken: TestContext.Current.CancellationToken).OkAsync();
        }
    }

    public void Dispose() => _temp.Dispose();
}
