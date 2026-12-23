using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Extensions;
using Backlog.Modules.Work.FileSystem;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Extensions;
using Backlog.SharedKernel.Handlers;

using Bunit;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.UnitTests.UI.Roadmap;

/// <summary>
/// An open band reads the backlog again when a task it draws from is written. Found
/// in the desktop harness while validating the combined import: a step marked done
/// while the band was on screen stayed drawn the old way until the page was
/// reloaded, because the band reloaded on plan writes and a task write is not one.
/// </summary>
public sealed class RoadmapBandReloadTests : RoadmapBandHarness
{
    [Fact]
    public async Task A_task_change_signal_redraws_an_open_band_from_what_is_stored_now()
    {
        using var context = Context();
        var band = await PlannedAsync(context);
        Assert.Empty(band.FindAll("[data-testid=\"roadmap-shelf\"]"));

        // Tasks written behind the band's back, and no plan write to hear: a
        // task-level import with no `plan` entry touches only Tasks.
        var imported = await TasksTestHost.EntriesFor(Settings)
            .ImportPlanAsync("# Later\n`prompt` `+later` `effort:2`\n", cancellationToken: TestContext.Current.CancellationToken);
        Assert.IsNotType<Failure>(imported.Value);
        Assert.Empty(band.FindAll("[data-testid=\"roadmap-shelf\"]"));

        WorkChanges.Raise();

        band.WaitForAssertion(() =>
            Assert.NotEmpty(band.FindAll("[data-testid=\"roadmap-shelf-row-later\"]")));
    }

    [Fact]
    public async Task A_local_task_write_is_heard_as_a_roadmap_change()
    {
        await using var provider = new ServiceCollection()
            .AddSingleton<ITaskRepository>(new InMemoryTaskRepository())
            .AddSingleton<IRepositoryDirectory>(new Backlog.Modules.Work.UnitTests.Tasks.FakeRepositoryDirectory())
            .AddTasksModule()
            .AddWorkJoins()
            .BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var heard = 0;
        provider.GetRequiredService<IRoadmapWorkChanges>().Changed += () => heard++;

        var saved = await scope.ServiceProvider
            .GetRequiredService<ICommandHandler<SaveTaskFromText.Command, Result<SaveTaskFromText.Response>>>()
            .Handle(new SaveTaskFromText.Command(null, "# Written elsewhere\n`task`\n", 0), TestContext.Current.CancellationToken);

        Assert.IsNotType<Failure>(saved.Value);
        Assert.Equal(1, heard);
    }
}
