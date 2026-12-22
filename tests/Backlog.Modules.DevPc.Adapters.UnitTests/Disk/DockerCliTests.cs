using System.ComponentModel;
using Backlog.Modules.DevPc.Adapters.Disk;
using Microsoft.Extensions.Time.Testing;
using DevToolProcessLaunch = Backlog.Modules.DevPc.Adapters.DevToolProcessLaunch;
using DevToolProcessResult = Backlog.Modules.DevPc.Adapters.DevToolProcessResult;
using IDevToolProcessRunner = Backlog.Modules.DevPc.Adapters.IDevToolProcessRunner;

namespace Backlog.Modules.DevPc.Adapters.UnitTests.Disk;

/// <summary>
/// Docker through its own command, over a runner that answers as <c>docker</c> would
/// (.devbook/domain/dev-pc-management/features.md#docker-data): no real Docker is asked.
/// </summary>
public sealed class DockerCliTests
{
    private const string Df = """
        {"Active":"5","Reclaimable":"14.3GB (66%)","Size":"21.6GB","TotalCount":"24","Type":"Images"}
        {"Active":"3","Reclaimable":"1.4GB (73%)","Size":"1.9GB","TotalCount":"9","Type":"Containers"}
        {"Active":"4","Reclaimable":"2.1GB (25%)","Size":"8.4GB","TotalCount":"7","Type":"Local Volumes"}
        {"Active":"0","Reclaimable":"9.8GB","Size":"9.8GB","TotalCount":"212","Type":"Build Cache"}
        """;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_read_gives_each_kind_its_count_size_and_reclaimable_space_and_the_dangling_images()
    {
        var runner = new AnsweringRunner(launch => launch.Arguments[0] == "system"
            ? new DevToolProcessResult(0, Df, string.Empty)
            : new DevToolProcessResult(0, "4GB\n3.5GB\n512MB\n", string.Empty));

        var usage = await new DockerCli(runner).ReadAsync(Ct);

        Assert.Equal(DockerState.Ready, usage.State);
        Assert.Equal(new DockerDataRow(DockerDataKind.Images, 24, 5, 21_600_000_000, 14_300_000_000), usage.Row(DockerDataKind.Images));
        Assert.Equal(new DockerDataRow(DockerDataKind.Containers, 9, 3, 1_900_000_000, 1_400_000_000), usage.Row(DockerDataKind.Containers));
        Assert.Equal(new DockerDataRow(DockerDataKind.Volumes, 7, 4, 8_400_000_000, 2_100_000_000), usage.Row(DockerDataKind.Volumes));
        Assert.Equal(new DockerDataRow(DockerDataKind.BuildCache, 212, 0, 9_800_000_000, 9_800_000_000), usage.Row(DockerDataKind.BuildCache));
        Assert.Equal(3, usage.DanglingImages);
        Assert.Equal(8_012_000_000, usage.DanglingImageBytes);
        Assert.Equal(["system", "df", "--format", "{{json .}}"], runner.Launches[0].Arguments);
        Assert.All(runner.Launches, launch => Assert.Equal("docker", launch.FileName));
    }

    [Theory]
    [InlineData("0B", 0)]
    [InlineData("512kB", 512_000)]
    [InlineData("1.25GB (40%)", 1_250_000_000)]
    [InlineData("2TB", 2_000_000_000_000)]
    [InlineData("N/A", 0)]
    public void A_size_is_read_in_decimal_units(string text, long bytes) =>
        Assert.Equal(bytes, DockerCli.ParseSize(text));

    [Fact]
    public async Task Without_the_docker_command_docker_is_not_installed()
    {
        var usage = await new DockerCli(new AnsweringRunner(_ => throw new Win32Exception(2, "The system cannot find the file specified."))).ReadAsync(Ct);

        Assert.Equal(DockerState.NotInstalled, usage.State);
        Assert.Equal("Docker is not installed on this PC.", usage.Problem);
    }

    [Fact]
    public async Task A_docker_that_does_not_answer_is_stopped_at_the_deadline_and_reported()
    {
        var time = new FakeTimeProvider();
        var runner = new AnsweringRunner(_ => null);

        var reading = new DockerCli(runner, time).ReadAsync(Ct);
        await runner.Started.Task.WaitAsync(Ct);
        time.Advance(DockerCli.ReadDeadline);
        var usage = await reading.WaitAsync(Ct);

        Assert.Equal(DockerState.NotResponding, usage.State);
        Assert.Equal("Docker did not answer within 20 seconds and was stopped. Is Docker Desktop running?", usage.Problem);
        Assert.True(runner.Token.IsCancellationRequested, "The hanging docker command is cancelled, which stops it.");
    }

    [Fact]
    public async Task An_engine_that_is_not_running_is_reported_in_dockers_own_words()
    {
        var runner = new AnsweringRunner(_ => new DevToolProcessResult(
            1,
            string.Empty,
            "error during connect: Get \"http://%2F%2F.%2Fpipe%2FdockerDesktopLinuxEngine/v1.47/system/df\": open //./pipe/dockerDesktopLinuxEngine: The system cannot find the file specified.\n"));

        var usage = await new DockerCli(runner).ReadAsync(Ct);

        Assert.Equal(DockerState.NotResponding, usage.State);
        Assert.StartsWith("Docker did not answer: error during connect:", usage.Problem, StringComparison.Ordinal);
        Assert.Single(runner.Launches);
    }

    [Theory]
    [InlineData(DockerCleanupTarget.StoppedContainers, "container prune --force")]
    [InlineData(DockerCleanupTarget.DanglingImages, "image prune --force")]
    [InlineData(DockerCleanupTarget.BuildCache, "builder prune --force")]
    public async Task A_clean_up_runs_the_one_prune_of_its_target_and_never_all_or_a_volume(DockerCleanupTarget target, string arguments)
    {
        var runner = new AnsweringRunner(_ => new DevToolProcessResult(0, "Total reclaimed space: 1.4GB", string.Empty));

        var step = await new DockerCli(runner).CleanUpAsync(target, Ct);

        Assert.True(step.Succeeded);
        var launch = Assert.Single(runner.Launches);
        Assert.Equal(arguments, string.Join(' ', launch.Arguments));
        Assert.DoesNotContain(launch.Arguments, argument => argument is "--all" or "-a" or "volume" or "--volumes");
    }

    [Fact]
    public async Task A_clean_up_docker_refuses_fails_with_its_reason()
    {
        var runner = new AnsweringRunner(_ => new DevToolProcessResult(1, string.Empty, "Error response from daemon: a prune operation is already running\n"));

        var step = await new DockerCli(runner).CleanUpAsync(DockerCleanupTarget.BuildCache, Ct);

        Assert.False(step.Succeeded);
        Assert.Equal("Docker did not answer: Error response from daemon: a prune operation is already running", step.Problem);
    }

    /// <summary>Records each launch and answers it; a null answer hangs until the launch is cancelled.</summary>
    private sealed class AnsweringRunner(Func<DevToolProcessLaunch, DevToolProcessResult?> answer) : IDevToolProcessRunner
    {
        public List<DevToolProcessLaunch> Launches { get; } = [];

        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public CancellationToken Token { get; private set; }

        public async Task<DevToolProcessResult> RunAsync(DevToolProcessLaunch launch, CancellationToken ct)
        {
            Launches.Add(launch);
            Token = ct;
            var result = answer(launch);
            Started.TrySetResult();
            if (result is null) await Task.Delay(Timeout.Infinite, ct);

            return result!;
        }
    }
}
