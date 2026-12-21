extern alias DesktopHarness;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Goals.Services;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Mcp;
using Backlog.Modules.Work.Plans.Mcp;
using Backlog.Modules.Work.Tasks;
using Backlog.SharedKernel;

using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// A task's blocked mark is a Tasks-only mark, in the desktop harness's own composition
/// (<c>.devbook/domain/work/requirements.goals.md#requirement-a-tasks-blocked-mark-changes-no-impediment</c>):
/// a <c>set_blocked</c> call and a <c>blocked:</c> token added or removed are task writes
/// that raise, move and change no impediment over real <c>work_impediment</c> rows.
/// </summary>
public sealed class BlockedMarkRaisesNoImpedimentTests
{
    private sealed class Harness : IsolatedHarnessFactory<DesktopHarness::Program>
    {
        protected override void ConfigureHarness(IWebHostBuilder builder) =>
            builder.ConfigureServices(services => services.AddSingleton<IAppFeatureSettings>(new AllFeaturesOn()));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Set_blocked_raises_no_impediment()
    {
        using var harness = new Harness();
        using var scope = harness.Services.CreateScope();
        var impediments = scope.ServiceProvider.GetRequiredService<IImpediments>();

        // Each tool as the server builds it: its handler resolved from the harness, wrapped.
        var entry = await ActivatorUtilities.CreateInstance<CreateItem.Tool>(scope.ServiceProvider)
            .CreateItemAsync("# Bank import mapping\n`task`\n", cancellationToken: Ct);
        await ActivatorUtilities.CreateInstance<SetItemBlocked.Tool>(scope.ServiceProvider)
            .SetBlockedAsync(entry.Id, blocked: true, cancellationToken: Ct);
        await ActivatorUtilities.CreateInstance<CommentOnItem.Tool>(scope.ServiceProvider)
            .CommentAsync(entry.Id, "Waiting on the bank.", cancellationToken: Ct);

        Assert.Empty(Assert.IsType<Ok<IReadOnlyList<ImpedimentDto>>>((await impediments.ListAsync(cancellationToken: Ct)).Value).Value);
    }

    [Fact]
    public async Task Removing_the_blocked_token_leaves_the_impediment_that_holds_the_task_back_alone()
    {
        using var harness = new Harness();
        using var scope = harness.Services.CreateScope();
        var tasks = new ModuleTasks(scope.ServiceProvider);
        var impediments = scope.ServiceProvider.GetRequiredService<IImpediments>();

        var entry = await ActivatorUtilities.CreateInstance<CreateItem.Tool>(scope.ServiceProvider)
            .CreateItemAsync("# Bank import mapping\n`task` `blocked:2026-10-16`\n", cancellationToken: Ct);
        var raised = Assert.IsType<Ok<ImpedimentDto>>((await impediments.RaiseAsync(
            new RaiseImpedimentRequest("Bank sample files missing", [HeldBackItemDto.ForTask(entry.Id)]), Ct)).Value).Value;
        Assert.IsType<Ok<ImpedimentDto>>((await impediments.MoveAsync(raised.Id, ImpedimentState.Reported, "bank support", Ct)).Value);
        var handled = Assert.IsType<Ok<ImpedimentDto>>((await impediments.MoveAsync(raised.Id, ImpedimentState.BeingHandled, "bank support", Ct)).Value).Value;

        var stored = Assert.Single(await tasks.ListAsync(Ct), task => task.Id == entry.Id);
        var unmarked = await tasks.SaveFromTextAsync(entry.Id, "# Bank import mapping\n`task`\n", stored.Order, cancellationToken: Ct);
        Assert.Null(Assert.IsType<Ok<SaveTaskFromText.Response>>(unmarked.Value).Value.Entry.BlockedSince);

        var still = Assert.Single(Assert.IsType<Ok<IReadOnlyList<ImpedimentDto>>>((await impediments.ListAsync(cancellationToken: Ct)).Value).Value);
        Assert.Equal(handled.Id, still.Id);
        Assert.Equal(ImpedimentState.BeingHandled, still.State);
        Assert.Equal(handled.History, still.History);
        Assert.Equal(handled.HoldsBack, still.HoldsBack);
    }
}
