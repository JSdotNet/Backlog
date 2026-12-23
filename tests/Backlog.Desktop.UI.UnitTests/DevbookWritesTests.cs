using Backlog.Desktop.UI.Devbook;
using Backlog.Modules.Devbook;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Devbook.Extensions;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// A pane's write lands in the store the pane reads back (local ADR 0085 §6): the host's handler,
/// pipeline and all, where the pane reads the store the host composed; the module's handler over
/// the pane's own store where it fell back on a session store.
/// </summary>
public sealed class DevbookWritesTests
{
    private static ServiceProvider HostWith(IDevbookAnnotationStore composed) =>
        new ServiceCollection()
            .AddLogging()
            .AddSingleton(composed)
            .AddDevbookUseCases()
            .BuildServiceProvider();

    [Fact]
    public async Task A_pane_over_the_composed_store_sends_the_hosts_handler()
    {
        var composed = new SessionDevbookAnnotationStore();
        using var host = HostWith(composed);
        using var scope = host.CreateScope();

        var writes = DevbookWrites.For(scope.ServiceProvider, composed);
        var added = await writes.AddRemark.Handle(new AddRemark.Command("backlog", "arc42/01.md", 0, "person"), TestContext.Current.CancellationToken);

        Assert.IsNotType<AddRemarkHandler>(writes.AddRemark);
        Assert.NotNull(composed.Find(added.Id));
    }

    [Fact]
    public async Task A_pane_over_a_fallback_store_writes_that_store_not_the_hosts()
    {
        var composed = new SessionDevbookAnnotationStore();
        var fallback = new SessionDevbookAnnotationStore();
        using var host = HostWith(composed);
        using var scope = host.CreateScope();

        var writes = DevbookWrites.For(scope.ServiceProvider, fallback);
        var added = await writes.AddRemark.Handle(new AddRemark.Command("backlog", "arc42/01.md", 0, "person"), TestContext.Current.CancellationToken);

        Assert.NotNull(fallback.Find(added.Id));
        Assert.Null(composed.Find(added.Id));
    }
}
