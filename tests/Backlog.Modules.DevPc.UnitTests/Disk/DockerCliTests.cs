using System.ComponentModel;
using Backlog.Modules.DevPc.Cli.Disk;
using Microsoft.Extensions.Time.Testing;
using DevToolProcessLaunch = Backlog.Modules.DevPc.Cli.DevToolProcessLaunch;
using DevToolProcessResult = Backlog.Modules.DevPc.Cli.DevToolProcessResult;
using IDevToolProcessRunner = Backlog.Modules.DevPc.Cli.IDevToolProcessRunner;

namespace Backlog.Modules.DevPc.UnitTests.Disk;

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
        var runner = new AnsweringRunner(launch => launch.Arguments[0] switch
        {
            "system" => new DevToolProcessResult(0, Df, string.Empty),
            "image" => new DevToolProcessResult(0, "4GB\n3.5GB\n512MB\n", string.Empty),
            _ => new DevToolProcessResult(0, string.Empty, string.Empty)
        });

        var usage = await new DockerCli(runner).ReadAsync(Ct);

        Assert.Equal(DockerState.Ready, usage.State);
        Assert.Equal(new DockerDataRow(DockerDataKind.Images, 24, 5, 21_600_000_000, 14_300_000_000), usage.Row(DockerDataKind.Images));
        Assert.Equal(new DockerDataRow(DockerDataKind.Containers, 9, 3, 1_900_000_000, 1_400_000_000), usage.Row(DockerDataKind.Containers));
        Assert.Equal(new DockerDataRow(DockerDataKind.Volumes, 7, 4, 8_400_000_000, 2_100_000_000), usage.Row(DockerDataKind.Volumes));
        Assert.Equal(new DockerDataRow(DockerDataKind.BuildCache, 212, 0, 9_800_000_000, 9_800_000_000), usage.Row(DockerDataKind.BuildCache));
        Assert.Equal(3, usage.DanglingImages);
        Assert.Equal(8_012_000_000, usage.DanglingImageBytes);
        Assert.Empty(usage.StoppedContainers);
        Assert.Contains(runner.Launches, launch => launch.Arguments.SequenceEqual(["system", "df", "--format", "{{json .}}"]));
        Assert.All(runner.Launches, launch => Assert.Equal("docker", launch.FileName));
    }

    [Fact]
    public async Task A_read_gives_each_stopped_container_its_origin_size_and_when_it_stopped()
    {
        var usage = await new DockerCli(Containers(), repositoryOf: path => path == @"D:\wt\one" ? @"D:\Repos\Backlog" : null).ReadAsync(Ct);

        Assert.Equal(
            [
                new StoppedContainer("aaa", "cosmos", new ContainerOrigin(ContainerOriginKind.Repository, "Backlog", @"D:\Repos\Backlog"), new DateTimeOffset(2026, 12, 20, 8, 0, 0, TimeSpan.Zero), 700_000_000),
                new StoppedContainer("bbb", "db", ContainerOrigin.Unknown, null, 0, AnonymousVolumes: 1)
            ],
            usage.StoppedContainers);
    }

    [Fact]
    public async Task Sizes_that_take_too_long_leave_the_containers_on_the_list()
    {
        var time = new FakeTimeProvider();
        var runner = Containers(sizes: false);

        var reading = new DockerCli(runner, time).ReadAsync(Ct);
        await Polling.WaitUntilAsync(() => Task.FromResult(runner.Launches.Count == 5));
        time.Advance(DockerCli.SizeDeadline);
        var usage = await reading.WaitAsync(Ct);

        Assert.Equal(DockerState.Ready, usage.State);
        Assert.Equal("Docker did not answer within 60 seconds and was stopped. Is Docker Desktop running?", usage.SizeProblem);
        Assert.Equal(2, usage.StoppedContainers.Count);
        Assert.All(usage.StoppedByOrigin, group => Assert.Null(group.SizeBytes));
    }

    [Fact]
    public async Task A_container_removed_while_docker_is_read_does_not_fail_the_read()
    {
        var usage = await new DockerCli(Containers(inspectExit: 1, inspectError: "Error response from daemon: No such container: ccc\n")).ReadAsync(Ct);

        Assert.Equal(DockerState.Ready, usage.State);
        Assert.Equal(["aaa", "bbb"], usage.StoppedContainers.Select(container => container.Id));
    }

    [Fact]
    public async Task The_condition_of_a_container_says_whether_it_runs_and_leaves_out_one_that_is_gone()
    {
        var conditions = await new DockerCli(Containers(inspectExit: 1, inspectError: "Error response from daemon: No such container: ddd\n")).ConditionsAsync(["aaa", "bbb", "ccc", "ddd"], Ct);

        Assert.Null(conditions.Problem);
        Assert.Equal([("aaa", true), ("bbb", true), ("ccc", false)], conditions.Containers.Select(container => (container.Id, container.IsStopped)));
    }

    [Fact]
    public async Task A_removal_names_the_containers_takes_their_volumes_without_a_name_and_never_forces()
    {
        var ids = Enumerable.Range(0, DockerCli.RemovalBatch + 1).Select(index => $"id{index}").ToList();
        var runner = new AnsweringRunner(launch => new DevToolProcessResult(0, string.Join('\n', launch.Arguments.Skip(3)), string.Empty));

        var removal = await new DockerCli(runner).RemoveAsync(ids, Ct);

        Assert.Equal(new DockerRemoval(ids.Count), removal);
        Assert.Equal(2, runner.Launches.Count);
        Assert.All(runner.Launches, launch => Assert.Equal(["container", "rm", "--volumes"], launch.Arguments.Take(3)));
        Assert.Equal(ids, runner.Launches.SelectMany(launch => launch.Arguments.Skip(3)));
        Assert.DoesNotContain(runner.Launches.SelectMany(launch => launch.Arguments), argument => argument is "--force" or "-f");
    }

    [Fact]
    public async Task A_container_that_runs_again_stays_and_the_others_go()
    {
        var runner = new AnsweringRunner(_ => new DevToolProcessResult(1, "aaa\n", "Error response from daemon: cannot remove container \"db\": container is running\n"));

        var removal = await new DockerCli(runner).RemoveAsync(["aaa", "bbb"], Ct);

        Assert.Equal(new DockerRemoval(1, "Docker refused: Error response from daemon: cannot remove container \"db\": container is running"), removal);
    }

    [Fact]
    public async Task A_removal_that_hangs_is_stopped_at_its_deadline()
    {
        var time = new FakeTimeProvider();
        var runner = new AnsweringRunner(_ => null);

        var removing = new DockerCli(runner, time).RemoveAsync(["aaa"], Ct);
        await runner.Started.Task.WaitAsync(Ct);
        time.Advance(DockerCli.CleanUpDeadline);

        Assert.Equal(new DockerRemoval(0, "Docker did not answer within 5 minutes and was stopped. Is Docker Desktop running?"), await removing.WaitAsync(Ct));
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
        Assert.Equal("Docker refused: Error response from daemon: a prune operation is already running", step.Problem);
    }

    /// <summary>A Docker with two stopped containers, one from a worktree, and one that started since it was listed.</summary>
    private static AnsweringRunner Containers(bool sizes = true, int inspectExit = 0, string inspectError = "") => new(launch => launch.Arguments switch
    {
        ["ps", ..] when launch.Arguments.Contains("--size") => sizes ? new DevToolProcessResult(0, "aaa 700MB (virtual 3GB)\nbbb 0B (virtual 90MB)\n", string.Empty) : null,
        ["ps", ..] => new DevToolProcessResult(0, "aaa\nbbb\nccc\n", string.Empty),
        ["container", "inspect", ..] => new DevToolProcessResult(inspectExit, Inspected, inspectError),
        ["system", ..] => sizes ? new DevToolProcessResult(0, Df, string.Empty) : null,
        _ => new DevToolProcessResult(0, string.Empty, string.Empty)
    });

    private const string Inspected = """
        {"Id":"aaa","Name":"/cosmos","State":{"Status":"exited","FinishedAt":"2026-12-20T08:00:00Z"},"Labels":{"backlog.worktree":"D:\\wt\\one"},"Networks":{"bridge":{}},"Mounts":[]}
        {"Id":"bbb","Name":"/db","State":{"Status":"created","FinishedAt":"0001-01-01T00:00:00Z"},"Labels":null,"Networks":{},"Mounts":[{"Type":"volume","Name":"73adc16d76c9d0c40bc5564e7d66aa56ff869e58b5d0772541d225fcb8906813","Source":""},{"Type":"volume","Name":"db-data","Source":""}]}
        {"Id":"ccc","Name":"/web","State":{"Status":"running","FinishedAt":"0001-01-01T00:00:00Z"},"Labels":{},"Networks":{},"Mounts":[]}
        """;

    /// <summary>Records each launch and answers it; a null answer hangs until the launch is cancelled.</summary>
    private sealed class AnsweringRunner(Func<DevToolProcessLaunch, DevToolProcessResult?> answer) : IDevToolProcessRunner
    {
        public List<DevToolProcessLaunch> Launches { get; } = [];

        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public CancellationToken Token { get; private set; }

        public async Task<DevToolProcessResult> RunAsync(DevToolProcessLaunch launch, CancellationToken ct)
        {
            lock (Launches) Launches.Add(launch);
            Token = ct;
            var result = answer(launch);
            Started.TrySetResult();
            if (result is null) await Task.Delay(Timeout.Infinite, ct);

            return result!;
        }
    }
}
