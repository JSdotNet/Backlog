using Backlog.Desktop.Composition;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// The shell's store ports are singletons (local ADR 0085 §5): a transient factory over the backup
/// worker or the change history worker would hand that disposable singleton to the scope a window
/// or circuit resolved it in, and closing the window would stop the app's backups.
/// </summary>
public sealed class ShellStorePortsRegistrationTests
{
    [Fact]
    public void Every_shell_store_port_is_registered_as_a_singleton()
    {
        var services = new ServiceCollection().AddShellStorePorts();

        Assert.NotEmpty(services);
        Assert.All(services, descriptor => Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime));
    }
}
