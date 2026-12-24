using System.Diagnostics;

using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;

namespace Backlog.Aspire.EndToEndTests;

/// <summary>
/// The containers an AppHost run in a session worktree starts carry
/// <c>backlog.worktree=&lt;path&gt;</c>, the label the project manager's release removes a
/// worktree's containers by (local ADR 0094 §15 and §16 item 9).
///
/// <para>Closed box: the app model starts through <see cref="DistributedApplicationTestingBuilder"/>
/// with <c>BACKLOG_WORKTREE</c> set, and the label is read back off the containers with the
/// Docker CLI, the way the release finds them — nothing here reads the AppHost's own types
/// or annotations.</para>
/// </summary>
public sealed class WorktreeLabelTests
{
    private const string WorktreeVariable = "BACKLOG_WORKTREE";

    private const string Label = "backlog.worktree";

    /// <summary>The emulator containers the AppHost starts on every run.</summary>
    private static readonly string[] Emulators = ["cosmos", "storage"];

    private static readonly TimeSpan Started = TimeSpan.FromMinutes(10);

    [Fact]
    public async Task Every_emulator_container_a_worktree_run_starts_carries_the_worktree_label()
    {
        Assert.SkipUnless(
            Environment.GetEnvironmentVariable("BACKLOG_E2E") == "1",
            "Closed-box tests start the AppHost and Docker containers; set BACKLOG_E2E=1 to run them.");

        using var worktree = new TemporaryDirectory("backlog-worktree-label");
        var previous = Environment.GetEnvironmentVariable(WorktreeVariable);
        Environment.SetEnvironmentVariable(WorktreeVariable, worktree.Path);

        // Every emulator must run by one instant, well inside the deadline, so a slow start ends
        // in the timeout that names the emulator and its last state, not in a bare cancellation.
        var runningBy = DateTimeOffset.UtcNow + Started;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(Started + TimeSpan.FromMinutes(5));
        var cancellationToken = deadline.Token;

        // The emulators are persistent containers, named after the AppHost unless told
        // otherwise; a suffix of this run's own keeps them apart from the ones this
        // worktree's `aspire start` keeps, so the clean-up below removes only these.
        var suffix = Guid.NewGuid().ToString("N")[..8];

        try
        {
            // The dashboard stays on, as `aspire start` runs it: the emulators export telemetry
            // to it through Aspire's container tunnel, and with no dashboard to reach the tunnel
            // has no address and the Cosmos emulator fails to start.
            var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.Backlog_Aspire_AppHost>(
                [$"DcpPublisher:ResourceNameSuffix={suffix}"],
                (options, _) => options.DisableDashboard = false,
                cancellationToken);

            await using var app = await builder.BuildAsync(cancellationToken);
            await app.StartAsync(cancellationToken);

            var ids = await Task.WhenAll(Emulators.Select(emulator => ContainerIdOnceRunningAsync(app, emulator, runningBy, cancellationToken)));
            var started = Emulators.Zip(ids).ToDictionary(pair => pair.First, pair => pair.Second);

            var labelled = await DockerAsync(
                ["ps", "-a", "--no-trunc", "--filter", $"label={Label}={worktree.Path}", "--format", "{{.ID}}"],
                cancellationToken);

            Assert.All(started, container => Assert.True(
                labelled.Contains(container.Value),
                $"'{container.Key}' started container {container.Value[..12]}, which does not carry {Label}={worktree.Path}."));
        }
        finally
        {
            Environment.SetEnvironmentVariable(WorktreeVariable, previous);

            // Persistent containers outlive the app; remove this run's with their anonymous
            // volumes, as the release would — by the label, and by this run's name suffix for one
            // that went unlabelled.
            using var cleanUp = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var leftOver = (await DockerAsync(["ps", "-aq", "--filter", $"label={Label}={worktree.Path}"], cleanUp.Token))
                .Concat(await DockerAsync(["ps", "-aq", "--filter", $"name=-{suffix}"], cleanUp.Token))
                .Distinct()
                .ToList();
            if (leftOver.Count > 0) await DockerAsync(["rm", "-f", "-v", .. leftOver], cleanUp.Token);
        }
    }

    /// <summary>The id of the container <paramref name="resource"/> runs in, once it runs by
    /// <paramref name="runningBy"/>; past it, the state it was last in.</summary>
    private static async Task<string> ContainerIdOnceRunningAsync(
        DistributedApplication app, string resource, DateTimeOffset runningBy, CancellationToken cancellationToken)
    {
        var remaining = runningBy - DateTimeOffset.UtcNow;
        if (remaining < TimeSpan.Zero) remaining = TimeSpan.Zero;

        try
        {
            var settled = await app.ResourceNotifications.WaitForResourceAsync(
                resource,
                update => KnownResourceStates.TerminalStates.Contains(update.Snapshot.State?.Text)
                          || (update.Snapshot.State?.Text == KnownResourceStates.Running && ContainerId(update.Snapshot) is not null),
                cancellationToken).WaitAsync(remaining, cancellationToken);
            return ContainerId(settled.Snapshot) is { } id && settled.Snapshot.State?.Text == KnownResourceStates.Running
                ? id
                : throw new InvalidOperationException(
                    $"'{resource}' did not start: {settled.Snapshot.State?.Text}. The test's output carries the AppHost's log.");
        }
        catch (TimeoutException)
        {
            var last = app.ResourceNotifications.TryGetCurrentState(resource, out var current)
                ? $"{current.Snapshot.State?.Text ?? "no state"}"
                : "never reported";
            throw new TimeoutException($"'{resource}' did not run its container within {Started}; its last state: {last}.");
        }
    }

    private static string? ContainerId(CustomResourceSnapshot snapshot) =>
        snapshot.Properties.FirstOrDefault(property => property.Name == "container.id")?.Value?.ToString() is { Length: > 0 } id
            ? id
            : null;

    /// <summary>Runs the Docker CLI and answers its output lines.</summary>
    private static async Task<IReadOnlyList<string>> DockerAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo("docker")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);

        using var docker = Process.Start(start) ?? throw new InvalidOperationException("docker did not start.");
        var output = docker.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = docker.StandardError.ReadToEndAsync(cancellationToken);
        await docker.WaitForExitAsync(cancellationToken);

        if (docker.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"docker {string.Join(' ', arguments)} exited {docker.ExitCode}: {await error}");
        }

        return (await output).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
