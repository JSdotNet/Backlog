using Backlog.DevPcs.Mcp;
using Backlog.Modules.DevPc.Abstractions;
using Backlog.Modules.DevPc.Adapters;
using Backlog.Modules.DevPc.Adapters.Mcp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Backlog.DevPcs;

public static class MauiProgram
{
    /// <summary>The longest one read of the list from GitHub may take before the kept copy opens.</summary>
    private static readonly TimeSpan GitHubTimeout = TimeSpan.FromSeconds(20);

    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts => fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular"));

        builder.Services.AddMauiBlazorWebView();
        builder.AddServiceDefaults();

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif

        builder.Services.AddDevPcs(DevPcsFolders.ForCurrentUser(debug: IsDebug));
        builder.Services.AddSingleton<IDevPcsFolderPicker, WindowsFolderPicker>();

        // Dev PCs' own MCP server (local ADR 0103 §6): the listener, and Settings' registration
        // of it in the user's Claude settings.
        builder.Services.AddSingleton<DevPcsMcpWorker>();
        builder.Services.AddSingleton<IDevPcsMcpServer>(sp => sp.GetRequiredService<DevPcsMcpWorker>());
        builder.Services.AddSingleton<IDevPcsClaudeRegistration>(sp => new DevPcsClaudeRegistration(
            sp.GetRequiredService<DevPcsFolders>(),
            DevPcsClaudeRegistration.UserClaudeConfigPath,
            // The port the listener has, which was read once; the settings' only while it has none.
            () => sp.GetRequiredService<IDevPcsMcpServer>().Address
                ?? DevPcsMcpServerRegistration.EndpointUri(sp.GetRequiredService<IDevPcsSettingsStore>().Load().McpPort)));

        var app = builder.Build();

        // A singleton whose first resolve binds the port: asked for here, or nothing listens.
        app.Services.GetRequiredService<DevPcsMcpWorker>();

        return app;
    }

    /// <summary>
    /// The app's services over <paramref name="folders"/> (local ADR 0103 §5): the list its settings
    /// name, read from GitHub with no credential or from a checkout, and the tools service that runs
    /// the CLIs over it with this PC's choices beside the settings.
    /// </summary>
    private static IServiceCollection AddDevPcs(this IServiceCollection services, DevPcsFolders folders)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(sp =>
        {
            var http = new HttpClient { Timeout = GitHubTimeout };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("DevPCs");

            var logger = sp.GetService<ILogger<DevToolService>>();

            return DevPcsComposition.Create(folders, http, paths => new DevToolService(paths.CatalogPath, logger)
            {
                Pc = DevPcsComposition.ThisPc,
                PcConfigPath = paths.PcConfigPath
            });
        });

        services.AddSingleton(sp => sp.GetRequiredService<DevPcsComposition>().Folders);
        services.AddSingleton(sp => sp.GetRequiredService<DevPcsComposition>().Settings);
        services.AddSingleton<IDevToolService>(sp => sp.GetRequiredService<DevPcsComposition>().ToolService);
        services.AddSingleton<IDevPcsToolList>(sp => sp.GetRequiredService<DevPcsComposition>().ToolService);
        services.AddSingleton(sp => sp.GetRequiredService<DevPcsComposition>().Import);
        services.AddSingleton(sp => sp.GetRequiredService<DevPcsComposition>().Preferences);

        return services;
    }

#if DEBUG
    private const bool IsDebug = true;
#else
    private const bool IsDebug = false;
#endif
}
