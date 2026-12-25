using Backlog.Modules.Factory.UI;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>A catalog that offers the Devbook, and reads the Factory page's older id as the
/// Factory registers it.</summary>
internal static class FactoryCatalog
{
    public static SurfaceCatalog With(bool factoryOn)
    {
        using var services = new ServiceCollection().AddFactoryTab().BuildServiceProvider();
        return new SurfaceCatalog(
            [new ShellSurface("devbook", "Devbook", ShellSurfaceGroup.Takeover, 10, typeof(object), QueryKeys: DevbookSurfaceQuery.Keys)],
            new StubFeatureSettings(factoryOn),
            services.GetServices<OlderSurfaceId>());
    }
}
