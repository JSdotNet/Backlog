using Backlog.Modules.DevPc.Adapters.Disk;
using Backlog.Modules.DevPc.Adapters.FileSystem;
using Backlog.Modules.DevPc.Disk;
using Backlog.Modules.DevPc.UI.DevPcs;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.DevPc.UnitTests.Disk;

/// <summary>
/// Docker on the Disk space screen (.devbook/domain/dev-pc-management/features.md#docker-data), over the
/// service the hosts compose and the harness's simulated Docker: 41.7 GB, of which stopped containers
/// (1.4 GB), 6 images no tag points to (8 GB) and the build cache (9.8 GB) can go.
/// </summary>
public sealed class DockerSpaceScreensTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("devpcs-docker-screens");
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero));

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Docker_beside_the_worktrees()
    {
        using var context = Context(new RecordingEngine(SimulatedDocker.Sample(_time, TimeSpan.Zero)));

        var screen = context.Render<DevPcsDiskScreen>();

        screen.WaitForAssertion(() => Assert.NotNull(screen.Find("[data-testid=devpcs-disk-removable]")));
        screen.WaitForAssertion(() => Assert.Equal("Docker: 41.7 GB", screen.Find("[data-testid=devpcs-docker-heading]").TextContent.Trim()));
        Assert.Equal(
            ["Images 24 21.6 GB 14.3 GB", "Containers 9 1.9 GB 1.4 GB", "Volumes 7 8.4 GB 2.1 GB", "Build cache 212 9.8 GB 9.8 GB"],
            screen.FindAll("[data-testid=devpcs-docker-usage] tbody tr").Select(Text));
        Assert.Equal(
            ["Stopped containers (6) up to 1.4 GB", "Images no tag points to (6) up to 8.0 GB", "Build cache up to 9.8 GB"],
            screen.FindAll(".devpcs-docker__picks .devpcs-item").Select(Text));
        Assert.Equal("Volumes stay: they hold data.", screen.Find("[data-testid=devpcs-docker-volumes]").TextContent.Trim());
    }

    [Fact]
    public void Nothing_is_cleaned_up_before_the_confirmation()
    {
        var engine = new RecordingEngine(SimulatedDocker.Sample(_time, TimeSpan.Zero));
        using var context = Context(engine);
        var card = OpenConfirmation(context);

        Assert.Equal("Docker estimates this frees up to 19.2 GB. It cannot be undone.", card.Find("[data-testid=devpcs-docker-confirm-lead]").TextContent.Trim());
        Assert.Equal(
            ["Stopped containers (6) up to 1.4 GB", "Images no tag points to (6) up to 8.0 GB", "Build cache up to 9.8 GB"],
            card.FindAll("[data-testid=devpcs-docker-confirm-list] .devpcs-item").Select(Text));
        Assert.Empty(engine.CleanedUp);

        Press(card, "[data-testid=devpcs-docker-keep]");

        card.WaitForElement("[data-testid=devpcs-docker-usage]");
        Assert.Empty(engine.CleanedUp);
    }

    [Fact]
    public async Task Only_what_was_confirmed_is_cleaned_up()
    {
        var engine = new RecordingEngine(SimulatedDocker.Sample(_time, TimeSpan.Zero));
        using var context = Context(engine);
        var card = context.Render<DiskDockerCard>();
        card.WaitForElement("[data-testid=devpcs-docker-usage]");
        await card.InvokeAsync(() => card.Find("[data-testid=devpcs-docker-pick-buildcache] input").Change(false));

        Press(card, "[data-testid=devpcs-docker-clean]");
        card.WaitForElement("[data-testid=devpcs-docker-confirm-heading]");
        Assert.Equal(2, card.FindAll("[data-testid=devpcs-docker-confirm-list] .devpcs-item").Count);
        Press(card, "[data-testid=devpcs-docker-confirm-clean]");

        card.WaitForAssertion(() => Assert.Equal("Docker freed 9.4 GB", card.Find("[data-testid=devpcs-docker-done-heading]").TextContent.Trim()));
        Assert.Equal([DockerCleanupTarget.StoppedContainers, DockerCleanupTarget.DanglingImages], engine.CleanedUp);
    }

    [Theory]
    [InlineData(DockerState.NotResponding, "Docker did not answer within 20 seconds and was stopped. Is Docker Desktop running? Nothing in Docker is offered.")]
    [InlineData(DockerState.NotInstalled, "Docker is not installed on this PC. Nothing in Docker is offered.")]
    public void A_docker_that_is_missing_or_silent_offers_nothing(DockerState state, string said)
    {
        using var context = Context(new RecordingEngine(SimulatedDocker.Sample(_time, TimeSpan.Zero, state)));

        var screen = context.Render<DevPcsDiskScreen>();

        screen.WaitForAssertion(() => Assert.Equal(said, screen.Find("[data-testid=devpcs-docker-unavailable]").TextContent.Trim()));
        Assert.Empty(screen.FindAll("[data-testid=devpcs-docker-clean]"));
        Assert.NotNull(screen.Find("[data-testid=devpcs-docker-again]"));
        screen.WaitForAssertion(() => Assert.Equal(4, screen.FindAll("[data-testid=devpcs-disk-removable] tbody tr").Count));
    }

    [Fact]
    public async Task A_docker_that_stopped_after_the_read_cleans_up_nothing()
    {
        var engine = new RecordingEngine(SimulatedDocker.Sample(_time, TimeSpan.Zero));
        var docker = new DockerSpaceCoordinator(engine, _time);
        var confirmed = (await docker.ReadAsync(TestContext.Current.CancellationToken)).Usage;
        engine.Stopped = true;

        var cleanup = await docker.CleanUpAsync([DockerCleanupTarget.BuildCache, DockerCleanupTarget.StoppedContainers], confirmed, TestContext.Current.CancellationToken);

        Assert.Empty(engine.CleanedUp);
        Assert.Equal([DockerCleanupTarget.StoppedContainers, DockerCleanupTarget.BuildCache], cleanup.Failed.Select(step => step.Target));
        Assert.All(cleanup.Failed, step => Assert.Equal(DockerSpaceCoordinator.NotReadyReason, step.Problem));
        Assert.Equal(0, cleanup.FreedBytes);
    }

    [Fact]
    public async Task A_stopped_container_added_after_the_confirmation_is_not_cleaned_up()
    {
        var engine = new RecordingEngine(SimulatedDocker.Sample(_time, TimeSpan.Zero));
        var docker = new DockerSpaceCoordinator(engine, _time);
        var confirmed = (await docker.ReadAsync(TestContext.Current.CancellationToken)).Usage;
        engine.Grow = usage => usage with
        {
            Rows = [.. usage.Rows.Select(row => row.Kind is DockerDataKind.Containers ? row with { Count = row.Count + 1, ReclaimableBytes = row.ReclaimableBytes + 1 } : row)]
        };

        var cleanup = await docker.CleanUpAsync([DockerCleanupTarget.StoppedContainers, DockerCleanupTarget.BuildCache], confirmed, TestContext.Current.CancellationToken);

        Assert.Equal([DockerCleanupTarget.BuildCache], engine.CleanedUp);
        var refused = Assert.Single(cleanup.Failed);
        Assert.Equal((DockerCleanupTarget.StoppedContainers, DockerSpaceCoordinator.ChangedReason), (refused.Target, refused.Problem));
    }

    private static string Text(AngleSharp.Dom.IElement element) =>
        string.Join(' ', element.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static IRenderedComponent<DiskDockerCard> OpenConfirmation(BunitContext context)
    {
        var card = context.Render<DiskDockerCard>();
        Press(card, "[data-testid=devpcs-docker-clean]");
        card.WaitForElement("[data-testid=devpcs-docker-confirm-heading]");
        return card;
    }

    /// <summary>Presses on the renderer's own dispatcher, once the button is there.</summary>
    private static void Press(IRenderedComponent<DiskDockerCard> card, string selector)
    {
        card.WaitForElement(selector);
        card.InvokeAsync(() => card.Find(selector).Click()).GetAwaiter().GetResult();
    }

    private BunitContext Context(IDockerEngine engine)
    {
        var settings = new DevPcsSettingsStore(_temp.Combine("settings.json"));
        var simulated = SimulatedDisk.Sample(_time, TimeSpan.Zero);

        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton<IDiskSpace>(new DiskSpaceCoordinator(settings, simulated, simulated, simulated, _time));
        context.Services.AddSingleton<IDockerSpace>(new DockerSpaceCoordinator(engine, _time));
        return context;
    }

    /// <summary>The simulated Docker, recording every target cleaned up; once stopped, it answers as a silent Docker.</summary>
    private sealed class RecordingEngine(IDockerEngine inner) : IDockerEngine
    {
        public List<DockerCleanupTarget> CleanedUp { get; } = [];

        public bool Stopped { get; set; }

        /// <summary>What Docker gained since the last read, applied to every read from now on.</summary>
        public Func<DockerUsage, DockerUsage> Grow { get; set; } = usage => usage;

        public async Task<DockerUsage> ReadAsync(CancellationToken ct = default) =>
            Stopped
                ? new DockerUsage(DockerState.NotResponding, [], Problem: "Docker did not answer.")
                : Grow(await inner.ReadAsync(ct));

        public Task<DockerCleanupStep> CleanUpAsync(DockerCleanupTarget target, CancellationToken ct = default)
        {
            CleanedUp.Add(target);
            return inner.CleanUpAsync(target, ct);
        }
    }
}
