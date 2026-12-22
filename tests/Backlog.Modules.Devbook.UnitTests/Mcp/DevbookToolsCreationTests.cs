using Backlog.Modules.Devbook.Extensions;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel.Devbook;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Devbook.UnitTests.Mcp;

/// <summary>
/// The devbook tools as the SDK creates them, over the request's services, rather than
/// as a test constructs them.
/// </summary>
public sealed class DevbookToolsCreationTests
{
    /// <summary>
    /// A host that composes no Brain still builds the devbook tools, the way the
    /// SDK builds them — <c>ActivatorUtilities.CreateInstance</c> over the
    /// request's services, each tool over its handler as <c>AddDevbookUseCases</c>
    /// registers it — and answers the Brain unavailable rather than failing
    /// every devbook tool on its first call.
    /// </summary>
    [Fact]
    public async Task A_host_without_the_brain_ports_still_builds_the_devbook_tools()
    {
        using var provider = HostWithoutTheBrain();
        using var scope = provider.CreateScope();

        foreach (var group in DevbookMcpTools.Tools.Groups)
        {
            Assert.NotNull(ActivatorUtilities.CreateInstance(scope.ServiceProvider, group.ToolType));
        }

        var tools = ActivatorUtilities.CreateInstance<ListContexts.Tool>(scope.ServiceProvider);

        var context = Assert.Single((await tools.ListContextsFor("#brain", TestContext.Current.CancellationToken)).Contexts);
        Assert.Equal(BrainConventions.FolderKey, context.Key);
        Assert.False(context.Available);
    }

    private static ServiceProvider HostWithoutTheBrain() =>
        new ServiceCollection()
            .AddLogging()
            .AddSingleton<IDevbookFolderSource>(
                new FakeDevbookFolderSource(Path.GetTempPath(), new DevbookFolderSetting(".arc42", "Architecture", ".arc42")))
            .AddSingleton<IDevbookAnnotationStore>(new FakeDevbookAnnotationStore())
            .AddSingleton<IDevbookSubjectStateStore>(new FakeDevbookSubjectStateStore(TimeProvider.System))
            .AddSingleton<IDevbookSyncDirectionStore>(new FakeDevbookSyncDirectionStore())
            .AddSingleton<IRepositoryDirectory>(new FakeRepositoryDirectory())
            .AddDevbookUseCases()
            .BuildServiceProvider();
}
