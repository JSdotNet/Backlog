using Backlog.Modules.DevPc.Abstractions;
using Backlog.Modules.DevPc.Adapters.Mcp;

using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace Backlog.DevPcs.WebHarness;

/// <summary>
/// The harness's answer to <see cref="IDevPcsMcpServer"/>: the endpoint it maps on its own port,
/// which Aspire chooses, read off the server once it is listening. It never fails to bind on its
/// own; when the server has no address yet, it says so.
/// </summary>
internal sealed class HarnessMcpServer(IServer server) : IDevPcsMcpServer
{
    /// <summary>The first address the server listens on, a wildcard host read as <c>localhost</c>.</summary>
    public Uri? Address =>
        server.Features.Get<IServerAddressesFeature>()?.Addresses.FirstOrDefault() is { } address
            ? new Uri(new Uri(Wildcards.Aggregate(address, (text, wildcard) => text.Replace(wildcard, "://localhost", StringComparison.Ordinal))), DevPcsMcpServerRegistration.EndpointPath)
            : null;

    private static readonly string[] Wildcards = ["://[::]", "://+", "://*", "://0.0.0.0"];

    public string? LastError => Address is null ? "The harness is not listening yet." : null;

    // The address does not move while the harness runs.
    public event Action? Changed
    {
        add { }
        remove { }
    }
}
