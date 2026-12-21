using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.DevPc.Adapters.Mcp;

/// <summary>
/// The MCP server both Dev PCs hosts serve, registered once here so the app's listener and the
/// harness cannot serve different tools (local ADR 0103 §6). Each host adds the HTTP transport and
/// maps <see cref="EndpointPath"/>; the container must answer <c>IDevToolService</c>,
/// <c>IDevPcsToolList</c> and <c>DevPcsFolders</c>.
/// </summary>
public static class DevPcsMcpServerRegistration
{
    /// <summary>Where the endpoint is served, the path Backlog's own uses.</summary>
    public const string EndpointPath = "/mcp";

    /// <summary>The server's name, as a client lists it.</summary>
    public const string ServerName = "dev-pcs";

    /// <summary>The address a registration names for the listener on <paramref name="port"/>:
    /// <c>localhost</c>, which the listener answers on both loopback addresses.</summary>
    public static Uri EndpointUri(int port) => new($"http://localhost:{port}{EndpointPath}");

    /// <summary>Registers the server and <see cref="DevPcsMcpTools"/>.</summary>
    public static IMcpServerBuilder AddDevPcsMcpServer(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        return services
            .AddMcpServer(options => options.ServerInfo = new() { Name = ServerName, Version = typeof(DevPcsMcpTools).Assembly.GetName().Version?.ToString() ?? "1.0.0" })
            .WithTools<DevPcsMcpTools>();
    }
}
