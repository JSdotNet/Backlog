using Backlog.Desktop.UI.Devbook.Extensions;
using Backlog.Desktop.UI.Shell;
using Backlog.Modules.Factory.UI;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>A catalog that offers the Devbook and the Brain, and reads the older ids that open
/// them as the Factory and the shell register them.</summary>
internal static class DevbookAndBrainCatalog
{
    public static SurfaceCatalog With(bool factoryOn)
    {
        using var services = new ServiceCollection().AddDevbookSurface().AddBrainSurface().AddFactoryTab().BuildServiceProvider();
        return new SurfaceCatalog(
            services.GetServices<ShellSurface>(),
            new StubFeatureSettings(factoryOn),
            services.GetServices<OlderSurfaceId>());
    }
}
