using Backlog.Modules.DevPc.Cli.Disk;
using Backlog.Modules.DevPc.FileSystem;
using Backlog.Modules.DevPc.Disk;
using Backlog.Modules.DevPc.UI.DevPcs;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.DevPc.UnitTests.Disk;

/// <summary>
/// Docker on the Disk space screen (.devbook/domain/dev-pc-management/features.md#docker-data), over the
/// service the hosts compose and the harness's simulated Docker: 41.7 GB, of which stopped containers
/// (1.4 GB, 0.9 GB of them Backlog's), 6 images no tag points to (8 GB) and the build cache (9.8 GB) can go.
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
            ["Images no tag points to (6) up to 8.0 GB", "Build cache up to 9.8 GB"],
            screen.FindAll(".devpcs-docker__picks .devpcs-item").Select(Text));
        Assert.Equal("Named volumes stay: they hold data.", screen.Find("[data-testid=devpcs-docker-volumes]").TextContent.Trim());
    }

    [Fact]
    public void Stopped_containers_show_per_repository_with_count_size_and_last_stop()
    {
        using var context = Context(new RecordingEngine(SimulatedDocker.Sample(_time, TimeSpan.Zero)));

        var card = context.Render<DiskDockerCard>();

        card.WaitForElement("[data-testid=devpcs-docker-groups]");
        Assert.Equal(
            [
                @"Backlog D:\Repos\Backlog 3 900 MB today",
                "Shop.Web Aspire application 1 350 MB 34 days ago",
                "mail-tools Compose project 1 100 MB yesterday",
                "Not traced Nothing says which repository created these 1 50 MB never ran"
            ],
            card.FindAll("[data-testid=devpcs-docker-groups] tbody tr").Select(Text));
        Assert.All(card.FindAll("[data-testid=devpcs-docker-groups] input"), box => Assert.False(box.HasAttribute("checked")));
    }

    [Fact]
    public async Task Only_the_containers_of_the_repositories_confirmed_are_removed()
    {
        var engine = new RecordingEngine(SimulatedDocker.Sample(_time, TimeSpan.Zero));
        using var context = Context(engine);
        var card = context.Render<DiskDockerCard>();
        card.WaitForElement("[data-testid=devpcs-docker-groups]");
        await card.InvokeAsync(() => card.Find("[data-testid=devpcs-docker-group-repository-backlog] input").Change(true));
        await card.InvokeAsync(() => card.Find("[data-testid=devpcs-docker-pick-danglingimages] input").Change(false));
        await card.InvokeAsync(() => card.Find("[data-testid=devpcs-docker-pick-buildcache] input").Change(false));

        Press(card, "[data-testid=devpcs-docker-clean]");
        card.WaitForElement("[data-testid=devpcs-docker-confirm-heading]");
        Assert.Equal([@"Backlog: 3 containers D:\Repos\Backlog 900 MB"], card.FindAll("[data-testid=devpcs-docker-confirm-list] .devpcs-item").Select(Text));
        Assert.Equal("Docker estimates this frees up to 900 MB, and what the volumes without a name hold. It cannot be undone.", Text(card.Find("[data-testid=devpcs-docker-confirm-lead]")));
        Assert.Equal("1 volume without a name goes with the containers, and the data in it too.", Text(card.Find("[data-testid=devpcs-docker-confirm-anonymous]")));
        Assert.Empty(engine.Removed);
        Press(card, "[data-testid=devpcs-docker-confirm-clean]");

        card.WaitForAssertion(() => Assert.Equal("Docker freed 900 MB", card.Find("[data-testid=devpcs-docker-done-heading]").TextContent.Trim()));
        Assert.Equal("Backlog: 3 containers removed.", Text(card.Find("[data-testid=devpcs-docker-group-done]")));
        Assert.Equal(["c1", "c2", "c3"], engine.Removed);
        Assert.Empty(engine.CleanedUp);
    }

    [Fact]
    public void Nothing_is_cleaned_up_before_the_confirmation()
    {
        var engine = new RecordingEngine(SimulatedDocker.Sample(_time, TimeSpan.Zero));
        using var context = Context(engine);
        var card = OpenConfirmation(context);

        Assert.Equal("Docker estimates this frees up to 17.8 GB. It cannot be undone.", card.Find("[data-testid=devpcs-docker-confirm-lead]").TextContent.Trim());
        Assert.Equal(
            ["Images no tag points to (6) up to 8.0 GB", "Build cache up to 9.8 GB"],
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
        Assert.Single(card.FindAll("[data-testid=devpcs-docker-confirm-list] .devpcs-item"));
        Press(card, "[data-testid=devpcs-docker-confirm-clean]");

        card.WaitForAssertion(() => Assert.Equal("Docker freed 8.0 GB", card.Find("[data-testid=devpcs-docker-done-heading]").TextContent.Trim()));
        Assert.Equal([DockerCleanupTarget.DanglingImages], engine.CleanedUp);
        Assert.Empty(engine.Removed);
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

        var cleanup = await docker.CleanUpAsync([DockerCleanupTarget.BuildCache, DockerCleanupTarget.DanglingImages], confirmed.StoppedByOrigin, confirmed, TestContext.Current.CancellationToken);

        Assert.Empty(engine.CleanedUp);
        Assert.Empty(engine.Removed);
        Assert.All(cleanup.Groups, group => Assert.Equal((0, DockerSpaceCoordinator.NotReadyReason), (group.Removed, group.Problem)));
        Assert.Equal([DockerCleanupTarget.DanglingImages, DockerCleanupTarget.BuildCache], cleanup.Failed.Select(step => step.Target));
        Assert.All(cleanup.Failed, step => Assert.Equal(DockerSpaceCoordinator.NotReadyReason, step.Problem));
        Assert.Equal(0, cleanup.FreedBytes);
    }

    [Fact]
    public async Task A_stopped_container_added_after_the_confirmation_is_not_cleaned_up()
    {
        var added = new StoppedContainer("new", "added", new ContainerOrigin(ContainerOriginKind.Repository, "backlog", @"d:\repos\backlog"), _time.GetUtcNow(), 1);

        var (engine, cleanup) = await CleanUpAllAfter(usage => usage with { StoppedContainers = [.. usage.StoppedContainers, added] });

        Assert.Equal(["c4", "c5", "c6"], engine.Removed);
        AssertOnlyBacklogRefused(cleanup);
    }

    [Fact]
    public async Task A_container_that_ran_again_after_the_confirmation_keeps_its_whole_group()
    {
        var (engine, cleanup) = await CleanUpAllAfter(usage => usage with
        {
            StoppedContainers = [.. usage.StoppedContainers.Select(container => container.Id == "c1" ? container with { StoppedAt = _time.GetUtcNow() } : container)]
        });

        Assert.Equal(["c4", "c5", "c6"], engine.Removed);
        AssertOnlyBacklogRefused(cleanup);
    }

    [Fact]
    public async Task A_container_that_is_gone_after_the_confirmation_is_not_asked_for()
    {
        var (engine, cleanup) = await CleanUpAllAfter(usage => usage with { StoppedContainers = [.. usage.StoppedContainers.Where(container => container.Id != "c1")] });

        Assert.Equal(["c2", "c3", "c4", "c5", "c6"], engine.Removed);
        Assert.All(cleanup.Groups, group => Assert.Null(group.Problem));
    }

    [Fact]
    public async Task A_container_that_runs_after_the_confirmation_keeps_its_whole_group()
    {
        var (engine, cleanup) = await CleanUpAllAfter(
            usage => usage with { StoppedContainers = [.. usage.StoppedContainers.Where(container => container.Id != "c1")] },
            running: "c1");

        Assert.Equal(["c4", "c5", "c6"], engine.Removed);
        AssertOnlyBacklogRefused(cleanup);
    }

    [Fact]
    public async Task A_removal_stopped_halfway_counts_the_containers_that_are_gone()
    {
        var (_, cleanup) = await CleanUpAllAfter(usage => usage, hang: true);

        Assert.Equal([3, 1, 1, 1], cleanup.Groups.Select(group => group.Removed));
        Assert.All(cleanup.Groups, group => Assert.Equal("Docker did not answer.", group.Problem));
    }

    [Fact]
    public async Task A_docker_that_hangs_and_stays_silent_is_not_said_to_have_freed_nothing()
    {
        var engine = new RecordingEngine(SimulatedDocker.Sample(_time, TimeSpan.Zero)) { Hangs = true, StopsAfterRemoval = true };
        using var context = Context(engine);
        var card = context.Render<DiskDockerCard>();
        card.WaitForElement("[data-testid=devpcs-docker-groups]");
        await card.InvokeAsync(() => card.Find("[data-testid=devpcs-docker-group-repository-backlog] input").Change(true));

        Press(card, "[data-testid=devpcs-docker-clean]");
        Press(card, "[data-testid=devpcs-docker-confirm-clean]");

        card.WaitForAssertion(() => Assert.Equal("Docker did not finish", card.Find("[data-testid=devpcs-docker-done-heading]").TextContent.Trim()));
        Assert.Equal("Backlog: how many containers were removed is not known. Docker did not answer.", Text(card.Find("[data-testid=devpcs-docker-group-done]")));
    }

    [Fact]
    public async Task Images_added_after_the_confirmation_are_not_cleaned_up_and_nor_is_a_cache_without_a_size()
    {
        var (engine, cleanup) = await CleanUpAllAfter(usage => usage with { Rows = [], DanglingImages = usage.DanglingImages + 1, SizeProblem = "Too slow." });

        Assert.Empty(engine.CleanedUp);
        Assert.Equal([DockerSpaceCoordinator.ChangedReason, DockerSpaceCoordinator.SizesUnknownReason], cleanup.Failed.Select(step => step.Problem));
        Assert.False(cleanup.FreedIsKnown);
    }

    [Fact]
    public void Without_sizes_the_containers_are_still_offered_and_the_build_cache_is_not()
    {
        var engine = new RecordingEngine(SimulatedDocker.Sample(_time, TimeSpan.Zero))
        {
            Grow = usage => usage with { Rows = [], SizeProblem = "Too slow.", StoppedContainers = [.. usage.StoppedContainers.Select(container => container with { SizeBytes = null })] }
        };
        using var context = Context(engine);

        var card = context.Render<DiskDockerCard>();

        card.WaitForElement("[data-testid=devpcs-docker-no-sizes]");
        Assert.Equal("Docker", card.Find("[data-testid=devpcs-docker-heading]").TextContent.Trim());
        Assert.Equal(4, card.FindAll("[data-testid=devpcs-docker-groups] tbody tr").Count);
        Assert.Contains("not known", Text(card.Find("[data-testid=devpcs-docker-groups] tbody tr")), StringComparison.Ordinal);
        Assert.Empty(card.FindAll("[data-testid=devpcs-docker-pick-buildcache]"));
    }

    /// <summary>Confirms everything on a first read, then cleans up a Docker that changed by <paramref name="change"/> since.</summary>
    private async Task<(RecordingEngine Engine, DockerCleanup Cleanup)> CleanUpAllAfter(Func<DockerUsage, DockerUsage> change, string? running = null, bool hang = false)
    {
        var engine = new RecordingEngine(SimulatedDocker.Sample(_time, TimeSpan.Zero));
        var docker = new DockerSpaceCoordinator(engine, _time);
        var confirmed = (await docker.ReadAsync(TestContext.Current.CancellationToken)).Usage;
        engine.Grow = change;
        engine.Running = running;
        engine.Hangs = hang;

        return (engine, await docker.CleanUpAsync(Enum.GetValues<DockerCleanupTarget>(), confirmed.StoppedByOrigin, confirmed, TestContext.Current.CancellationToken));
    }

    private static void AssertOnlyBacklogRefused(DockerCleanup cleanup)
    {
        var refused = Assert.Single(cleanup.Groups, group => group.Problem is not null);
        Assert.Equal(("Backlog", 0, DockerSpaceCoordinator.GroupChangedReason), (refused.Origin.Name, refused.Removed, refused.Problem));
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

        /// <summary>The ids of every container asked to be removed.</summary>
        public List<string> Removed { get; } = [];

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

        /// <summary>The id of a container that runs since the last read.</summary>
        public string? Running { get; set; }

        /// <summary>Whether a removal stops answering after it removed the containers.</summary>
        public bool Hangs { get; set; }

        /// <summary>Whether Docker answers nothing any more after a removal.</summary>
        public bool StopsAfterRemoval { get; set; }

        public async Task<ContainerConditions> ConditionsAsync(IReadOnlyCollection<string> containerIds, CancellationToken ct = default)
        {
            if (Stopped) return new ContainerConditions([], "Docker did not answer.");

            var stopped = Grow(await inner.ReadAsync(ct)).StoppedContainers.Where(container => containerIds.Contains(container.Id) && container.Id != Running);
            return new ContainerConditions(
            [
                .. stopped.Select(container => new ContainerCondition(container.Id, true, container.StoppedAt)),
                .. containerIds.Where(id => id == Running).Select(id => new ContainerCondition(id, false, null))
            ]);
        }

        public async Task<DockerRemoval> RemoveAsync(IReadOnlyCollection<string> containerIds, CancellationToken ct = default)
        {
            Removed.AddRange(containerIds);
            var removal = await inner.RemoveAsync(containerIds, ct);
            Stopped |= StopsAfterRemoval;
            return Hangs ? new DockerRemoval(0, "Docker did not answer.") : removal;
        }
    }
}
