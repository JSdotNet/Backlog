using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.SharedKernel.Devbook;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Devbook.Adapters.UnitTests.Mcp;

/// <summary>
/// The devbook tools as the SDK creates them, over the request's services, rather than
/// as a test constructs them.
/// </summary>
public sealed class DevbookToolsCreationTests
{
    /// <summary>
    /// A host that composes no Brain still builds the devbook tools, the way the
    /// SDK builds them — <c>ActivatorUtilities.CreateInstance</c> over the
    /// request's services — and answers the Brain unavailable rather than failing
    /// every devbook tool on its first call.
    /// </summary>
    [Fact]
    public void A_host_without_the_brain_ports_still_builds_the_devbook_tools()
    {
        var services = new ServiceCollection()
            .AddSingleton<IDevbookFolderSource>(
                new FakeDevbookFolderSource(Path.GetTempPath(), new DevbookFolderSetting(".arc42", "Architecture", ".arc42")))
            .AddSingleton<IDevbookAnnotationStore>(new FakeDevbookAnnotationStore())
            .AddSingleton<IRepositoryDirectory>(new FakeRepositoryDirectory())
            .BuildServiceProvider();

        var tools = ActivatorUtilities.CreateInstance<DevbookTools>(services);

        var context = Assert.Single(tools.ListKnowledgeContextsFor("#brain").Contexts);
        Assert.Equal(BrainConventions.FolderKey, context.Key);
        Assert.False(context.Available);
    }
}
