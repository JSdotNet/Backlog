using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
namespace Backlog.Modules.Sessions.UnitTests.Mcp;

/// <summary>
/// What the delivery-surface tools relay when a delivery-run rule refuses, over the real
/// lifecycle: the published edge keeps what it published, byte for byte (local ADR 0079 §3).
/// <para>
/// The tool raises the same exception, of the same type and with the same message, that
/// reached the MCP SDK before the lifecycle returned a <c>Result</c>; the SDK words it as
/// <c>An error occurred invoking '&lt;tool&gt;'.</c>, which <c>McpEndpointGateTests</c> pins
/// end to end. The messages are spelled out rather than read off the guards, because the
/// spelling is what the edge published.
/// </para>
/// </summary>
public sealed class SurfaceToolsRefusalTests : IDisposable
{
    private const string Machine = "DEV-TOWER";
    private const string MachineId = "6b8e6f0c-1a4f-4a2e-9f4b-6a2c0f5d3a71";
    private const string Worktree = @"D:\Repos\Backlog\.claude\worktrees\surface-refusals";

    private static readonly string[] Stages = ["Scope", "Implement"];

    private readonly TemporaryDirectory _temp = new("backlog-surface-refusal-tests");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_unknown_trigger_is_relayed_as_the_argument_exception_on_trigger()
    {
        var tools = Tools();

        var refused = await Assert.ThrowsAsync<ArgumentException>(() =>
            tools.StartRun.StartRunAsync(Worktree, "flow-code", "Run", Stages, trigger: "cron", cancellationToken: Ct));

        Assert.Equal("trigger", refused.ParamName);
        Assert.Equal(
            "'cron' is not a trigger. Use one of: attended, scheduled. (Parameter 'trigger')",
            refused.Message);
    }

    [Fact]
    public async Task A_stage_outside_the_list_is_relayed_as_the_out_of_range_exception_on_stage_index()
    {
        var tools = Tools();
        var started = await tools.StartRun.StartRunAsync(Worktree, "flow-code", "Run", Stages, cancellationToken: Ct);

        var refused = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            tools.UpdateStage.UpdateStageAsync(Worktree, started.RunId, 2, "done", cancellationToken: Ct));

        Assert.Equal("stageIndex", refused.ParamName);
        Assert.Equal(2, refused.ActualValue);
        Assert.Equal(
            $"Run '{started.RunId}' has 2 stage(s); there is no stage 2. (Parameter 'stageIndex'){Environment.NewLine}Actual value was 2.",
            refused.Message);
    }

    [Fact]
    public async Task An_unknown_stage_status_is_relayed_as_the_argument_exception_on_status()
    {
        var tools = Tools();
        var started = await tools.StartRun.StartRunAsync(Worktree, "flow-code", "Run", Stages, cancellationToken: Ct);

        var refused = await Assert.ThrowsAsync<ArgumentException>(() =>
            tools.UpdateStage.UpdateStageAsync(Worktree, started.RunId, 0, "completed", cancellationToken: Ct));

        Assert.IsNotType<ArgumentOutOfRangeException>(refused);
        Assert.Equal("status", refused.ParamName);
        Assert.Equal(
            "'completed' is not a stage status. Use one of: in_progress, done, blocked, skipped. (Parameter 'status')",
            refused.Message);
    }

    [Fact]
    public async Task A_status_a_run_cannot_finish_on_is_relayed_as_the_argument_exception_on_status()
    {
        var tools = Tools();
        var started = await tools.StartRun.StartRunAsync(Worktree, "flow-code", "Run", Stages, cancellationToken: Ct);

        var refused = await Assert.ThrowsAsync<ArgumentException>(() =>
            tools.FinishRun.FinishRunAsync(Worktree, started.RunId, "completed", cancellationToken: Ct));

        Assert.Equal("status", refused.ParamName);
        Assert.Equal(
            "'completed' is not a status a run can finish on. Use one of: done, blocked, parked, cancelled. (Parameter 'status')",
            refused.Message);
    }

    public void Dispose() => _temp.Dispose();

    private SurfaceToolsUnderTest Tools() => new(new LocalDeliverySurfaceLifecycle(_temp.Path, MachineId, Machine));
}
